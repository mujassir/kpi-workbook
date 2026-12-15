using System.Text.Json;
using KpiWorkbook.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A dashboard section's arranged KPI tiles. Default: no layout saved, the section shows its default tiles.</summary>
public sealed record DashboardLayoutDto(string Section, List<string> Codes, string UpdatedBy, DateTime UpdatedAt);
public sealed record DashboardLayoutEdit(List<string> Codes);

/// <summary>
/// The KPI tiles of the dashboard sections, as group admins arrange them (add, remove, reorder). One layout per section for the
/// whole group. The default tiles of each section are the web app's: a section without a saved layout shows them.
/// </summary>
public sealed class KpiDashboards(KpiDbContext db, KpiService kpi)
{
    /// <summary>The sections with KPI tiles. "quality" is the Data quality tiles of the Supporting KPIs page.</summary>
    public static readonly string[] Sections = ["overview", "opd", "er", "booking", "intraop", "supporting", "quality"];
    public const int MaxTiles = 40;

    public async Task<List<DashboardLayoutDto>> ListAsync(CancellationToken ct) =>
        (await db.KpiDashboardLayouts.AsNoTracking().ToListAsync(ct))
            .Where(l => Sections.Contains(l.Section))
            .OrderBy(l => Array.IndexOf(Sections, l.Section))
            .Select(ToDto).ToList();

    /// <summary>Save a section's tiles: KPI codes in order, each a KPI of the app, no repeats.</summary>
    public async Task<DashboardLayoutDto> SaveAsync(string section, DashboardLayoutEdit edit, string user, CancellationToken ct)
    {
        CheckSection(section);
        var known = (await kpi.KpisAsync(ct)).ToDictionary(d => d.Code, d => d.Code, StringComparer.OrdinalIgnoreCase);
        var codes = new List<string>();
        foreach (var raw in edit.Codes ?? [])
        {
            var c = raw?.Trim() ?? "";
            if (!known.TryGetValue(c, out var code)) throw AppError.Invalid($"There is no KPI {c}.");
            if (codes.Contains(code)) throw AppError.Invalid($"{code} is on the dashboard twice.");
            codes.Add(code);
        }
        if (codes.Count > MaxTiles) throw AppError.Invalid($"A dashboard section holds {MaxTiles} KPIs at most.");
        var row = await db.KpiDashboardLayouts.FirstOrDefaultAsync(l => l.Section == section, ct);
        if (row is null) db.KpiDashboardLayouts.Add(row = new KpiDashboardLayout { Section = section });
        (row.CodesJson, row.UpdatedBy, row.UpdatedAt) = (JsonSerializer.Serialize(codes), user, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>Back to the section's default tiles.</summary>
    public async Task ResetAsync(string section, CancellationToken ct)
    {
        CheckSection(section);
        await db.KpiDashboardLayouts.Where(l => l.Section == section).ExecuteDeleteAsync(ct);
    }

    /// <summary>Take a deleted KPI off every saved layout (saved with the caller's SaveChangesAsync).</summary>
    public static async Task RemoveAsync(KpiDbContext db, string code, CancellationToken ct)
    {
        foreach (var l in await db.KpiDashboardLayouts.ToListAsync(ct))
        {
            var codes = Codes(l);
            if (codes.RemoveAll(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) > 0) l.CodesJson = JsonSerializer.Serialize(codes);
        }
    }

    private static void CheckSection(string section)
    {
        if (!Sections.Contains(section)) throw AppError.NotFound($"Dashboard section {section}");
    }

    public static List<string> Codes(KpiDashboardLayout l) =>
        string.IsNullOrEmpty(l.CodesJson) ? [] : JsonSerializer.Deserialize<List<string>>(l.CodesJson) ?? [];

    private static DashboardLayoutDto ToDto(KpiDashboardLayout l) => new(l.Section, Codes(l), l.UpdatedBy, l.UpdatedAt);
}
