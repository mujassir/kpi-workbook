using System.Globalization;
using System.Text.RegularExpressions;

namespace KpiWorkbook.Api.Kpi;

/// <summary>One week column of a compiled WDS workbook's KPI Ref tab.</summary>
/// <param name="Header">"Week 1", "Week 2", … as written.</param>
/// <param name="Label">The date label below it ("29 Nov–5 Dec"), as written.</param>
/// <param name="WeekStart">The Sunday the label reads as (yyyy-MM-dd); null when it cannot be read. The labels are not always kept up to date: check it.</param>
/// <param name="Existing">The hospital's week already on that start, if any; ExistingImported = it holds only imported values (it is replaced).</param>
public sealed record PastWeekColumn(int Col, string Header, string? Label, string? WeekStart, Dictionary<string, double?> Values,
    KpiWeekRef? Existing, bool ExistingImported);

public sealed record PastWeeksPreview(string FileName, string Hospital, List<KpiTargetDto> Kpis, List<PastWeekColumn> Weeks, List<string> Notes);

/// <summary>One column to import, with the week start the user confirmed.</summary>
public sealed record PastWeekChoice(int Col, string WeekStart);

public sealed record PastWeeksResult(int Created, int Replaced, List<string> Skipped);

/// <summary>
/// Reads the week columns of a compiled WDS workbook's KPI Ref tab: a row of "Week 1", "Week 2", … headers, the date
/// labels below them, and the value of each KPI row (A2–A8; the clinic conversion row is left out) in each column.
/// </summary>
public static class PastWeeksImport
{
    private static readonly Regex WeekHeader = new(@"^Week\s*\d+$", RegexOptions.IgnoreCase);
    private static readonly Regex DateLabel = new(@"^(\d{1,2})\s*([A-Za-z]{3,})?\s*[–—-]\s*(\d{1,2})\s*([A-Za-z]{3,})\.?(?:\s+(\d{4}))?", RegexOptions.Compiled);

    public sealed record Column(int Col, string Header, string? Label, DateTime? Start, Dictionary<string, double?> Values);

    public static (List<Column> Columns, List<string> Notes) Read(string fileName, Stream content)
    {
        List<KpiSheet> sheets;
        try { sheets = KpiFileReader.Read(fileName, content); }
        catch (KpiFileException e) { throw AppError.Invalid(e.Message); }
        var kpiRef = SettingsImport.Sheet(sheets, "KPI Ref")
            ?? throw AppError.Invalid($"{fileName} is not a compiled WDS workbook: it has no KPI Ref tab.");
        var rows = SettingsImport.KpiRefRows(kpiRef);
        if (rows.Count == 0) throw AppError.Invalid($"{fileName}: no KPI rows found on the KPI Ref tab (process blocks with # · KPI · Baseline headers).");

        int headerRow = -1;
        List<(int Col, string Text)> headers = [];
        for (var r = 0; r < Math.Min(30, kpiRef.Rows.Count) && headerRow < 0; r++)
        {
            var hs = kpiRef.Rows[r].Select((c, i) => (Col: i, Text: KpiFileReader.Text(c) ?? "")).Where(x => WeekHeader.IsMatch(x.Text.Trim())).ToList();
            if (hs.Count >= 1) { headerRow = r; headers = hs; }
        }
        if (headerRow < 0) throw AppError.Invalid($"{fileName}: no \"Week 1\", \"Week 2\", … columns found on the KPI Ref tab.");

        var notes = new List<string>();
        var labelRow = headerRow + 1 < kpiRef.Rows.Count ? kpiRef.Rows[headerRow + 1] : [];
        var year = labelRow.Select(c => KpiFileReader.Text(c) ?? "").Select(t => Regex.Match(t, @"\b(20\d\d)\b")).FirstOrDefault(m => m.Success) is { } y
            ? int.Parse(y.Groups[1].Value, CultureInfo.InvariantCulture) : DateTime.Today.Year;
        var columns = new List<Column>();
        foreach (var (col, text) in headers)
        {
            var values = rows.ToDictionary(r => r.Code, r => SettingsImport.Number(kpiRef.Rows[r.Row], col));
            if (values.Values.All(v => v is null)) continue;
            var label = SettingsImport.At(labelRow, col);
            DateTime? start = label is null ? null : Start(label, year);
            columns.Add(new Column(col, text.Trim(), label, start is { } s ? KpiCalculator.Sunday(s) : null, values));
        }
        if (columns.Count == 0) notes.Add("No week column holds a value.");
        notes.Add("The workbook's KPI 1 (clinic conversion) was removed in spec v1.1 and is not imported. A3 and A4 are imported as the workbook writes them.");
        if (columns.Any(c => c.Start is null)) notes.Add("Some week labels could not be read as dates: set their week start before importing.");
        return (columns, notes);
    }

    /// <summary>"29 Nov–5 Dec" → 29 Nov; "27 Dec–2 Jan 2027" → 27 Dec 2026; "10–16 May" → 10 May. The year is the label's (of its end) or the sheet's.</summary>
    public static DateTime? Start(string label, int year)
    {
        var m = DateLabel.Match(label.Trim());
        if (!m.Success) return null;
        int? Month(string s) => DateTime.TryParseExact(s.Length > 3 ? s[..3] : s, "MMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Month : null;
        var endMonth = Month(m.Groups[4].Value);
        var startMonth = m.Groups[2].Success && m.Groups[2].Value != "" ? Month(m.Groups[2].Value) : endMonth;
        if (startMonth is null || endMonth is null) return null;
        var endYear = m.Groups[5].Success ? int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture) : year;
        var startYear = startMonth > endMonth ? endYear - 1 : endYear;
        var day = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return day >= 1 && day <= DateTime.DaysInMonth(startYear, startMonth.Value) ? new DateTime(startYear, startMonth.Value, day) : null;
    }
}
