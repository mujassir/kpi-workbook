using System.Text.Json;
using ClosedXML.Excel;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The output workbook of one week, laid out like the WDS workbook's output tabs: KPI Ref, the three dashboards, the
/// rejection and cancellation lists, the above-target cases, trends up to this week and the data checks; then the three
/// input tabs with the rows exactly as they were uploaded.
/// Charts are given as their tables (with in-cell bars), since the figures are what get copied into reports.
/// </summary>
public static class KpiExcelExport
{
    private const string Pct = "0.0%", Days = "0.00", Int = "#,##0";
    private static readonly XLColor Head = XLColor.FromHtml("#E6F2F1"), Accent = XLColor.FromHtml("#0F766E"), Good = XLColor.FromHtml("#15803D"),
        Bad = XLColor.FromHtml("#B91C1C"), Faint = XLColor.FromHtml("#6B7280"), Warn = XLColor.FromHtml("#FEF3C7");

    /// <summary>The week's stored rows of the three source files, in file order.</summary>
    public sealed record Inputs(List<KpiAdmissionRow> Admissions, List<KpiApprovalRow> Approvals, List<KpiCancellationRow> Cancellations);

    public static byte[] Build(KpiWeekResult r, KpiTrends trends, Inputs inputs)
    {
        using var wb = new XLWorkbook();
        KpiRef(wb.AddWorksheet("KPI Ref"), r);
        Opd(wb.AddWorksheet("Dashboard #1 OPD"), r);
        Er(wb.AddWorksheet("Dashboard #2 ER"), r);
        Booking(wb.AddWorksheet("Dashboard #3 Booking"), r);
        Rejections(wb.AddWorksheet("Rejection Reasons"), r);
        Cancellations(wb.AddWorksheet("Cancellations"), r);
        Above(wb.AddWorksheet("Above target"), r);
        Trends(wb.AddWorksheet("Trends"), r, trends);
        Checks(wb.AddWorksheet("Data checks"), r);
        Raw(wb.AddWorksheet("INPUT Admission Requests"), r, $"Consolidated Admission Requests — {r.Week.AdmissionFile}", inputs.Admissions.Select(x => x.RowJson));
        Raw(wb.AddWorksheet("INPUT Approval Desk"), r, $"Approval Desk report — {r.Week.ApprovalFile}", inputs.Approvals.Select(x => x.RowJson));
        CancellationInput(wb.AddWorksheet("INPUT Cancellations"), r, inputs.Cancellations);
        foreach (var ws in wb.Worksheets)
        {
            ws.Style.Font.FontName = "Calibri";
            ws.Style.Font.FontSize = 11;
            ws.SheetView.FreezeRows(3);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ── Layout helpers ──────────────────────────────────────────────────────

    private static int Title(IXLWorksheet ws, KpiWeekResult r, string title)
    {
        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(15).Font.SetFontColor(Accent);
        ws.Cell(2, 1).Value = $"{r.Week.Title} · {Dmy(r.Week.WeekStart)} – {Dmy(r.Week.WeekEnd)} (Sunday–Saturday) · status {r.Week.Status} · exported {DateTime.Now:dd/MM/yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.SetFontColor(Faint);
        return 4;
    }

    private sealed record Col(string Header, string? Format = null, double Width = 14, bool Bar = false);

    /// <summary>A titled table at (row, col); returns the row after it.</summary>
    private static int Table(IXLWorksheet ws, int row, int col, string? title, Col[] cols, IEnumerable<object?[]> rows, string? note = null)
    {
        if (title is not null)
        {
            ws.Cell(row, col).Value = title;
            ws.Cell(row, col).Style.Font.SetBold().Font.SetFontSize(12);
            row++;
        }
        for (var i = 0; i < cols.Length; i++)
        {
            var c = ws.Cell(row, col + i);
            c.Value = cols[i].Header;
            c.Style.Font.SetBold().Fill.SetBackgroundColor(Head).Alignment.SetWrapText(true).Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            if (ws.Column(col + i).Width < cols[i].Width) ws.Column(col + i).Width = cols[i].Width;
        }
        var first = row + 1;
        var n = 0;
        foreach (var values in rows)
        {
            row++; n++;
            for (var i = 0; i < cols.Length; i++)
            {
                var c = ws.Cell(row, col + i);
                Set(c, i < values.Length ? values[i] : null);
                if (cols[i].Format is { } f) c.Style.NumberFormat.Format = f;
                c.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
                c.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                c.Style.Border.BottomBorderColor = XLColor.FromHtml("#D1D5DB");
            }
        }
        if (n == 0)
        {
            row++;
            ws.Cell(row, col).Value = "None.";
            ws.Cell(row, col).Style.Font.SetFontColor(Faint).Font.SetItalic();
        }
        else
            for (var i = 0; i < cols.Length; i++)
                if (cols[i].Bar) ws.Range(first, col + i, row, col + i).AddConditionalFormat().DataBar(XLColor.FromHtml("#5EADA6")).LowestValue().HighestValue();
        if (note is not null)
        {
            row++;
            ws.Cell(row, col).Value = note;
            ws.Cell(row, col).Style.Font.SetFontColor(Faint).Font.SetItalic();
        }
        return row + 2;
    }

    private static void Set(IXLCell c, object? v)
    {
        switch (v)
        {
            case null: c.Value = Blank.Value; break;
            case double d: c.Value = d; break;
            case int i: c.Value = i; break;
            case bool b: c.Value = b ? "Yes" : "No"; break;
            case DateTime dt: c.Value = dt; c.Style.NumberFormat.Format = "dd/mm/yyyy"; break;
            default: c.Value = v.ToString(); break;
        }
    }

    private static string Dmy(string? iso) => string.IsNullOrEmpty(iso) || iso.Length < 10 ? iso ?? "" : $"{iso[8..10]}/{iso[5..7]}/{iso[..4]}";
    private static DateTime? Date(string? iso) => DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;
    private static string Fmt(KpiValue k) => k.Unit == "%" ? Pct : Days;
    private static KpiValue K(KpiWeekResult r, string code) => r.Kpis.First(k => k.Code == code);
    private static string StatusText(KpiValue k) => k.Status switch { "on" => "On target", "off" => "Off target", "nodata" => "No data", _ => "No target" };

    /// <summary>The KPI cards of a dashboard: one row per KPI with baseline, this week, target, status and basis.</summary>
    private static int Cards(IXLWorksheet ws, int row, KpiWeekResult r, string title, params string[] codes)
    {
        var start = row + 2;
        var next = Table(ws, row, 1, title,
            [new("#", null, 5), new("KPI", null, 44), new("Baseline", null, 11), new("This week", null, 11), new("Target", null, 11), new("Status", null, 12),
             new("Gap", null, 10), new("Basis", null, 50)],
            codes.Select(c => K(r, c)).Select(k => new object?[]
            {
                int.Parse(k.Code[1..]), k.Name, k.Baseline, k.Value, k.Target, StatusText(k), k.Gap,
                k.Numerator is not null && k.Denominator is not null ? $"{k.Numerator} of {k.Denominator} · {k.Method}" : $"{k.Basis ?? 0} cases · {k.Method}",
            }));
        for (var i = 0; i < codes.Length; i++)
        {
            var k = K(r, codes[i]);
            foreach (var c in new[] { 3, 4, 5, 7 }) ws.Cell(start + i, c).Style.NumberFormat.Format = Fmt(k);
            ws.Cell(start + i, 4).Style.Font.SetBold();
            ws.Cell(start + i, 6).Style.Font.SetFontColor(k.Status == "on" ? Good : k.Status == "off" ? Bad : Faint).Font.SetBold();
            ws.Cell(start + i, 8).Style.Alignment.SetWrapText(true);
        }
        return next;
    }

    // ── Tabs ────────────────────────────────────────────────────────────────

    private static void KpiRef(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "KPI REFERENCE — baselines, targets and this week's results");
        var at = row;
        row = Table(ws, row, 1, "A · OPD admission request to OR", RefCols, new[] { "K1", "K2", "K3", "K4", "K5" }.Select(c => Ref(K(r, c))));
        FormatRef(ws, at + 2, r, "K1", "K2", "K3", "K4", "K5");
        at = row;
        row = Table(ws, row, 1, "B · ER admission request to OR", RefCols, [Ref(K(r, "K8"))]);
        FormatRef(ws, at + 2, r, "K8");
        at = row;
        row = Table(ws, row, 1, "C · Booking", RefCols, new[] { "K6", "K7" }.Select(c => Ref(K(r, c))));
        FormatRef(ws, at + 2, r, "K6", "K7");
        row = Table(ws, row, 1, "Week",
            [new("Item", null, 44), new("Value", null, 60)],
            [
                ["Title", r.Week.Title], ["Reporting week", $"{Dmy(r.Week.WeekStart)} – {Dmy(r.Week.WeekEnd)}" + (r.Week.WeekStartFixed ? " (set by hand)" : " (from the request dates)")],
                ["Elective cases performed", r.Week.ElectiveCasesPerformed?.ToString() ?? "not entered"],
                ["Consolidated Admission Requests", $"{r.Week.AdmissionFile} · {r.Week.AdmissionRows} rows"],
                ["Approval Desk report", $"{r.Week.ApprovalFile} · {r.Week.ApprovalRows} rows"],
                ["Same-day cancellations", $"{r.Week.CancellationFile ?? "not uploaded"} · {r.Week.CancellationRows} rows"],
                ["Data checks", r.Week.Status == "READY" ? "READY — none failed" : r.Week.Status],
            ]);
        ws.Column(3).Style.Alignment.SetWrapText(true);
    }

    private static readonly Col[] RefCols =
        [new("#", null, 5), new("KPI", null, 44), new("Calculation method", null, 60), new("Source", null, 30), new("Baseline", null, 11), new("This week", null, 11), new("Target", null, 11), new("Status", null, 12)];
    private static object?[] Ref(KpiValue k) => [int.Parse(k.Code[1..]), k.Name, k.Method, k.Source, k.Baseline, k.Value, k.Target, StatusText(k)];
    private static void FormatRef(IXLWorksheet ws, int firstRow, KpiWeekResult r, params string[] codes)
    {
        for (var i = 0; i < codes.Length; i++)
        {
            var k = K(r, codes[i]);
            foreach (var c in new[] { 5, 6, 7 }) ws.Cell(firstRow + i, c).Style.NumberFormat.Format = Fmt(k);
            ws.Cell(firstRow + i, 6).Style.Font.SetBold();
            ws.Cell(firstRow + i, 8).Style.Font.SetFontColor(k.Status == "on" ? Good : k.Status == "off" ? Bad : Faint).Font.SetBold();
        }
    }

    private static readonly Col[] ClinicCols =
        [new("Clinic", null, 34), new("Requests (latest per patient)", Int, 14), new("OR done", Int, 10), new("Conversion", Pct, 12, Bar: true)];
    private static readonly Col[] GroupCols =
        [new("Name", null, 34), new("Approved", Int, 10), new("Partial", Int, 10), new("DisApproved", Int, 12), new("In progress", Int, 11), new("Cancelled", Int, 10), new("Rejection rate", Pct, 13, Bar: true)];
    private static object?[] G(KpiApprovalGroup g) => [g.Name, g.Approved, g.Partial, g.DisApproved, g.InProgress, g.Cancelled, g.Rate];
    private static readonly Col[] ReasonCols = [new("Reason", null, 34), new("Count", Int, 10), new("Share", Pct, 10, Bar: true)];

    private static void Opd(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Dashboard #1 — OPD admission request to OR");
        row = Cards(ws, row, r, "KPIs", "K1", "K2", "K3", "K4", "K5");
        row = Table(ws, row, 1, "1.1 OR conversion rate by speciality (13 clinics with the most requests)", ClinicCols,
            r.Opd.ConversionChart.Select(c => new object?[] { c.Clinic, c.Requests, c.OrDone, c.Rate }));
        var sum = r.Insurance.Reasons.Sum(x => x.Count);
        row = Table(ws, row, 1, "2.1 Insurance rejection reasons", ReasonCols,
            r.Insurance.Reasons.Select(x => new object?[] { x.Reason, x.Count, x.Share }).Append(["Total", sum, sum > 0 ? 1.0 : null]),
            $"{r.Insurance.Rejections - r.Insurance.Uncategorised} of {r.Insurance.Rejections} rejections categorised.");
        row = Table(ws, row, 1, "Approval status (INPATIENT, surgical clinics)", [new("Status", null, 34), new("Count", Int, 10), new("Share", Pct, 10)],
            r.Insurance.Statuses.Select(x => new object?[] { x.Status, x.Count, x.Share }));
        row = Table(ws, row, 1, "2.2 Insurance rejection by clinic", GroupCols, r.Insurance.ClinicChart.Select(G));
        row = Table(ws, row, 1, "2.3 Insurance rejection by doctor (top 16 by rate)", GroupCols, r.Insurance.DoctorChart.Select(G));
        row = Table(ws, row, 1, "Top 10 doctors — OPD admission requests", [new("Rank", Int, 6), new("Doctor", null, 34), new("OPD admission requests", Int, 14, Bar: true)],
            r.Opd.TopDoctors.Select(d => new object?[] { d.Rank, d.Doctor, d.Requests }));
        row = Table(ws, row, 1, "Bottom 10 doctors — OPD admission requests", [new("Rank", Int, 6), new("Doctor", null, 34), new("OPD admission requests", Int, 14)],
            r.Opd.BottomDoctors.Select(d => new object?[] { d.Rank, d.Doctor, d.Requests }));
        Table(ws, row, 1, "OPD requests and OR conversion by clinic", ClinicCols,
            r.Opd.Clinics.Select(c => new object?[] { c.Clinic, c.Requests, c.OrDone, c.Rate })
                .Append(["All OPD requests", r.Opd.Requests, r.Opd.OrDone, r.Opd.Requests > 0 ? (double)r.Opd.OrDone / r.Opd.Requests : null]));
    }

    private static void Er(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Dashboard #2 — ER admission request to OR");
        row = Cards(ws, row, r, "KPI", "K8");
        Table(ws, row, 1, "ER requests and OR conversion by clinic", ClinicCols,
            r.Er.Clinics.Select(c => new object?[] { c.Clinic, c.Requests, c.OrDone, c.Rate })
                .Append(["All ER requests", r.Er.Requests, r.Er.OrDone, r.Er.Requests > 0 ? (double)r.Er.OrDone / r.Er.Requests : null]));
    }

    private static void Booking(IXLWorksheet ws, KpiWeekResult r)
    {
        var b = r.Booking;
        var row = Title(ws, r, "Dashboard #3 — Booking");
        row = Cards(ws, row, r, "KPIs", "K6", "K7");
        var sum = b.Reasons.Sum(x => x.Count);
        row = Table(ws, row, 1, "6.1 Cancellation reasons", ReasonCols,
            b.Reasons.Select(x => new object?[] { x.Reason, x.Count, x.Share }).Append(["Total", sum, sum > 0 ? 1.0 : null]));
        row = Table(ws, row, 1, "6.2 Cancellation breakdown — rescheduled vs not", [new("Component", null, 34), new("Rate", "0.00%", 10, Bar: true)],
            [["Cancellation rate", b.Rate], ["Not rescheduled", b.RateNotRescheduled], ["Rescheduled", b.RateRescheduled]],
            b.Rate is null ? "Enter the elective cases performed to get the cancellation rate." : null);
        Table(ws, row, 1, "Counts", [new("Item", null, 34), new("Value", Int, 12)],
            [["Same-day cancellations", b.Cancellations], ["Elective cases performed", b.ElectiveCasesPerformed], ["Rescheduled = Yes", b.Rescheduled]]);
    }

    private static void Rejections(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Rejection reasons — DisApproved INPATIENT approvals in the surgical clinics");
        var first = row + 2;
        Table(ws, row, 1, $"{r.Insurance.Rejections - r.Insurance.Uncategorised} of {r.Insurance.Rejections} categorised by the rejection reason mapping",
            [new("#", Int, 5), new("Approval no", null, 14), new("Approval date", null, 13), new("Clinic", null, 26), new("Doctor", null, 30), new("Insurance company", null, 36),
             new("Rejection reason (Last Remark)", null, 60), new("Category", null, 26), new("Matched rule", null, 26)],
            r.Insurance.RejectionList.Select(x => new object?[] { x.No, x.ApprovalNo, Date(x.ApprovalDate), x.Clinic, x.Doctor, x.Company, x.Remark, x.Category ?? "No rule matches", x.Rule }));
        ws.Column(7).Style.Alignment.SetWrapText(true);
        for (var i = 0; i < r.Insurance.RejectionList.Count; i++)
            if (r.Insurance.RejectionList[i].Category is null) ws.Range(first + i, 1, first + i, 9).Style.Fill.SetBackgroundColor(Warn);
    }

    private static void Cancellations(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Same-day cancellations — rows of the cancellations file (only rows dated inside the week are counted)");
        Table(ws, row, 1, null,
            [new("Row", Int, 6), new("Date", null, 12), new("Patient ID", null, 13), new("Patient name", null, 30), new("Surgeon", null, 28), new("Procedure", null, 34),
             new("Reason", null, 22), new("Specify reason", null, 34), new("Rescheduled", null, 12), new("Counted", null, 10), new("Problem", null, 30)],
            r.Booking.Cases.Select(c => new object?[] { c.RowNo, Date(c.Date) is { } d ? d : c.Date, c.PatientId, c.PatientName, c.Surgeon, c.Procedure, c.Reason, c.SpecifyReason, c.Rescheduled, c.Counted, c.Problem }));
    }

    private static void Above(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "OPD cases above the lead-time targets, worst first");
        Col[] cols = [new("#", Int, 5), new("Patient ID", null, 13), new("Patient name", null, 30), new("Doctor", null, 30), new("Clinic", null, 26), new("Request no", null, 14), new("Days", Days, 9, Bar: true)];
        object?[] Row(KpiLeadCase c) => [c.Rank, c.PatientId, c.PatientName, c.Doctor, c.Clinic, c.RequestNo, c.Days];
        row = Table(ws, row, 1, $"Request → anaesthesia clearance above target ({K(r, "K3").Target:0.##} days)", cols, r.Opd.RequestToClearAbove.Select(Row));
        Table(ws, row, 1, $"Clearance → OR reservation above target ({K(r, "K4").Target:0.##} days)", cols, r.Opd.ClearToReservationAbove.Select(Row));
    }

    private static void Trends(IXLWorksheet ws, KpiWeekResult r, KpiTrends t)
    {
        var row = Title(ws, r, "Trends — every week up to this one, oldest first");
        var weeks = t.Weeks.Where(w => string.CompareOrdinal(w.WeekStart, r.Week.WeekStart) <= 0).ToList();
        var cols = new List<Col> { new("Week", null, 30), new("Week start", null, 12) };
        cols.AddRange(t.Kpis.Select(k => new Col($"{k.Code[1..]}. {k.Name}", k.Unit == "%" ? Pct : Days, 16)));
        var rows = new List<object?[]>
        {
            new object?[] { "Baseline", null }.Concat(t.Kpis.Select(k => (object?)k.Baseline)).ToArray(),
            new object?[] { "Target", null }.Concat(t.Kpis.Select(k => (object?)k.Target)).ToArray(),
        };
        rows.AddRange(weeks.Select(w => new object?[] { w.Title, Date(w.WeekStart) }.Concat(t.Kpis.Select(k => (object?)w.Values.GetValueOrDefault(k.Code))).ToArray()));
        var first = row + 1;
        Table(ws, row, 1, null, cols.ToArray(), rows);
        ws.Range(first + 1, 1, first + 2, cols.Count).Style.Font.SetFontColor(Faint).Font.SetItalic();
        ws.Row(row).Height = 45;
        // The row of this week stands out.
        var mine = weeks.FindIndex(w => w.Id == r.Week.Id);
        if (mine >= 0) ws.Range(first + 3 + mine, 1, first + 3 + mine, cols.Count).Style.Font.SetBold();
    }

    /// <summary>An input file as uploaded: every column of every row (kept on each row as header → value).</summary>
    private static void Raw(IXLWorksheet ws, KpiWeekResult r, string title, IEnumerable<string?> rowJson)
    {
        var row = Title(ws, r, title);
        var rows = rowJson.Select(j => string.IsNullOrEmpty(j) ? new Dictionary<string, string?>() : JsonSerializer.Deserialize<Dictionary<string, string?>>(j) ?? []).ToList();
        if (rows.Count == 0) { ws.Cell(row, 1).Value = "Not uploaded."; return; }
        var headers = new List<string>();
        foreach (var d in rows) foreach (var k in d.Keys) if (!headers.Contains(k)) headers.Add(k);
        for (var c = 0; c < headers.Count; c++)
        {
            ws.Cell(row, c + 1).Value = headers[c];
            ws.Cell(row, c + 1).Style.Font.SetBold().Fill.SetBackgroundColor(Head);
        }
        ws.Cell(row + 1, 1).InsertData(rows.Select(d => headers.Select(h => (object?)d.GetValueOrDefault(h) ?? "").ToArray()));
        ws.Range(row + 1, 1, row + rows.Count, headers.Count).Style.NumberFormat.Format = "@";
        ws.Columns(1, headers.Count).Width = 18;
        ws.Range(row, 1, row + rows.Count, headers.Count).SetAutoFilter();
    }

    /// <summary>The cancellation form as uploaded: A date … I rescheduled (column F, not used by the KPIs, is not kept).</summary>
    private static void CancellationInput(IXLWorksheet ws, KpiWeekResult r, List<KpiCancellationRow> rows)
    {
        var row = Title(ws, r, $"Same-day cancellations — {r.Week.CancellationFile ?? "not uploaded"}");
        Table(ws, row, 1, null,
            [new("DATE", null, 12), new("PATIENT NAME", null, 30), new("PATIENT ID#", null, 13), new("SURGEON", null, 28), new("PROCEDURE", null, 34),
             new("(not used)", null, 10), new("(Specify Reason)", null, 34), new("Cancellation reason", null, 24), new("Rescheduled (Yes / No)", null, 12)],
            rows.Select(c => new object?[] { c.CancelledOn is { } d ? d : c.DateText, c.PatientName, c.PatientId, c.Surgeon, c.ProcedureName, null, c.SpecifyReason, c.Reason, c.Rescheduled }));
    }

    private static void Checks(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Data checks — READY when nothing reads CHECK");
        var first = row + 1;
        Table(ws, row, 1, null, [new("Check", null, 50), new("Result", null, 40), new("Status", null, 10), new("Hint", null, 60)],
            r.Checks.Select(c => new object?[] { c.Check, c.Result, c.Status, c.Hint }));
        for (var i = 0; i < r.Checks.Count; i++)
            ws.Cell(first + i, 3).Style.Font.SetBold().Font.SetFontColor(r.Checks[i].Status is "OK" or "READY" ? Good : r.Checks[i].Status == "CHECK" ? Bad : Faint);
    }
}
