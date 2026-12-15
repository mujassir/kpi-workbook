using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// Reads the KPI Engine's published formulas, datasets and parameters, and its calculation source. Shared by the weekly
/// calculation (KpiService, when the source is the engine) and the KPI Engine pages (KpiFormulaService).
/// </summary>
public static class KpiFormulaStore
{
    public const string Code = "code", Engine = "engine";

    /// <summary>Everything the engine needs to calculate the KPIs: the published formulas, datasets and parameter values.</summary>
    public sealed record Published(Dictionary<string, FormulaDef> Formulas, Dictionary<string, DatasetDef> Datasets, Dictionary<string, object?> Parameters);

    /// <summary>The calculation source chosen in Engine settings: "code" (the built-in calculation, the default) or "engine".</summary>
    public static async Task<string> SourceAsync(KpiDbContext db, CancellationToken ct) =>
        await db.KpiEngineSettings.AsNoTracking().Where(s => s.Key == KpiFormulaService.CalculationSourceKey).Select(s => s.Value).FirstOrDefaultAsync(ct) ?? Code;

    public static async Task<Published> PublishedAsync(KpiDbContext db, CancellationToken ct) =>
        new(await PublishedFormulasAsync(db, ct), await DatasetsAsync(db, null, ct), await ParametersAsync(db, null, ct));

    /// <summary>The published datasets, with drafts given for a preview on top.</summary>
    public static async Task<Dictionary<string, DatasetDef>> DatasetsAsync(KpiDbContext db, IReadOnlyDictionary<string, DatasetEdit>? overrides, CancellationToken ct)
    {
        var sets = await db.KpiDatasets.AsNoTracking().Where(d => d.Status == KpiFormulaService.Published).ToListAsync(ct);
        var ids = sets.Select(s => s.Id).ToList();
        var steps = (await db.KpiDatasetSteps.AsNoTracking().Where(s => ids.Contains(s.DatasetId)).ToListAsync(ct)).ToLookup(s => s.DatasetId);
        var result = sets.ToDictionary(d => d.Key, d => new DatasetDef(d.Key, d.Name, d.Description, d.BaseKey,
            steps[d.Id].OrderBy(s => s.Order).Select(KpiFormulaService.ToDef).ToList()), StringComparer.OrdinalIgnoreCase);
        if (overrides is not null)
            foreach (var (k, e) in overrides) result[k] = new DatasetDef(k, e.Name, e.Description, e.BaseKey.Trim(), e.Steps.Select(KpiFormulaService.ToDef).ToList());
        return result;
    }

    /// <summary>Parameter values (stored, with a preview's overrides on top).</summary>
    public static async Task<Dictionary<string, object?>> ParametersAsync(KpiDbContext db, IReadOnlyDictionary<string, JsonElement>? overrides, CancellationToken ct)
    {
        var rows = await db.KpiParameters.AsNoTracking().ToListAsync(ct);
        var result = rows.ToDictionary(p => p.Key, p => KpiFormulaSeed.ParamValue(p.Type, p.ValueJson), StringComparer.OrdinalIgnoreCase);
        if (overrides is not null)
            foreach (var (k, v) in overrides)
                if (rows.FirstOrDefault(p => string.Equals(p.Key, k, StringComparison.OrdinalIgnoreCase)) is { } p) result[p.Key] = KpiFormulaSeed.ParamValue(p.Type, v.GetRawText());
        return result;
    }

    /// <summary>The KPIs created in the KPI Engine (every definition that is not a built-in KPI), in their order.</summary>
    public static async Task<List<KpiCatalog.Def>> CustomKpisAsync(KpiDbContext db, CancellationToken ct) =>
        (await db.KpiDefinitions.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync(ct))
            .Where(d => !KpiCatalog.IsBuiltIn(d.Code))
            .Select(d => new KpiCatalog.Def(d.Code, d.Group, d.Name, d.Unit, d.Better, d.Aggregation, d.Method, d.SourceText, Custom: true, CustomRolling: d.Rolling))
            .ToList();

    public static async Task<Dictionary<string, FormulaDef>> PublishedFormulasAsync(KpiDbContext db, CancellationToken ct)
    {
        var aggs = await db.KpiDefinitions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Aggregation, ct);
        return (await db.KpiFormulas.AsNoTracking().Where(f => f.Status == KpiFormulaService.Published).ToListAsync(ct))
            .Where(f => aggs.ContainsKey(f.Code))
            .ToDictionary(f => f.Code, f => KpiFormulaService.ToDef(f.Code, aggs[f.Code], KpiFormulaService.ToEdit(f)), StringComparer.OrdinalIgnoreCase);
    }
}
