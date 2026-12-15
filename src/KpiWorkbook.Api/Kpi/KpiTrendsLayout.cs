using System.Text.Json;
using KpiWorkbook.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A KPI chart on the Trends page, half or full width.</summary>
public sealed record TrendsChart(string Code, string Width);
/// <summary>A tab of the Trends page: its name and its KPI charts, in order.</summary>
public sealed record TrendsTab(string Title, List<TrendsChart> Charts);
/// <summary>The Trends page as a group admin laid it out. Title null: the built-in title.</summary>
public sealed record TrendsLayout(string? Title, List<TrendsTab> Tabs);
/// <summary>The saved layout; Layout null: the built-in page (a tab per KPI group, every KPI of the group, half width).</summary>
public sealed record TrendsLayoutDto(TrendsLayout? Layout, string? UpdatedBy, DateTime? UpdatedAt);

/// <summary>
/// The Trends page's layout (Edit page on Trends): its title, its tabs and the KPI charts in each. One layout for the group, kept as
/// an Engine setting; no layout saved means the built-in page. Changes are recorded in the Engine settings change log.
/// </summary>
public sealed class KpiTrendsLayout(KpiDbContext db, KpiService kpi)
{
    public const string SettingKey = "trendsLayout", LogKind = "trends";
    public const int MaxTabs = 12, MaxCharts = 60, MaxTabTitle = 60;

    public async Task<TrendsLayoutDto> GetAsync(CancellationToken ct)
    {
        var row = await db.KpiEngineSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        return row is null ? new(null, null, null) : new(Read(row.Value), row.UpdatedBy, row.UpdatedAt);
    }

    public async Task<TrendsLayoutDto> SaveAsync(TrendsLayout edit, string user, CancellationToken ct)
    {
        var known = (await kpi.KpisAsync(ct)).ToDictionary(d => d.Code, d => d.Code, StringComparer.OrdinalIgnoreCase);
        var layout = Clean(edit, known, warn: null);
        var row = await db.KpiEngineSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (row is null) db.KpiEngineSettings.Add(row = new KpiEngineSetting { Key = SettingKey });
        (row.Value, row.UpdatedBy, row.UpdatedAt) = (Write(layout), user, DateTime.UtcNow);
        Log(db, "Saved the Trends page" + (layout.Title is null ? "" : $": {layout.Title}"), user, Describe(layout));
        await db.SaveChangesAsync(ct);
        return new(layout, row.UpdatedBy, row.UpdatedAt);
    }

    /// <summary>Back to the built-in Trends page.</summary>
    public async Task ResetAsync(string user, CancellationToken ct)
    {
        var row = await db.KpiEngineSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (row is null) return;
        db.KpiEngineSettings.Remove(row);
        Log(db, "Back to the default Trends page", user);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The layout as saved: names trimmed, KPIs the app has (each once per tab). With warn, an unknown KPI is left out (an import).</summary>
    public static TrendsLayout Clean(TrendsLayout edit, IReadOnlyDictionary<string, string> known, Action<string>? warn)
    {
        var title = edit.Title?.Trim() ?? "";
        if (title.Length > KpiDashboards.MaxTitle) throw AppError.Invalid($"The page title is longer than {KpiDashboards.MaxTitle} characters.");
        var tabs = new List<TrendsTab>();
        foreach (var t in edit.Tabs ?? [])
        {
            var name = t?.Title?.Trim() ?? "";
            if (name.Length == 0) throw AppError.Invalid("Give every tab a name.");
            if (name.Length > MaxTabTitle) throw AppError.Invalid($"A tab name is longer than {MaxTabTitle} characters.");
            if (tabs.Any(x => string.Equals(x.Title, name, StringComparison.OrdinalIgnoreCase))) throw AppError.Invalid($"Two tabs are called {name}.");
            var charts = new List<TrendsChart>();
            foreach (var c in t!.Charts ?? [])
            {
                var raw = c?.Code?.Trim() ?? "";
                if (!known.TryGetValue(raw, out var code))
                {
                    if (warn is null) throw AppError.Invalid($"There is no KPI {raw}.");
                    warn($"Trends tab {name}: KPI {raw} is not in this app: left out."); continue;
                }
                if (charts.Any(x => x.Code == code)) { if (warn is null) throw AppError.Invalid($"{code} is on the tab {name} twice."); continue; }
                charts.Add(new TrendsChart(code, c!.Width == "full" ? "full" : "half"));
            }
            if (charts.Count > MaxCharts) throw AppError.Invalid($"A tab holds {MaxCharts} charts at most.");
            tabs.Add(new TrendsTab(name, charts));
        }
        if (tabs.Count == 0) throw AppError.Invalid("The Trends page needs a tab.");
        if (tabs.Count > MaxTabs) throw AppError.Invalid($"The Trends page holds {MaxTabs} tabs at most.");
        return new TrendsLayout(title.Length == 0 ? null : title, tabs);
    }

    public static List<string> Describe(TrendsLayout l) =>
        [$"Title: {l.Title ?? "built-in"}", .. l.Tabs.Select(t => $"Tab \"{t.Title}\": " + (t.Charts.Count == 0 ? "no chart"
            : string.Join(", ", t.Charts.Select(c => c.Code + (c.Width == "full" ? " (full width)" : "")))))];

    public static string Write(TrendsLayout l) => JsonSerializer.Serialize(l, KpiService.Json);
    public static TrendsLayout? Read(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<TrendsLayout>(json, KpiService.Json) is { } l ? l with { Tabs = l.Tabs ?? [] } : null;

    private static void Log(KpiDbContext db, string summary, string user, List<string>? details = null) =>
        db.KpiEngineChanges.Add(new KpiEngineChange
        {
            Id = Guid.NewGuid(), At = DateTime.UtcNow, By = user, Kind = LogKind, Subject = "Trends", Summary = summary,
            DetailsJson = details is { Count: > 0 } ? JsonSerializer.Serialize(details) : null,
        });

    /// <summary>Take a deleted KPI off the Trends page (saved with the caller's SaveChangesAsync).</summary>
    public static async Task RemoveAsync(KpiDbContext db, string code, CancellationToken ct)
    {
        var row = await db.KpiEngineSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (Read(row?.Value) is not { } l) return;
        row!.Value = Write(l with { Tabs = l.Tabs.Select(t => t with { Charts = t.Charts.Where(c => !string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)).ToList() }).ToList() });
    }
}
