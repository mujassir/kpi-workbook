using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KpiWorkbook.SyncData;

/// <summary>The reporting week: Sunday to Saturday, as the KPI app's weeks.</summary>
public static class SyncWeeks
{
    public static DateTime Sunday(DateTime d) => d.Date.AddDays(-(int)d.DayOfWeek);

    /// <summary>The title of a week made by the sync, e.g. "Week 07-13 Dec 2026" or "Week 29 Nov-05 Dec 2026".</summary>
    public static string Title(DateTime weekStart)
    {
        var end = weekStart.AddDays(6);
        var c = CultureInfo.InvariantCulture;
        return weekStart.Month == end.Month
            ? $"Week {weekStart.ToString("dd", c)}-{end.ToString("dd MMM yyyy", c)}"
            : $"Week {weekStart.ToString("dd MMM", c)}-{end.ToString("dd MMM yyyy", c)}";
    }
}

/// <summary>A setting's allowed values, checked wherever a setting is changed.</summary>
public sealed record SyncRange(int Min, int Max, string Label)
{
    public string? Check(int v) => v < Min || v > Max ? $"{Label} must be between {Min} and {Max}." : null;
}

public static class SyncLimits
{
    public static readonly SyncRange CurrentWeekMinutes = new(5, 240, "Current week every (minutes)");
    public static readonly SyncRange RecentWeeks = new(0, 12, "Recent weeks");
    public static readonly SyncRange RecentWeeksAtMinute = new(0, 1439, "Recent weeks time");
    public static readonly SyncRange BackfillWeeks = new(0, 104, "Backfill weeks");
    public static readonly SyncRange Hour = new(0, 23, "Backfill window hour");
    public static readonly SyncRange MaxParallelHospitals = new(1, 8, "Max parallel hospitals");
    public static readonly SyncRange CommandTimeoutSec = new(30, 600, "Command timeout (seconds)");
    public const int ReasonMax = 500;
}

/// <summary>How the global and hospital settings combine.</summary>
public static class SyncEffective
{
    /// <summary>The global mode now: a pause or stop whose "until" has passed is Running again.</summary>
    public static string Mode(SyncControl c, DateTime utcNow) =>
        c.Mode != SyncModes.Running && c.PausedUntil is { } u && u <= utcNow ? SyncModes.Running : c.Mode;

    /// <summary>A hospital's own mode now (Running or Paused).</summary>
    public static string HospitalMode(SyncHospitalControl h, DateTime utcNow) =>
        h.Mode == SyncModes.Paused && h.PausedUntil is { } u && u <= utcNow ? SyncModes.Running : h.Mode;

    /// <summary>Whether this hospital's report is pulled now: the global mode wins over the hospital's.</summary>
    public static bool Pulls(SyncControl c, SyncHospitalControl h, SyncSourceControl? s, string source, DateTime utcNow) =>
        Mode(c, utcNow) == SyncModes.Running && h.Enabled && HospitalMode(h, utcNow) == SyncModes.Running
        && h.SourceOn(source) && (s?.Enabled ?? true);

    /// <summary>Whether the backfill may run at this local hour.</summary>
    public static bool BackfillWindowOpen(SyncControl c, DateTime localNow)
    {
        if (c.BackfillFromHour is not { } from || c.BackfillToHour is not { } to || from == to) return true;
        var h = localNow.Hour;
        return from < to ? h >= from && h < to : h >= from || h < to;
    }
}

/// <summary>Takes secrets out of text before it is stored or shown: connection strings, passwords, user names and server names.</summary>
public static class SyncSecrets
{
    private static readonly Regex KeyValue = new(
        @"(?i)\b(password|pwd|user\s*id|uid|user|server|data\s*source|address|addr|network\s*address|initial\s*catalog|database)\s*=\s*('[^']*'|""[^""]*""|[^;""'\r\n]*)",
        RegexOptions.Compiled);

    public static string Mask(string? text, IEnumerable<string>? alsoHide = null)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var s = KeyValue.Replace(text, m => m.Groups[1].Value + "=***");
        if (alsoHide is not null)
            foreach (var h in alsoHide.Where(h => !string.IsNullOrWhiteSpace(h) && h.Length >= 3).OrderByDescending(h => h.Length))
                s = s.Replace(h, "***", StringComparison.OrdinalIgnoreCase);
        return s;
    }

    /// <summary>The server, database and user of a connection string: the values to hide from messages.</summary>
    public static IEnumerable<string> Parts(string connectionString) =>
        KeyValue.Matches(connectionString).Select(m => m.Groups[2].Value.Trim('\'', '"', ' '))
            .Where(v => v.Length >= 3).SelectMany(v => new[] { v, v.Split(',')[0], v.Split('\\')[0] }).Distinct();

    private static readonly Regex Volatile = new(@"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b|\d+(\.\d+)?|'[^']*'|""[^""]*""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The same error, whatever its numbers, ids and quoted values: type + component + message shape.</summary>
    public static string Fingerprint(string? exceptionType, string component, string message)
    {
        var shape = Volatile.Replace(message, "#");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{exceptionType}|{component}|{shape}")))[..32];
    }
}
