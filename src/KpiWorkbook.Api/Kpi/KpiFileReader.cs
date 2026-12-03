using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;

namespace KpiWorkbook.Api.Kpi;

/// <summary>One sheet of an uploaded file: every row as raw cell values (string, double, DateTime, bool or null).</summary>
public sealed record KpiSheet(string Name, List<object?[]> Rows);

/// <summary>A table found in a sheet: the header row and the data rows below it.</summary>
public sealed record KpiTable(string Sheet, int HeaderRow, string[] Headers, List<object?[]> Rows)
{
    /// <summary>Column index of a header, matched without case and surrounding spaces; -1 when absent.</summary>
    public int Col(string header) => Array.FindIndex(Headers, h => string.Equals(h.Trim(), header.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads the KPI Workbook source files: the HIS exports come as .xls (BIFF) or .xlsx, and CSV is accepted too.
/// Title rows above the header are allowed, as in the workbook's own paste instructions.
/// </summary>
public static class KpiFileReader
{
    static KpiFileReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static List<KpiSheet> Read(string fileName, Stream stream)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        ms.Position = 0;
        IExcelDataReader reader;
        try
        {
            reader = ext == ".csv"
                ? ExcelReaderFactory.CreateCsvReader(ms)
                : ext is ".xls" or ".xlsx" or ".xlsm" or ".xlsb"
                    ? ExcelReaderFactory.CreateReader(ms)
                    : throw new KpiFileException($"{fileName}: upload an Excel file (.xls or .xlsx) or a CSV file.");
        }
        catch (KpiFileException) { throw; }
        catch (Exception e) { throw new KpiFileException($"{fileName} could not be opened as a spreadsheet ({e.Message})."); }

        var sheets = new List<KpiSheet>();
        using (reader)
        {
            do
            {
                var rows = new List<object?[]>();
                while (reader.Read())
                {
                    var row = new object?[reader.FieldCount];
                    for (var i = 0; i < row.Length; i++) row[i] = reader.GetValue(i);
                    rows.Add(row);
                }
                sheets.Add(new KpiSheet(reader.Name ?? $"Sheet{sheets.Count + 1}", rows));
            } while (reader.NextResult());
        }
        return sheets;
    }

    /// <summary>
    /// The first table, in the preferred sheet then the others, whose header row (within the first 25 rows) holds
    /// every one of the <paramref name="mustHave"/> headers. Data stops at the trailing blank rows.
    /// </summary>
    public static KpiTable? FindTable(List<KpiSheet> sheets, string[] mustHave, string? preferSheet = null)
    {
        var ordered = sheets.OrderBy(s => preferSheet is not null && string.Equals(s.Name.Trim(), preferSheet, StringComparison.OrdinalIgnoreCase) ? 0 : 1);
        foreach (var sheet in ordered)
        {
            for (var r = 0; r < Math.Min(25, sheet.Rows.Count); r++)
            {
                var headers = sheet.Rows[r].Select(v => Text(v) ?? "").ToArray();
                if (!mustHave.All(m => headers.Any(h => string.Equals(h.Trim(), m, StringComparison.OrdinalIgnoreCase)))) continue;
                var data = sheet.Rows.Skip(r + 1).ToList();
                while (data.Count > 0 && data[^1].All(v => Text(v) is null)) data.RemoveAt(data.Count - 1);
                return new KpiTable(sheet.Name, r + 1, headers, data);
            }
        }
        return null;
    }

    /// <summary>A cell as text: trimmed, null when empty; whole numbers without ".0" (IDs read as numbers).</summary>
    public static string? Text(object? v)
    {
        var s = v switch
        {
            null or DBNull => null,
            string x => x,
            double d when d == Math.Floor(d) && Math.Abs(d) < 1e15 => d.ToString("0", CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.TimeOfDay == TimeSpan.Zero ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            bool b => b ? "TRUE" : "FALSE",
            _ => Convert.ToString(v, CultureInfo.InvariantCulture),
        };
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static readonly string[] DateFormats =
    [
        "MMM d yyyy h:mmtt", "MMM d yyyy hh:mmtt", "MMM dd yyyy h:mmtt", "MMM dd yyyy hh:mmtt", "MMM d yyyy",
        "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy h:mm tt", "dd/MM/yyyy", "d/M/yyyy HH:mm", "d/M/yyyy",
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd",
    ];

    /// <summary>
    /// A date-time from a real Excel date, an Excel serial number, or text. Text is read day-first (dd/mm/yyyy)
    /// as the hospital forms write it, or as the HIS writes it ("Nov 22 2026 12:20AM").
    /// </summary>
    public static DateTime? Date(object? v)
    {
        switch (v)
        {
            case null or DBNull: return null;
            case DateTime dt: return dt;
            case double d when d > 20000 && d < 80000: return DateTime.FromOADate(d);
        }
        var s = Text(v);
        if (s is null || s == "0") return null;
        s = Regex.Replace(s, @"\s+", " ");
        s = Regex.Replace(s, @"(\d)\s*([AaPp][Mm])$", "$1$2");
        if (DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed)) return parsed;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial > 20000 && serial < 80000) return DateTime.FromOADate(serial);
        return null;
    }
}

public sealed class KpiFileException(string message) : Exception(message);
