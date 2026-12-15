using System.Text.RegularExpressions;
using KpiWorkbook.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A KPI group, its place in the order, and the KPIs in it (codes, in KPI order).</summary>
public sealed record KpiGroupDto(string Key, string Name, int SortOrder, bool BuiltIn, List<string> Kpis, string UpdatedBy, DateTime UpdatedAt);
public sealed record KpiGroupEdit(string Name);
public sealed record NewKpiGroup(string Key, string Name);
public sealed record KpiGroupOrder(List<string> Keys);

/// <summary>
/// The KPI groups, edited on the KPI Engine's Groups page: rename a group, add one, put them in order, delete an added group no KPI
/// is in. The built-in groups (A, B, C, D) hold the built-in KPIs and cannot be deleted. The order is the one the dashboards,
/// settings and the KPI Engine list them in.
/// </summary>
public sealed partial class KpiFormulaService
{
    public const int MaxGroupName = 60;

    /// <summary>The groups the app starts with, in their starting order.</summary>
    public static readonly (string Key, string Name)[] DefaultGroups =
        [("A", "Headline KPIs"), ("C", "Intra-op KPIs"), ("D", "Supporting KPIs"), ("B", "Data quality")];

    public static bool IsBuiltInGroup(string key) => DefaultGroups.Any(g => string.Equals(g.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>First start, and after an upgrade: add the built-in groups the database does not have.</summary>
    public static async Task SeedGroupsAsync(KpiDbContext db, CancellationToken ct)
    {
        var rows = await db.KpiGroups.AsNoTracking().ToListAsync(ct);
        var have = rows.Select(g => g.Key).ToList();
        var order = rows.Select(g => g.SortOrder).DefaultIfEmpty(0).Max();
        var added = false;
        foreach (var (key, name) in DefaultGroups.Where(g => !have.Contains(g.Key)))
        {
            db.KpiGroups.Add(new KpiGroupDefinition { Key = key, Name = name, SortOrder = ++order, UpdatedBy = "seed", UpdatedAt = DateTime.UtcNow });
            added = true;
        }
        if (added) await db.SaveChangesAsync(ct);
    }

    /// <summary>Group key → name, in the groups' order (the built-in names when a group is missing).</summary>
    public static async Task<Dictionary<string, string>> GroupNamesAsync(KpiDbContext db, CancellationToken ct)
    {
        var names = (await db.KpiGroups.AsNoTracking().ToListAsync(ct)).OrderBy(g => g.SortOrder).ThenBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.Name);
        foreach (var (key, name) in DefaultGroups) names.TryAdd(key, name);
        return names;
    }

    private async Task<List<string>> GroupKeysAsync(CancellationToken ct) => [.. (await GroupNamesAsync(db, ct)).Keys];

    public async Task<List<KpiGroupDto>> GroupsAsync(CancellationToken ct)
    {
        var groups = (await db.KpiGroups.AsNoTracking().ToListAsync(ct)).OrderBy(g => g.SortOrder).ThenBy(g => g.Key).ToList();
        var kpis = (await kpi.KpisAsync(ct)).ToLookup(d => d.Group, d => d.Code, StringComparer.OrdinalIgnoreCase);
        return groups.Select(g => ToDto(g, kpis[g.Key].ToList())).ToList();
    }

    /// <summary>Add a group, last in the order. Its key is 1–4 capital letters or digits, starting with a letter.</summary>
    public async Task<KpiGroupDto> CreateGroupAsync(NewKpiGroup n, string user, CancellationToken ct)
    {
        var key = (n.Key ?? "").Trim().ToUpperInvariant();
        if (!GroupKey().IsMatch(key)) throw AppError.Invalid("The group's key is 1 to 4 capital letters or digits, starting with a letter (for example E).");
        var all = await db.KpiGroups.ToListAsync(ct);
        if (all.Any(g => string.Equals(g.Key, key, StringComparison.OrdinalIgnoreCase))) throw AppError.Invalid($"There is already a group {key}.");
        var name = CheckGroupName(n.Name, all, null);
        var row = new KpiGroupDefinition { Key = key, Name = name, SortOrder = all.Select(g => g.SortOrder).DefaultIfEmpty(0).Max() + 1, UpdatedBy = user, UpdatedAt = DateTime.UtcNow };
        db.KpiGroups.Add(row);
        Log("group", key, $"Added the group: {name}", user);
        await db.SaveChangesAsync(ct);
        return ToDto(row, []);
    }

    /// <summary>Rename a group.</summary>
    public async Task<KpiGroupDto> SaveGroupAsync(string key, KpiGroupEdit e, string user, CancellationToken ct)
    {
        var all = await db.KpiGroups.ToListAsync(ct);
        var row = all.FirstOrDefault(g => string.Equals(g.Key, key, StringComparison.OrdinalIgnoreCase)) ?? throw AppError.NotFound($"KPI group {key}");
        var name = CheckGroupName(e.Name, all, row);
        if (name != row.Name)
        {
            Log("group", row.Key, $"Renamed the group: {row.Name} → {name}", user);
            (row.Name, row.UpdatedBy, row.UpdatedAt) = (name, user, DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
        }
        return (await GroupsAsync(ct)).First(g => g.Key == row.Key);
    }

    /// <summary>Put the groups in this order: every group once.</summary>
    public async Task<List<KpiGroupDto>> OrderGroupsAsync(KpiGroupOrder order, string user, CancellationToken ct)
    {
        var all = await db.KpiGroups.ToListAsync(ct);
        var keys = (order.Keys ?? []).Select(k => all.FirstOrDefault(g => string.Equals(g.Key, k?.Trim(), StringComparison.OrdinalIgnoreCase))?.Key).ToList();
        if (keys.Any(k => k is null) || keys.Distinct().Count() != keys.Count || keys.Count != all.Count)
            throw AppError.Invalid("Give every KPI group once, in the order to show them.");
        var before = all.OrderBy(g => g.SortOrder).ThenBy(g => g.Key).Select(g => g.Key).ToList();
        if (!before.SequenceEqual(keys!))
        {
            for (var i = 0; i < keys.Count; i++)
            {
                var g = all.First(x => x.Key == keys[i]);
                (g.SortOrder, g.UpdatedBy, g.UpdatedAt) = (i + 1, user, DateTime.UtcNow);
            }
            Log("group", "", $"Put the groups in order: {string.Join(", ", keys)}", user);
            await db.SaveChangesAsync(ct);
        }
        return await GroupsAsync(ct);
    }

    /// <summary>Delete an added group with no KPI in it.</summary>
    public async Task DeleteGroupAsync(string key, string user, CancellationToken ct)
    {
        var row = await db.KpiGroups.FirstOrDefaultAsync(g => g.Key == key.ToUpper(), ct) ?? throw AppError.NotFound($"KPI group {key}");
        if (IsBuiltInGroup(row.Key)) throw AppError.Invalid($"Group {row.Key} holds built-in KPIs: it can be renamed, not deleted.");
        var inIt = (await kpi.KpisAsync(ct)).Where(d => string.Equals(d.Group, row.Key, StringComparison.OrdinalIgnoreCase)).Select(d => d.Code).ToList();
        if (inIt.Count > 0) throw AppError.Invalid($"Group {row.Key} still has {string.Join(", ", inIt)}: move or delete them first.");
        db.KpiGroups.Remove(row);
        Log("group", row.Key, $"Deleted the group: {row.Name}", user);
        await db.SaveChangesAsync(ct);
    }

    private static string CheckGroupName(string? raw, List<KpiGroupDefinition> all, KpiGroupDefinition? self)
    {
        var name = (raw ?? "").Trim();
        if (name.Length == 0) throw AppError.Invalid("Give the group a name.");
        if (name.Length > MaxGroupName) throw AppError.Invalid($"A group's name is {MaxGroupName} characters at most.");
        if (all.Any(g => g != self && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw AppError.Invalid($"Another group is already called {name}.");
        return name;
    }

    private static KpiGroupDto ToDto(KpiGroupDefinition g, List<string> kpis) =>
        new(g.Key, g.Name, g.SortOrder, IsBuiltInGroup(g.Key), kpis, g.UpdatedBy, g.UpdatedAt);

    [GeneratedRegex("^[A-Z][A-Z0-9]{0,3}$")]
    private static partial Regex GroupKey();
}
