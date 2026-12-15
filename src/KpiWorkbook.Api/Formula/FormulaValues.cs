using System.Collections;
using System.Globalization;

namespace KpiWorkbook.Api.Formula;

/// <summary>
/// A row of a dataset: field name → value (number as double, text, date as DateTime, bool, a matched row, a list).
/// A step that adds fields copies the row cheaply (a child that falls back to its parent), so datasets that share rows never see
/// each other's fields.
/// </summary>
public sealed class FormulaRow
{
    private readonly FormulaRow? _parent;
    private readonly Dictionary<string, object?> _own = new(StringComparer.OrdinalIgnoreCase);

    public FormulaRow() { }
    private FormulaRow(FormulaRow parent) => _parent = parent;

    public FormulaRow Child() => new(this);

    public void Set(string name, object? value) => _own[name] = value;

    public bool TryGet(string name, out object? value)
    {
        for (var r = this; r is not null; r = r._parent)
            if (r._own.TryGetValue(name, out value)) return true;
        value = null;
        return false;
    }

    public object? this[string name] => TryGet(name, out var v) ? v : null;

    /// <summary>Every field, the latest value of each (for previews).</summary>
    public Dictionary<string, object?> Fields()
    {
        var chain = new List<FormulaRow>();
        for (var r = this; r is not null; r = r._parent) chain.Add(r);
        var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = chain.Count - 1; i >= 0; i--)
            foreach (var (k, v) in chain[i]._own) d[k] = v;
        return d;
    }
}

/// <summary>How the formula language treats values: comparison, truth, blanks, keys and formatting.</summary>
public static class FormulaValues
{
    public static double? Num(object? v) => v switch
    {
        double d => d,
        int i => i,
        long l => l,
        float f => f,
        decimal m => (double)m,
        _ => null,
    };

    public static object? Normalize(object? v) => v switch
    {
        int i => (double)i,
        long l => (double)l,
        float f => (double)f,
        decimal m => (double)m,
        DateTimeOffset o => o.DateTime,
        _ => v,
    };

    /// <summary>Only true is true: null, false and anything else are not.</summary>
    public static bool Truthy(object? v) => v is true;

    public static bool IsBlank(object? v) => v switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        ICollection c => c.Count == 0,
        _ => false,
    };

    /// <summary>Equal: numbers by value, text ignoring case, dates exactly; null equals only null.</summary>
    public static bool Eq(object? a, object? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (Num(a) is { } x && Num(b) is { } y) return x == y;
        if (a is string s && b is string t) return string.Equals(s, t, StringComparison.OrdinalIgnoreCase);
        if (a is DateTime d && b is DateTime e) return d == e;
        if (a is bool p && b is bool q) return p == q;
        return ReferenceEquals(a, b);
    }

    /// <summary>Order of two values of one kind; null when they cannot be compared (either is null, or kinds differ).</summary>
    public static int? Compare(object? a, object? b)
    {
        if (a is null || b is null) return null;
        if (Num(a) is { } x && Num(b) is { } y) return x.CompareTo(y);
        if (a is DateTime d && b is DateTime e) return d.CompareTo(e);
        if (a is string s && b is string t) return string.Compare(s, t, StringComparison.OrdinalIgnoreCase);
        if (a is bool p && b is bool q) return p.CompareTo(q);
        return null;
    }

    /// <summary>For sorting: nulls first (as LINQ orders a nullable), then by value.</summary>
    public static int SortCompare(object? a, object? b)
    {
        if (a is null) return b is null ? 0 : -1;
        if (b is null) return 1;
        return Compare(a, b) ?? string.CompareOrdinal(a.GetType().Name, b.GetType().Name);
    }

    /// <summary>The text of a key (dedupe, lookup, partition): null for a blank value.</summary>
    public static string? Key(object? v) => v switch
    {
        null => null,
        string s => string.IsNullOrWhiteSpace(s) ? null : s,
        DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
        IEnumerable<object?> list => string.Join("\u001f", list.Select(x => Key(x) ?? "")),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// A value as text. Formats: a .NET number format (0.00, N0, 0.##), pct (0.0%), date (yyyy-MM-dd). Blank shows "—".
    /// </summary>
    public static string Format(object? v, string? fmt)
    {
        if (v is null) return "—";
        if (fmt is "pct") return Num(v) is { } p ? (p * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "—";
        return v switch
        {
            double d => d.ToString(string.IsNullOrEmpty(fmt) ? "0.####" : fmt, CultureInfo.InvariantCulture),
            DateTime t => t.ToString(string.IsNullOrEmpty(fmt) || fmt == "date" ? "yyyy-MM-dd" : fmt, CultureInfo.InvariantCulture),
            bool b => b ? "Yes" : "No",
            string s => s,
            FormulaRow => "(row)",
            IEnumerable<object?> list => string.Join(", ", list.Select(x => Format(x, fmt))),
            _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
        };
    }

    /// <summary>A value for JSON (previews): dates as text, rows and lists summarised.</summary>
    public static object? Display(object? v) => v switch
    {
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        FormulaRow => "(row)",
        IEnumerable<object?> list => string.Join(", ", list.Select(x => Format(x, null))),
        double d when double.IsNaN(d) || double.IsInfinity(d) => null,
        _ => v,
    };
}
