using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KpiWorkbook.SyncData;

/// <summary>One result set of a report procedure: its column names and rows, values typed as a spreadsheet gives them.</summary>
public sealed record SyncResultSet(string[] Columns, List<object?[]> Rows);

/// <summary>
/// The result sets of a report procedure as stored in <see cref="SyncSnapshot.ResultSetsJson"/>, and back.
/// Values keep the types the Excel reader gives for a sheet, so the KPI app's parsers read a pulled week as they read
/// the exported file: text (string), number (double), date (DateTime) and bool. Each column carries its type, so dates
/// come back as dates and not as text.
/// </summary>
public static class SyncResultSets
{
    private const string Text = "text", Number = "number", Date = "date", Bool = "bool";

    private sealed record Stored(
        [property: JsonPropertyName("columns")] string[] Columns,
        [property: JsonPropertyName("types")] string[] Types,
        [property: JsonPropertyName("rows")] List<JsonElement[]> Rows);

    /// <summary>A procedure value (as SqlDataReader gives it) in the types the Excel reader uses.</summary>
    public static object? Normalize(object? v) => v switch
    {
        null or DBNull => null,
        string s => s,
        DateTime d => d,
        DateTimeOffset o => o.DateTime,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        TimeSpan t => t.ToString(t.Seconds == 0 ? @"hh\:mm" : @"hh\:mm\:ss", CultureInfo.InvariantCulture),
        TimeOnly t => t.ToString(t.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture),
        bool b => b,
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => Convert.ToDouble(v, CultureInfo.InvariantCulture),
        Guid g => g.ToString(),
        char c => c.ToString(),
        byte[] => null,
        _ => Convert.ToString(v, CultureInfo.InvariantCulture),
    };

    private static string TypeOf(object v) => v switch { double => Number, DateTime => Date, bool => Bool, _ => Text };

    public static string Serialize(IReadOnlyList<SyncResultSet> sets)
    {
        var stored = sets.Select(s =>
        {
            var types = new string[s.Columns.Length];
            for (var c = 0; c < types.Length; c++)
            {
                // A column's type is the type of its values; a column of mixed types is text.
                var kinds = s.Rows.Select(r => c < r.Length ? r[c] : null).Where(v => v is not null).Select(v => TypeOf(v!)).Distinct().ToList();
                types[c] = kinds.Count == 1 ? kinds[0] : Text;
            }
            var rows = s.Rows.Select(r => Enumerable.Range(0, s.Columns.Length).Select(c => ToJson(c < r.Length ? r[c] : null, types[c])).ToArray()).ToList();
            return new Stored(s.Columns, types, rows);
        }).ToList();
        return JsonSerializer.Serialize(stored);
    }

    /// <summary>
    /// One value, typed per cell so it reads back exactly as stored, also in a column of mixed types: numbers and
    /// booleans as JSON's own, text as a string, a date as {"d": "ISO"}.
    /// </summary>
    private static JsonElement ToJson(object? v, string type)
    {
        object? plain = v switch
        {
            null => null,
            DateTime d => new Dictionary<string, string> { ["d"] = d.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) },
            double n => n,
            bool b => b,
            _ => v.ToString(),
        };
        return JsonSerializer.SerializeToElement(plain);
    }

    public static List<SyncResultSet> Deserialize(string json)
    {
        var stored = JsonSerializer.Deserialize<List<Stored>>(json) ?? [];
        return stored.Select(s => new SyncResultSet(s.Columns,
            s.Rows.Select(r => r.Select((v, c) => FromJson(v, c < s.Types.Length ? s.Types[c] : Text)).ToArray()).ToList())).ToList();
    }

    private static object? FromJson(JsonElement v, string type) => v.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Object when v.TryGetProperty("d", out var d)
            && DateTime.TryParse(d.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date,
        _ => v.ToString(),
    };

    /// <summary>The SHA-256 of the stored form: the same rows give the same hash, so an unchanged pull is seen as unchanged.</summary>
    public static string Hash(string serialized) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));

    /// <summary>The hash of a week as the KPI app applied it: its sources' hashes in a fixed order.</summary>
    public static string WeekHash(IEnumerable<(string Source, string Hash)> sources) =>
        Hash(string.Join("|", sources.OrderBy(s => s.Source, StringComparer.Ordinal).Select(s => s.Source + "=" + s.Hash)));

    public static int RowCount(IReadOnlyList<SyncResultSet> sets) => sets.Count == 0 ? 0 : sets[0].Rows.Count;
}

/// <summary>
/// Checks that a procedure's output has what the KPI app's parser needs from the Excel export it stands for (the
/// procedure output contract), so a procedure that drifts from the export fails its job instead of feeding the dashboards.
/// </summary>
public static class SyncContract
{
    public static readonly string[] AdmissionColumns = ["AdmissionRequestNo", "AdmissionRequestDate", "Clinic Name", "Admitted From ER"];
    public static readonly string[] ApprovalColumns = ["ApprovalStatus", "ApprovalType", "Clinic Name"];
    public static readonly string[] ApprovalReasonColumns = ["AdmissionRequestNo", "Category"];
    public const int SsiMinColumns = 30;

    /// <summary>Whether the KPI app reads the first result set with a header row (every report but the SSI report).</summary>
    public static bool HasHeader(string source) => source != SyncSources.Ssi;

    /// <summary>Null when the output meets the contract, else what is wrong.</summary>
    public static string? Check(string source, IReadOnlyList<SyncResultSet> sets)
    {
        var label = SyncSources.Label(source);
        if (sets.Count == 0) return $"The {label} procedure returned no result set.";
        var first = sets[0];
        static string Key(string? s) => string.Join(' ', (s ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        string? Missing(SyncResultSet set, string[] needed, string what)
        {
            var have = set.Columns.Select(c => (c ?? "").Trim()).ToList();
            var missing = needed.Where(n => !have.Any(h => string.Equals(h, n, StringComparison.OrdinalIgnoreCase))).ToList();
            return missing.Count == 0 ? null : $"The {label} procedure{what} is missing column{(missing.Count > 1 ? "s" : "")} {string.Join(", ", missing)}.";
        }
        switch (source)
        {
            case SyncSources.Admissions:
                return Missing(first, AdmissionColumns, "");
            case SyncSources.Approvals:
                return Missing(first, ApprovalColumns, "") ?? (sets.Count > 1 ? Missing(sets[1], ApprovalReasonColumns, "'s second result set (rejection reasons)") : null);
            case SyncSources.Cancellations:
            {
                var keys = first.Columns.Select(Key).ToList();
                var orData = keys.Contains("DATE") && keys.Contains("FILE NUMBER") && keys.Any(k => k.Contains("CANCEL") && k.Contains("REASON"));
                if (orData || (keys.Count >= 9 && keys[0] == "DATE")) return null;
                return $"The {label} procedure matches neither cancellation layout: by name it needs DATE, FILE NUMBER and a cancel reason column; by position it needs at least 9 columns with DATE first (A date … I rescheduled).";
            }
            case SyncSources.Ssi:
            {
                if (first.Columns.Length < SsiMinColumns)
                    return $"The {label} procedure returns {first.Columns.Length} columns: the export's order needs at least {SsiMinColumns} (A record ID … AD operation end).";
                var bad = first.Rows.FirstOrDefault(r => r.Length > 1 && r[1] is not null and not DateTime);
                return bad is null ? null : $"The {label} procedure's second column (B) must be the surgery date; it holds \"{bad[1]}\".";
            }
            default:
                return $"Unknown report {source}.";
        }
    }
}
