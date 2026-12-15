using System.Text.Json;
using ClosedXML.Excel;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The output workbook of one hospital's week: KPI Ref (every KPI with the previous week, the change and the 4-week
/// rolling value), the dashboards, the rejection and cancellation lists, the above-target cases (patient IDs masked),
/// trends and the data checks; then the three input tabs with the rows exactly as they were uploaded.
/// The group workbook puts the three hospitals side by side for one reporting week.
/// Charts are given as their tables (with in-cell bars), since the figures are what get copied into reports.
/// </summary>
public static class KpiExcelExport
{
    private const string Pct = "0.0%", Int = "#,##0";
    private static readonly XLColor Head = XLColor.FromHtml("#E6F2F1"), Accent = XLColor.FromHtml("#0F766E"), Good = XLColor.FromHtml("#15803D"),
        Bad = XLColor.FromHtml("#B91C1C"), Faint = XLColor.FromHtml("#6B7280"), Warn = XLColor.FromHtml("#FEF3C7");

    /// <summary>The week's stored rows of its source files, in file order.</summary>
    public sealed record Inputs(List<KpiAdmissionRow> Admissions, List<KpiApprovalRow> Approvals, List<KpiCancellationRow> Cancellations, List<KpiSsiRow> Ssi);

    public static byte[] Build(KpiWeekResult r, KpiWeekComparison cmp, KpiTrends trends, Inputs inputs, IReadOnlyDictionary<string, string> groupNames)
    {
        using var wb = new XLWorkbook();
        KpiRef(wb.AddWorksheet("KPI Ref"), r, cmp, groupNames);
        Opd(wb.AddWorksheet("OPD"), r);
        Er(wb.AddWorksheet("ER"), r);
        Booking(wb.AddWorksheet("Booking"), r);
        IntraOp(wb.AddWorksheet("Intra-op"), r);
        Supporting(wb.AddWorksheet("Supporting"), r);
        Rejections(wb.AddWorksheet("Rejection Reasons"), r);
        Cancellations(wb.AddWorksheet("Cancellations"), r);
        Above(wb.AddWorksheet("Above target"), r);
        Trends(wb.AddWorksheet("Trends"), r, trends);
        Checks(wb.AddWorksheet("Data checks"), r);
        Raw(wb.AddWorksheet("INPUT Admission Requests"), r, $"Consolidated Admission Requests — {r.Week.AdmissionFile}", inputs.Admissions.Select(x => x.RowJson));
        Raw(wb.AddWorksheet("INPUT Approval Desk"), r, $"Approval Desk report — {r.Week.ApprovalFile}", inputs.Approvals.Select(x => x.RowJson));
        CancellationInput(wb.AddWorksheet("INPUT Cancellations"), r, inputs.Cancellations);
        SsiInput(wb.AddWorksheet("INPUT SSI Report"), r, inputs.Ssi);
        return Save(wb);
    }

    /// <summary>The group overview: one row per KPI, the three hospitals and the group total, with each one's previous week and change.</summary>
    public static byte[] BuildGroup(KpiGroup g, IReadOnlyDictionary<string, string> groupNames)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Group overview");
        ws.Cell(1, 1).Value = "OR PERFORMANCE — GROUP OVERVIEW";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(15).Font.SetFontColor(Accent);
        ws.Cell(2, 1).Value = g.WeekStart is null ? "No weeks yet." :
            $"Week {Dmy(g.WeekStart)} – {Dmy(g.WeekEnd)} (Sunday–Saturday) · " +
            string.Join(" · ", g.Hospitals.Select(h => $"{h.Name}: {h.WeekTitle ?? "no week"}")) + $" · exported {DateTime.Now:dd/MM/yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.SetFontColor(Faint);
        var row = 4;
        var cols = new List<Col> { new("Code", null, 7), new("KPI", null, 42), new("Better", null, 8), new("Target", null, 10) };
        foreach (var h in g.Hospitals) { cols.Add(new(h.Name, null, 12)); cols.Add(new("vs prev.", null, 10)); }
        cols.Add(new("Group", null, 12)); cols.Add(new("vs prev.", null, 10)); cols.Add(new("Best", null, 14)); cols.Add(new("Worst", null, 14));
        foreach (var grp in g.Kpis.GroupBy(k => k.Group).OrderBy(x => Order(groupNames, x.Key)))
        {
            var rows = grp.ToList();
            var first = row + 2;
            row = Table(ws, row, 1, groupNames.GetValueOrDefault(grp.Key, grp.Key), cols.ToArray(), rows.Select(k =>
            {
                var v = new List<object?> { k.Code, k.Name, Better(k.Better), k.Target };
                foreach (var h in g.Hospitals) { var c = k.Hospitals.GetValueOrDefault(h.Slug); v.Add(c?.Value); v.Add(c?.Change); }
                v.Add(k.Total.Value); v.Add(k.Total.Change);
                v.Add(g.Hospitals.FirstOrDefault(h => h.Slug == k.Best)?.Name); v.Add(g.Hospitals.FirstOrDefault(h => h.Slug == k.Worst)?.Name);
                return v.ToArray();
            }));
            for (var i = 0; i < rows.Count; i++)
            {
                var k = rows[i];
                ws.Cell(first + i, 4).Style.NumberFormat.Format = Fmt(k.Unit);
                var col = 5;
                foreach (var c in g.Hospitals.Select(h => k.Hospitals.GetValueOrDefault(h.Slug)).Append(k.Total))
                {
                    ws.Cell(first + i, col).Style.NumberFormat.Format = Fmt(k.Unit);
                    ws.Cell(first + i, col).Style.Font.SetFontColor(c?.Status == "on" ? Good : c?.Status == "off" ? Bad : XLColor.Black);
                    ws.Cell(first + i, col + 1).Style.NumberFormat.Format = ChangeFmt(k.Unit);
                    ws.Cell(first + i, col + 1).Style.Font.SetFontColor(c?.Direction == "better" ? Good : c?.Direction == "worse" ? Bad : Faint);
                    col += 2;
                }
                ws.Cell(first + i, col - 2).Style.Font.SetBold();
            }
        }
        ws.Cell(row, 1).Value = "Group = all three hospitals together: rates are Σ numerators ÷ Σ denominators, means and medians of every case, counts summed. " +
            "Value colour = on / off target (each hospital's own target); vs prev. colour = better / worse than the previous week.";
        ws.Cell(row, 1).Style.Font.SetFontColor(Faint).Font.SetItalic();
        return Save(wb);
    }

    private static byte[] Save(XLWorkbook wb)
    {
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
        ws.Cell(2, 1).Value = $"{r.Week.Hospital.Name} · {r.Week.Title} · {Dmy(r.Week.WeekStart)} – {Dmy(r.Week.WeekEnd)} (Sunday–Saturday) · status {r.Week.Status} · exported {DateTime.Now:dd/MM/yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.SetFontColor(Faint);
        return 4;
    }

    private sealed record Col(string Header, string? Format = null, double Width = 14, bool Bar = false);

    /// <summary>A titled table at (row, col); returns the row after it.</summary>
    /// <summary>A group's place in the groups' order (unknown groups last).</summary>
    private static int Order(IReadOnlyDictionary<string, string> groupNames, string key)
    {
        var i = groupNames.Keys.ToList().IndexOf(key);
        return i < 0 ? int.MaxValue : i;
    }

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
    private static string Fmt(string unit) => unit switch { "%" => Pct, "days" => "0.00", "hours" => "0.0", "min" => "0", _ => Int };
    private static string ChangeFmt(string unit) => unit switch { "%" => "+0.0%;-0.0%;0.0%", "days" => "+0.00;-0.00;0.00", "hours" => "+0.0;-0.0;0.0", "min" => "+0;-0;0", _ => "+#,##0;-#,##0;0" };
    private static string Better(string b) => b switch { "higher" => "↑", "lower" => "↓", _ => "–" };
    private static KpiValue K(KpiWeekResult r, string code) => r.Kpis.First(k => k.Code == code);
    private static string StatusText(KpiValue k) => k.Status switch { "on" => "On target", "off" => "Off target", "nodata" => "No data", _ => "No target" };
    private static string BasisText(KpiValue k) =>
        (k.Numerator is not null && k.Denominator is not null ? $"{k.Numerator} of {k.Denominator}" : $"n = {k.Basis ?? 0}") + (k.Detail is null ? "" : $" · {k.Detail}");

    /// <summary>The KPI cards of a dashboard: one row per KPI with baseline, this week, target, status and basis.</summary>
    private static int Cards(IXLWorksheet ws, int row, KpiWeekResult r, string title, params string[] codes)
    {
        var start = row + 2;
        var next = Table(ws, row, 1, title,
            [new("Code", null, 7), new("KPI", null, 44), new("Baseline", null, 11), new("This week", null, 11), new("Target", null, 11), new("Status", null, 12),
             new("Gap", null, 10), new("Basis", null, 50)],
            codes.Select(c => K(r, c)).Select(k => new object?[] { k.Code, k.Name, k.Baseline, k.Value, k.Target, StatusText(k), k.Gap, BasisText(k) }));
        for (var i = 0; i < codes.Length; i++)
        {
            var k = K(r, codes[i]);
            foreach (var c in new[] { 3, 4, 5, 7 }) ws.Cell(start + i, c).Style.NumberFormat.Format = Fmt(k.Unit);
            ws.Cell(start + i, 4).Style.Font.SetBold();
            ws.Cell(start + i, 6).Style.Font.SetFontColor(k.Status == "on" ? Good : k.Status == "off" ? Bad : Faint).Font.SetBold();
            ws.Cell(start + i, 8).Style.Alignment.SetWrapText(true);
        }
        return next;
    }

    // ── Tabs ────────────────────────────────────────────────────────────────

    private static void KpiRef(IXLWorksheet ws, KpiWeekResult r, KpiWeekComparison cmp, IReadOnlyDictionary<string, string> groupNames)
    {
        var row = Title(ws, r, "OR PERFORMANCE — KPI reference, this week against the previous week");
        Col[] cols =
        [
            new("Code", null, 7), new("KPI", null, 42), new("Better", null, 8), new("Baseline", null, 11), new("Target", null, 11),
            new("This week", null, 11), new("Previous week", null, 12), new("Change", null, 10), new("Trend", null, 10), new("4-week rolling", null, 12),
            new("Status", null, 12), new("Basis", null, 40), new("Calculation method", null, 60), new("Source", null, 30),
        ];
        foreach (var grp in r.Kpis.GroupBy(k => k.Group).OrderBy(x => Order(groupNames, x.Key)))
        {
            var list = grp.ToList();
            var first = row + 2;
            row = Table(ws, row, 1, groupNames.GetValueOrDefault(grp.Key, grp.Key), cols, list.Select(k =>
            {
                var c = cmp.Kpis.FirstOrDefault(x => x.Code == k.Code);
                return new object?[]
                {
                    k.Code, k.Name, Better(k.Better), k.Baseline, k.Target, k.Value, c?.Previous, c?.Change,
                    c?.Direction switch { "better" => "Better", "worse" => "Worse", "same" => "Same", _ => "" },
                    c?.Rolling4, StatusText(k), BasisText(k), k.Method, k.Source,
                };
            }));
            for (var i = 0; i < list.Count; i++)
            {
                var k = list[i];
                var dir = cmp.Kpis.FirstOrDefault(x => x.Code == k.Code)?.Direction;
                foreach (var c in new[] { 4, 5, 6, 7, 10 }) ws.Cell(first + i, c).Style.NumberFormat.Format = Fmt(k.Unit);
                ws.Cell(first + i, 8).Style.NumberFormat.Format = ChangeFmt(k.Unit);
                ws.Cell(first + i, 6).Style.Font.SetBold();
                ws.Range(first + i, 8, first + i, 9).Style.Font.SetFontColor(dir == "better" ? Good : dir == "worse" ? Bad : Faint);
                ws.Cell(first + i, 11).Style.Font.SetFontColor(k.Status == "on" ? Good : k.Status == "off" ? Bad : Faint).Font.SetBold();
            }
        }
        ws.Column(13).Style.Alignment.SetWrapText(true);
        var e = r.Entries;
        Table(ws, row, 1, "Week",
            [new("Item", null, 44), new("Value", null, 60)],
            [
                ["Hospital", r.Week.Hospital.Name],
                ["Title", r.Week.Title], ["Reporting week", $"{Dmy(r.Week.WeekStart)} – {Dmy(r.Week.WeekEnd)}" + (r.Week.WeekStartFixed ? " (set by hand)" : " (from the request dates)")],
                ["Previous week", cmp.Previous?.Title ?? "none"],
                ["Cases performed", $"{r.Booking.CasesPerformed} " + CasesSource(r.Booking.CasesSource)],
                ["Anaesthesia duration entered", r.IntraOp.Source == "ssi" ? "not needed (SSI report)" : e.AnaesthesiaMinutes is { } m ? $"{m:0} min average" + (e.AnaesthesiaCases is { } n ? $" over {n} cases" : "") : "not entered"],
                ["Consolidated Admission Requests", $"{r.Week.AdmissionFile} · {r.Week.AdmissionRows} rows"],
                ["Approval Desk report", $"{r.Week.ApprovalFile} · {r.Week.ApprovalRows} rows"],
                ["Same-day cancellations", $"{r.Week.CancellationFile ?? "not uploaded"} · {r.Week.CancellationRows} rows"],
                ["SSI report", $"{r.Week.SsiFile ?? "not uploaded with this week"} · {r.Week.SsiRows} rows"],
                ["Data checks", r.Week.Status == "READY" ? "READY — none failed" : r.Week.Status],
            ]);
    }

    private static readonly Col[] ClinicCols =
        [new("Clinic", null, 34), new("Requests", Int, 12), new("Reached", Int, 10), new("Rate", Pct, 12, Bar: true)];
    private static readonly Col[] GroupCols =
        [new("Name", null, 34), new("Approved", Int, 10), new("Partial", Int, 10), new("DisApproved", Int, 12), new("In progress", Int, 11), new("Cancelled", Int, 10), new("Rejection rate", Pct, 13, Bar: true)];
    private static object?[] G(KpiApprovalGroup g) => [g.Name, g.Approved, g.Partial, g.DisApproved, g.InProgress, g.Cancelled, g.Rate];
    private static readonly Col[] ReasonCols = [new("Reason", null, 34), new("Count", Int, 10), new("Share", Pct, 10, Bar: true)];

    private static string CasesSource(string s) => s switch { "typed" => "(typed on the week)", "ssi" => "(SSI report)", _ => "(admissions file: no SSI report)" };

    private static void Opd(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "OPD — admission request to OR");
        row = Cards(ws, row, r, "KPIs", "A2", "A3", "A4", "A5", "A9");
        row = Table(ws, row, 1, "A9 · Elective (OPD) share of performed cases, by clinic",
            [new("Clinic / specialty", null, 34), new("Cases", Int, 8), new("OPD", Int, 8), new("ER", Int, 8), new("Origin unknown", Int, 12), new("Elective", Pct, 12, Bar: true)],
            r.IntraOp.Origins.Select(c => new object?[] { c.Clinic, c.Cases, c.Opd, c.Er, c.Unknown, c.Elective }),
            "Origin from the matched admission request's Admitted From ER; cases with no match are left out of A9.");
        row = Table(ws, row, 1, "OPD requests with an OR reservation, by clinic", ClinicCols,
            r.Opd.Clinics.Select(c => new object?[] { c.Clinic, c.Requests, c.Reached, c.Rate })
                .Append(["All OPD requests", r.Opd.Requests, r.Opd.Reserved, r.Opd.Requests > 0 ? (double)r.Opd.Reserved / r.Opd.Requests : null]));
        var sum = r.Insurance.Reasons.Sum(x => x.Count);
        row = Table(ws, row, 1, "B4 · Insurance rejection categories", ReasonCols,
            r.Insurance.Reasons.Select(x => new object?[] { x.Reason, x.Count, x.Share }).Append(["Total", sum, sum > 0 ? 1.0 : null]),
            (r.Insurance.ReasonsFromReport ? "Categories from the report's rejection reasons sheet." : "Categories from the rejection reason mapping (Settings).") +
            (r.Insurance.DuplicatesRemoved > 0 ? $" {r.Insurance.DuplicatesRemoved} duplicate approval rows removed." : ""));
        row = Table(ws, row, 1, "Approval status (in scope)", [new("Status", null, 34), new("Count", Int, 10), new("Share", Pct, 10)],
            r.Insurance.Statuses.Select(x => new object?[] { x.Status, x.Count, x.Share }));
        row = Table(ws, row, 1, "B3 · Insurance rejection by clinic", GroupCols, r.Insurance.ByClinic.Select(G));
        row = Table(ws, row, 1, "Insurance rejection by doctor", GroupCols, r.Insurance.ByDoctor.Select(G));
        Table(ws, row, 1, "B2 · Doctors by OPD admission requests", [new("Rank", Int, 6), new("Doctor", null, 34), new("Clinic", null, 28), new("OPD admission requests", Int, 14, Bar: true)],
            r.Opd.Doctors.Select(d => new object?[] { d.Rank, d.Doctor, d.Clinic, d.Requests }));
    }

    private static void Er(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "ER — admission request to surgery");
        row = Cards(ws, row, r, "KPI", "A8");
        Table(ws, row, 1, "ER requests that reached surgery within 14 days, by clinic", ClinicCols,
            r.Er.Clinics.Select(c => new object?[] { c.Clinic, c.Requests, c.Reached, c.Rate })
                .Append(["All ER requests", r.Er.Requests, r.Er.ReachedSurgery, r.Er.Requests > 0 ? (double)r.Er.ReachedSurgery / r.Er.Requests : null]));
    }

    private static void Booking(IXLWorksheet ws, KpiWeekResult r)
    {
        var b = r.Booking;
        var row = Title(ws, r, "Booking — same-day cancellations");
        row = Cards(ws, row, r, "KPIs", "A6", "A7", "D6");
        var sum = b.Reasons.Sum(x => x.Count);
        row = Table(ws, row, 1, "B7 · Cancellation reasons (categories of the cancellation reason mapping)", ReasonCols,
            b.Reasons.Select(x => new object?[] { x.Reason, x.Count, x.Share }).Append(["Total", sum, sum > 0 ? 1.0 : null]));
        row = Table(ws, row, 1, "Cancellation breakdown — rescheduled vs not", [new("Component", null, 34), new("Rate", "0.00%", 10, Bar: true)],
            [["Cancellation rate", b.Rate], ["Not rescheduled", b.RateNotRescheduled], ["Rescheduled", b.RateRescheduled]]);
        Table(ws, row, 1, "Counts", [new("Item", null, 34), new("Value", Int, 12)],
            [["Same-day cancellations", b.Cancellations], ["Cases performed " + CasesSource(b.CasesSource), b.CasesPerformed],
             ["Rescheduled = Yes", b.Rescheduled], ["Patient no-show", b.NoShows]]);
    }

    private static void IntraOp(IXLWorksheet ws, KpiWeekResult r)
    {
        var io = r.IntraOp;
        var row = Title(ws, r, "Intra-op — theatre time and on-time starts" + (io.Source == "ssi" ? " (SSI report)" : io.Source == "admissions" ? " (admissions file: no SSI report)" : ""));
        row = Cards(ws, row, r, "KPIs", r.Kpis.Where(k => k.Group == "C").Select(k => k.Code).ToArray());
        row = Table(ws, row, 1, "By OR room",
            [new("Room", null, 20), new("Cases", Int, 8), new("Room minutes", Int, 12), new("First cases", Int, 10),
             new("First on time", Int, 12), new("Mean turnover (min)", "0", 14)],
            io.Rooms.Select(x => new object?[] { x.Room, x.Cases, x.RoomMinutes, x.FirstCases, x.FirstOnTime, x.MeanTurnover }),
            io.SessionsSet ? $"Capacity this week: {io.StaffedMinutes:#,##0} minutes." : "Set the hospital's weekly hour capacity (Settings → Hospitals) to get utilisation.");
        row = Table(ws, row, 1, io.Source == "ssi" ? "By specialty" : "By clinic",
            [new("Clinic", null, 34), new("Cases", Int, 8), new("Mean room time (min)", "0", 14), new("Mean operation (min)", "0", 14)],
            io.Clinics.Select(x => new object?[] { x.Clinic, x.Cases, x.MeanRoomMinutes, x.MeanOperationMinutes }));
        Table(ws, row, 1, "Booked duration", [new("Item", null, 44), new("Value", Pct, 12)],
            [["Cases over the booked duration by > 15%", io.Overrun], ["Cases under the booked duration by > 15%", io.EarlyFinish]],
            $"{io.CasesWithTimes} of {io.Cases} cases have room and operation times.");
    }

    private static void Supporting(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Supporting KPIs and data quality");
        row = Cards(ws, row, r, "Supporting KPIs", r.Kpis.Where(k => k.Group == "D").Select(k => k.Code).ToArray());
        Cards(ws, row, r, "Data quality", r.Kpis.Where(k => k.Group == "B").Select(k => k.Code).ToArray());
    }

    private static void Rejections(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Rejection reasons — DisApproved approvals in scope");
        var first = row + 2;
        var list = r.Insurance.RejectionList;
        Table(ws, row, 1, $"{list.Count(x => x.Category != "Unclassified")} of {list.Count} rejections categorised",
            [new("#", Int, 5), new("Approval no", null, 14), new("Approval date", null, 13), new("Clinic", null, 26), new("Doctor", null, 30), new("Insurance company", null, 36),
             new("Rejection reason (Last Remark)", null, 60), new("Category", null, 16), new("From", null, 26)],
            list.Select(x => new object?[] { x.No, x.ApprovalNo, Date(x.ApprovalDate), x.Clinic, x.Doctor, x.Company, x.Remark, x.Category, x.Rule }));
        ws.Column(7).Style.Alignment.SetWrapText(true);
        for (var i = 0; i < list.Count; i++)
            if (list[i].Category == "Unclassified") ws.Range(first + i, 1, first + i, 9).Style.Fill.SetBackgroundColor(Warn);
    }

    private static void Cancellations(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "Same-day cancellations — rows of the cancellations file (only rows dated inside the week are counted)");
        Table(ws, row, 1, null,
            [new("Row", Int, 6), new("Date", null, 12), new("Patient ID", null, 13), new("Patient name", null, 30), new("Surgeon", null, 28), new("Procedure", null, 34),
             new("Reason", null, 22), new("Specify reason", null, 34), new("Category", null, 22), new("Rescheduled", null, 12), new("Counted", null, 10), new("Problem", null, 30)],
            r.Booking.Cases.Select(c => new object?[] { c.RowNo, Date(c.Date) is { } d ? d : c.Date, c.PatientId, c.PatientName, c.Surgeon, c.Procedure, c.Reason, c.SpecifyReason, c.Category, c.Rescheduled, c.Counted, c.Problem }));
    }

    private static void Above(IXLWorksheet ws, KpiWeekResult r)
    {
        var row = Title(ws, r, "B5 · OPD cases above the lead-time targets, worst first (patient IDs masked)");
        Col[] cols = [new("#", Int, 5), new("Patient ID", null, 13), new("Doctor", null, 30), new("Clinic", null, 26), new("Request no", null, 14), new("Days", "0.00", 9, Bar: true)];
        object?[] Row(KpiLeadCase c) => [c.Rank, c.PatientId, c.Doctor, c.Clinic, c.RequestNo, c.Days];
        row = Table(ws, row, 1, $"Request → anaesthesia clearance above target ({r.Opd.ClearTarget:0.##} days)", cols, r.Opd.RequestToClearAbove.Select(Row));
        Table(ws, row, 1, $"Clearance → OR reservation above target ({r.Opd.ReservationTarget:0.##} days)", cols, r.Opd.ClearToReservationAbove.Select(Row));
    }

    private static void Trends(IXLWorksheet ws, KpiWeekResult r, KpiTrends t)
    {
        var row = Title(ws, r, "Trends — every week of the hospital up to this one, oldest first");
        var weeks = t.Weeks.Where(w => string.CompareOrdinal(w.WeekStart, r.Week.WeekStart) <= 0).ToList();
        var cols = new List<Col> { new("Week", null, 30), new("Week start", null, 12) };
        cols.AddRange(t.Kpis.Select(k => new Col($"{k.Code} {k.Name}", Fmt(k.Unit), 16)));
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

    private static void SsiInput(IXLWorksheet ws, KpiWeekResult r, List<KpiSsiRow> rows)
    {
        var row = Title(ws, r, $"SSI report — {r.Week.SsiFile ?? "not uploaded with this week (a report uploaded with another week may cover it)"}");
        Table(ws, row, 1, null,
            [new("Record", null, 10), new("Surgery date", null, 12), new("Patient ID", null, 12), new("AdmissionNo", null, 12), new("OTReservationID", null, 14), new("OR room", null, 8),
             new("Procedure", null, 34), new("Specialty", null, 22), new("Status", null, 8), new("Surgeon", null, 26), new("Room in", null, 8), new("Op start", null, 8),
             new("Op end", null, 8), new("Room out", null, 8), new("Anaes start", null, 9), new("Anaes end", null, 9)],
            rows.Select(s => new object?[] { s.SsiId, s.SurgeryDate, s.PatientId, s.AdmissionNo, s.OtReservationId, s.OrRoom, s.ProcedureName, s.Specialty, s.Status, s.Surgeon,
                s.RoomIn, s.OperationStart, s.OperationEnd, s.RoomOut, s.AnaesthesiaStart, s.AnaesthesiaEnd }));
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
