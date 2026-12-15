using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

// ── What the API sends and takes ─────────────────────────────────────────────

public sealed record FormulaEdit(string Mode, string? DatasetKey, string? FilterExpr, string? NumeratorExpr, string? DenominatorExpr, string? ValueExpr,
    string? MinExpr, bool MinInclusive, string? MaxExpr, bool MaxInclusive, string? DetailTemplate, string? Notes);
/// <param name="Group">Moves a created KPI to another group; null keeps its group. Built-in KPIs stay in their group.</param>
public sealed record DefinitionEdit(string Name, string Unit, string Better, string Method, string SourceText, bool Rolling, string? Group = null);
public sealed record StepEdit(string Op, string? Expr, string? KeyExpr, string? OrderExpr, string? Alias, string? RefDataset, string? RefKeyExpr, string? Notes);
public sealed record DatasetEdit(string Name, string? Description, string BaseKey, List<StepEdit> Steps);

public sealed record FormulaVersionDto(Guid Id, int Version, string Status, FormulaEdit Formula, string CreatedBy, DateTime CreatedAt,
    string? PublishedBy, DateTime? PublishedAt, bool Seeded);
/// <param name="Custom">Created in the KPI Engine (not built in): calculated by its published formula, and can be deleted.</param>
public sealed record DefinitionDto(string Code, string Group, string Name, string Unit, string Better, string Aggregation, string Method, string SourceText,
    bool Rolling, int SortOrder, string Engine, bool Edited, string UpdatedBy, DateTime UpdatedAt, bool Custom = false);
/// <summary>A KPI to create. CloneFrom: copy that KPI's formula (its draft, else its published version) into the new KPI's draft; CopyTargets: and its baselines and targets.</summary>
public sealed record NewKpi(string Code, string Group, string Aggregation, DefinitionEdit Definition, string? CloneFrom = null, bool CopyTargets = false);
/// <summary>The KPI Engine's settings page: which calculation is chosen, who chose it, and how ready the stored formulas are.</summary>
public sealed record EngineConfigDto(string CalculationSource, string? UpdatedBy, DateTime? UpdatedAt, int Kpis, int Checked, int Matching, DateTime? LastCheckedAt);
public sealed record EngineConfigEdit(string CalculationSource);

public sealed record ParityDto(DateTime CheckedAt, int Weeks, int Matches, List<ParityMismatch> Mismatches);
public sealed record ParityMismatch(string Hospital, string Week, Guid WeekId, double? Formula, double? Coded, int? FormulaBasis, int? CodedBasis, string? Error);
public sealed record FormulaListItem(DefinitionDto Definition, int? PublishedVersion, bool HasDraft, string? DatasetKey, string Mode, ParityDto? Parity);
public sealed record FormulaDetail(DefinitionDto Definition, FormulaVersionDto? Published, FormulaVersionDto? Draft, List<FormulaVersionDto> Versions,
    List<string> DatasetChain, List<string> Parameters, List<FormulaProblem> Problems, ParityDto? Parity,
    Dictionary<string, List<string>> ParameterSources);
/// <param name="ParameterSources">Each parameter → where it is used: "formula" (this KPI's own expressions) and the datasets of its chain that use it.</param>

public sealed record DatasetVersionDto(Guid Id, int Version, string Status, DatasetEdit Dataset, string CreatedBy, DateTime CreatedAt,
    string? PublishedBy, DateTime? PublishedAt, bool Seeded);
public sealed record DatasetListItem(string Key, string Name, string? Description, string BaseKey, int Steps, int? PublishedVersion, bool HasDraft, List<string> UsedBy);
public sealed record DatasetDetail(string Key, DatasetVersionDto? Published, DatasetVersionDto? Draft, List<DatasetVersionDto> Versions, List<string> UsedBy,
    List<string> UsedByDatasets, List<string> Fields, List<FormulaProblem> Problems);

public sealed record ParameterDto(string Key, string Label, string Type, JsonElement Value, JsonElement Default, string? Unit, double? Min, double? Max,
    string? Description, List<string> UsedBy, bool Edited, string UpdatedBy, DateTime UpdatedAt);

public sealed record CatalogSource(string Key, string Name, string Description, List<CatalogField> Fields);
public sealed record CatalogField(string Name, string Type, string Origin, string? Description);
public sealed record FormulaCatalog(List<CatalogSource> Sources, List<CatalogField> Context, List<FunctionDef> Functions, Dictionary<string, string> Ops,
    List<TemplateVar> TemplateVariables, List<string> Datasets, List<string> Parameters, List<string> Hospitals);

public sealed record TemplateVar(string Name, string Description);
public sealed record ValidateRequest(string? Expr, string Kind, string? DatasetKey, Dictionary<string, DatasetEdit>? Datasets);
/// <param name="Kind">row (on the dataset's rows) · scalar · order · template.</param>
public sealed record ValidateResult(bool Ok, List<FormulaProblem> Problems, List<string> Fields);

/// <summary>A preview: the formula (or a dataset alone) on one week of a hospital, with draft formulas, datasets and parameter values.</summary>
public sealed record PreviewRequest(string? Code, FormulaEdit? Formula, string? DatasetKey, Dictionary<string, DatasetEdit>? Datasets,
    Dictionary<string, JsonElement>? Parameters, string? Hospital, Guid? WeekId, int? Weeks);
public sealed record PreviewStep(int Order, string Op, string Label, int In, int Out, string? Note, List<Dictionary<string, object?>> Dropped);
public sealed record PreviewDataset(string Key, string Name, string BaseKey, int BaseRows, List<PreviewStep> Steps, int Rows);
public sealed record PreviewCoded(double? Value, int? Numerator, int? Denominator, int? Basis, string? Detail);
public sealed record PreviewSeriesPoint(Guid WeekId, string Title, string WeekStart, double? Value, double? Coded, bool Match, string? Error);
public sealed record PreviewRow(bool Counted, double? Value, Dictionary<string, object?> Fields);
public sealed record PreviewWeek(Guid Id, string Title, string WeekStart, string Hospital, string HospitalName, bool Imported);
public sealed record PreviewResult(PreviewWeek? Week, List<PreviewWeek> Weeks, double? Value, double? Numerator, double? Denominator, int? Basis, string? Detail,
    string Unit, PreviewCoded? Coded, bool? Match, List<PreviewDataset> Funnel, List<PreviewRow> Rows, int RowCount, List<PreviewSeriesPoint> Series,
    List<FormulaProblem> Problems, string? Error, string? RowFlag = null, string? RowFlagExpr = null, int? FlaggedCount = null);
/// <param name="RowFlag">What a row's tick (PreviewRow.Counted) means: "numerator" (a rate: the row meets the numerator), "range" (a mean or
/// median: the row's value is in range and counts), or null (every row listed counts).</param>

/// <summary>
/// The KPI formulas held in the database (Settings → KPI formulas): definitions, versioned formulas and datasets, parameters,
/// the data dictionary, previews and the parity check against KpiCalculator. Nothing here changes a week's stored result: the
/// dashboards keep using the coded calculation until a KPI's Engine is switched (a later release).
/// </summary>
public sealed partial class KpiFormulaService(KpiDbContext db, KpiService kpi)
{
    public const string Draft = "draft", Published = "published", Archived = "archived";

    // ── Loading ──────────────────────────────────────────────────────────────

    internal static StepDef ToDef(KpiDatasetStep s) => new(s.Op, s.Expr, s.KeyExpr, s.OrderExpr, s.Alias, s.RefDataset, s.RefKeyExpr, s.Notes);
    internal static StepDef ToDef(StepEdit s) => new(s.Op, N(s.Expr), N(s.KeyExpr), N(s.OrderExpr), N(s.Alias), N(s.RefDataset), N(s.RefKeyExpr), N(s.Notes));
    internal static string? N(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    internal static FormulaDef ToDef(string code, string aggregation, FormulaEdit f) => new(code, aggregation, f.Mode, N(f.DatasetKey), N(f.FilterExpr), N(f.NumeratorExpr),
        N(f.DenominatorExpr), N(f.ValueExpr), N(f.MinExpr), f.MinInclusive, N(f.MaxExpr), f.MaxInclusive, N(f.DetailTemplate));

    internal static FormulaEdit ToEdit(KpiFormula f) => new(f.Mode, f.DatasetKey, f.FilterExpr, f.NumeratorExpr, f.DenominatorExpr, f.ValueExpr, f.MinExpr,
        f.MinInclusive, f.MaxExpr, f.MaxInclusive, f.DetailTemplate, f.Notes);

    private static FormulaVersionDto ToDto(KpiFormula f) => new(f.Id, f.Version, f.Status, ToEdit(f), f.CreatedBy, f.CreatedAt, f.PublishedBy, f.PublishedAt,
        f.SeedHash is not null && f.SeedHash == KpiFormulaSeed.HashOf(f));

    private static DatasetEdit ToEdit(KpiDataset d, IEnumerable<KpiDatasetStep> steps) => new(d.Name, d.Description, d.BaseKey,
        steps.OrderBy(s => s.Order).Select(s => new StepEdit(s.Op, s.Expr, s.KeyExpr, s.OrderExpr, s.Alias, s.RefDataset, s.RefKeyExpr, s.Notes)).ToList());

    private static DefinitionDto ToDto(KpiDefinition d)
    {
        var custom = !KpiCatalog.IsBuiltIn(d.Code);
        return new(d.Code, d.Group, d.Name, d.Unit, d.Better, d.Aggregation, d.Method, d.SourceText, d.Rolling,
            d.SortOrder, d.Engine, !custom && d.SeedHash != KpiFormulaSeed.HashOf(d), d.UpdatedBy, d.UpdatedAt, custom);
    }

    /// <summary>What the dashboards use for the KPI: its formula when the engine is the source or the KPI was created in the engine (a KPI not measured keeps the built-in "no data").</summary>
    private static string EngineOf(KpiDefinition d, KpiFormula? published, bool live) =>
        !KpiCatalog.IsBuiltIn(d.Code) ? "formula" : live && published is not null && published.Mode != FormulaOps.NotMeasured ? "formula" : "code";

    private Task<Dictionary<string, DatasetDef>> DatasetsAsync(IReadOnlyDictionary<string, DatasetEdit>? overrides, CancellationToken ct) =>
        KpiFormulaStore.DatasetsAsync(db, overrides, ct);
    private Task<Dictionary<string, object?>> ParametersAsync(IReadOnlyDictionary<string, JsonElement>? overrides, CancellationToken ct) =>
        KpiFormulaStore.ParametersAsync(db, overrides, ct);
    private Task<Dictionary<string, FormulaDef>> PublishedFormulasAsync(CancellationToken ct) => KpiFormulaStore.PublishedFormulasAsync(db, ct);

    private async Task<FormulaChecker> CheckerAsync(IReadOnlyDictionary<string, DatasetEdit>? overrides, CancellationToken ct) =>
        new(await DatasetsAsync(overrides, ct), await db.KpiParameters.AsNoTracking().Select(p => p.Key).ToListAsync(ct));

    /// <summary>One hospital's rows, as RecalculateHospitalAsync reads them.</summary>
    private async Task<(FormulaHospital Hospital, List<KpiWeek> Weeks)> HospitalAsync(Hospital h, CancellationToken ct)
    {
        var weeks = await db.KpiWeeks.AsNoTracking().Where(w => w.HospitalId == h.Id).OrderBy(w => w.WeekStart).ToListAsync(ct);
        var ids = weeks.Select(w => w.Id).ToList();
        var startOf = weeks.ToDictionary(w => w.Id, w => w.WeekStart);
        var pool = (await db.KpiAdmissionRows.AsNoTracking().Where(r => ids.Contains(r.WeekId)).OrderBy(r => r.RowNo).ToListAsync(ct))
            .Select(r => AdmRow.From(r, startOf[r.WeekId])).ToList();
        var ssi = (await db.KpiSsiRows.AsNoTracking().Where(r => ids.Contains(r.WeekId)).OrderBy(r => r.RowNo).ToListAsync(ct))
            .Select(r => new SsiRow(r, startOf[r.WeekId])).ToList();
        return (new FormulaHospital(await kpi.ConfigAsync(h, ct), pool, ssi), weeks);
    }

    private async Task<FormulaWeekInputs> WeekInputsAsync(KpiWeek week, FormulaHospital h, CancellationToken ct) => new(week,
        h.Pool.Where(p => p.Row.WeekId == week.Id).ToList(),
        await db.KpiApprovalRows.AsNoTracking().Where(r => r.WeekId == week.Id).OrderBy(r => r.RowNo).ToListAsync(ct),
        await db.KpiCancellationRows.AsNoTracking().Where(r => r.WeekId == week.Id).OrderBy(r => r.RowNo).ToListAsync(ct),
        KpiService.Entries(week));

    /// <summary>The week's built-in KPI values: what the formulas are compared with, whichever calculation the dashboards use.</summary>
    private async Task<List<KpiValue>?> CodedAsync(KpiWeek week, CancellationToken ct)
    {
        try { return await kpi.CodedKpisAsync(week.Id, ct); }
        catch (AppError) { return null; }
    }

    private static int? Basis(KpiAgg a) => a.Kind switch
    {
        "rate" => (int)Math.Round(a.Den), "mean" => a.N, "median" => a.Samples?.Length ?? 0, _ => (int)a.Sum,
    };

    private static bool Same(double? a, double? b) => a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) <= 1e-9 * Math.Max(1, Math.Abs(b.Value));

    /// <summary>The @parameters an expression text names.</summary>
    private static IEnumerable<string> ParamsIn(params string?[] texts) => texts.Where(t => t is not null)
        .SelectMany(t => System.Text.RegularExpressions.Regex.Matches(t!, @"@([A-Za-z_][A-Za-z0-9_]*)").Select(m => m.Groups[1].Value));

    private static IEnumerable<string> ParamsIn(FormulaEdit f) => ParamsIn(f.FilterExpr, f.NumeratorExpr, f.DenominatorExpr, f.ValueExpr, f.MinExpr, f.MaxExpr, f.DetailTemplate);
    private static IEnumerable<string> ParamsIn(DatasetDef d) => d.Steps.SelectMany(s => ParamsIn(s.Expr, s.KeyExpr, s.OrderExpr, s.RefKeyExpr));

    /// <summary>The datasets a formula reads: its own (and its bases) and those its expressions name.</summary>
    private static List<string> DatasetsUsed(FormulaDef f, IReadOnlyDictionary<string, DatasetDef> sets)
    {
        var used = new List<string>();
        void Add(string? k)
        {
            if (k is null || used.Contains(k, StringComparer.OrdinalIgnoreCase)) return;
            if (FormulaSources.Find(k) is not null) { used.Add(k); return; }
            if (!sets.TryGetValue(k, out var d)) return;
            used.Add(k);
            Add(d.BaseKey);
            foreach (var s in d.Steps) { Add(s.RefDataset); foreach (var n in NamesIn(s.Expr)) Add(n); }
        }
        IEnumerable<string> NamesIn(string? t) => t is null ? [] : System.Text.RegularExpressions.Regex.Matches(t, @"[A-Za-z_][A-Za-z0-9_]*").Select(m => m.Value).Where(sets.ContainsKey);
        Add(f.DatasetKey);
        foreach (var t in new[] { f.FilterExpr, f.NumeratorExpr, f.DenominatorExpr, f.ValueExpr, f.DetailTemplate }) foreach (var n in NamesIn(t)) Add(n);
        return used;
    }

    // ── KPIs ─────────────────────────────────────────────────────────────────

    private static ParityDto? Parity(KpiParityResult? p) => p is null ? null : new ParityDto(p.CheckedAt, p.Weeks, p.Matches,
        string.IsNullOrEmpty(p.MismatchesJson) ? [] : JsonSerializer.Deserialize<List<ParityMismatch>>(p.MismatchesJson, KpiService.Json) ?? []);

    public async Task<List<FormulaListItem>> ListAsync(CancellationToken ct)
    {
        var defs = await db.KpiDefinitions.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync(ct);
        var formulas = await db.KpiFormulas.AsNoTracking().Where(f => f.Status != Archived).ToListAsync(ct);
        var parity = await db.KpiParityResults.AsNoTracking().ToDictionaryAsync(p => p.Code, ct);
        var live = await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine;
        return defs.Select(d =>
        {
            var pub = formulas.FirstOrDefault(f => f.Code == d.Code && f.Status == Published);
            var draft = formulas.FirstOrDefault(f => f.Code == d.Code && f.Status == Draft);
            var dto = ToDto(d) with { Engine = EngineOf(d, pub, live) };
            return new FormulaListItem(dto, pub?.Version, draft is not null, (draft ?? pub)?.DatasetKey, (draft ?? pub)?.Mode ?? "", Parity(parity.GetValueOrDefault(d.Code)));
        }).ToList();
    }

    private async Task<KpiDefinition> DefinitionAsync(string code, CancellationToken ct) =>
        await db.KpiDefinitions.FirstOrDefaultAsync(d => d.Code == code, ct)
        ?? await db.KpiDefinitions.FirstOrDefaultAsync(d => d.Code.ToUpper() == code.ToUpper(), ct) ?? throw AppError.NotFound($"KPI {code}");

    public async Task<FormulaDetail> GetAsync(string code, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        var versions = await db.KpiFormulas.AsNoTracking().Where(f => f.Code == d.Code).OrderByDescending(f => f.Version).ToListAsync(ct);
        var pub = versions.FirstOrDefault(f => f.Status == Published);
        var draft = versions.FirstOrDefault(f => f.Status == Draft);
        var current = draft ?? pub;
        var sets = await DatasetsAsync(null, ct);
        var problems = new List<FormulaProblem>();
        var chain = new List<string>();
        var parameters = new List<string>();
        var sources = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Add(string param, string where) { if (!sources.TryGetValue(param, out var l)) sources[param] = l = []; if (!l.Contains(where)) l.Add(where); }
        if (current is not null)
        {
            var def = ToDef(d.Code, d.Aggregation, ToEdit(current));
            problems = new FormulaChecker(sets, await db.KpiParameters.AsNoTracking().Select(p => p.Key).ToListAsync(ct)).CheckFormula(def);
            chain = DatasetsUsed(def, sets);
            parameters = ParamsIn(ToEdit(current)).Concat(chain.Where(sets.ContainsKey).SelectMany(k => ParamsIn(sets[k])))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var p in ParamsIn(ToEdit(current))) Add(p, "formula");
            foreach (var k in chain.Where(sets.ContainsKey)) foreach (var p in ParamsIn(sets[k])) Add(p, k);
        }
        var parity = await db.KpiParityResults.AsNoTracking().FirstOrDefaultAsync(p => p.Code == d.Code, ct);
        var live = await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine;
        var defDto = ToDto(d) with { Engine = EngineOf(d, pub, live) };
        return new FormulaDetail(defDto, pub is null ? null : ToDto(pub), draft is null ? null : ToDto(draft), versions.Select(ToDto).ToList(), chain, parameters, problems, Parity(parity), sources);
    }

    private static readonly string[] Units = ["%", "days", "min", "hours", "count"];
    private static readonly string[] Betters = ["higher", "lower", "none"];
    public static readonly string[] Aggregations = ["rate", "mean", "median", "count"];

    private static void CheckDefinition(DefinitionEdit? e)
    {
        if (e is null || string.IsNullOrWhiteSpace(e.Name)) throw AppError.Invalid("Give the KPI a name.");
        if (!Units.Contains(e.Unit)) throw AppError.Invalid($"The unit is one of: {string.Join(", ", Units)}.");
        if (!Betters.Contains(e.Better)) throw AppError.Invalid("Better is higher, lower or none.");
    }

    /// <summary>A KPI code: a letter, then letters, digits or _ (12 at most), in upper case.</summary>
    public static string CleanCode(string? code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(c, "^[A-Z][A-Z0-9_]{0,11}$"))
            throw AppError.Invalid("A KPI code starts with a letter, then letters, digits or _ (12 characters at most), e.g. A10.");
        return c;
    }

    /// <summary>
    /// Create a KPI (or clone one): its definition, and a draft formula (the cloned KPI's, else an empty one). It has a value once
    /// its formula is published; it is calculated by that formula whichever calculation source Engine settings chooses.
    /// </summary>
    public async Task<FormulaDetail> CreateAsync(NewKpi n, string user, CancellationToken ct)
    {
        var code = CleanCode(n.Code);
        var all = await db.KpiDefinitions.AsNoTracking().ToListAsync(ct);
        if (KpiCatalog.IsBuiltIn(code) || all.Any(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase)))
            throw AppError.Invalid($"There is already a KPI {code}.");
        var groups = await GroupKeysAsync(ct);
        if (!groups.Contains(n.Group ?? "")) throw AppError.Invalid($"The group is one of: {string.Join(", ", groups)}.");
        if (!Aggregations.Contains(n.Aggregation)) throw AppError.Invalid($"The aggregation is one of: {string.Join(", ", Aggregations)}.");
        CheckDefinition(n.Definition);
        KpiDefinition? from = null;
        KpiFormula? fromFormula = null;
        if (!string.IsNullOrWhiteSpace(n.CloneFrom))
        {
            from = await DefinitionAsync(n.CloneFrom.Trim(), ct);
            fromFormula = await db.KpiFormulas.AsNoTracking().Where(f => f.Code == from.Code && f.Status != Archived)
                .OrderByDescending(f => f.Status == Draft).FirstOrDefaultAsync(ct);
        }
        // Formula rows of an earlier KPI with this code (deleted) would clash with the new versions.
        await db.KpiFormulas.Where(f => f.Code == code).ExecuteDeleteAsync(ct);
        var now = DateTime.UtcNow;
        var e = n.Definition;
        db.KpiDefinitions.Add(new KpiDefinition
        {
            Code = code, Group = n.Group!, Name = e.Name.Trim(), Unit = e.Unit, Better = e.Better, Aggregation = n.Aggregation,
            Method = e.Method?.Trim() ?? "", SourceText = e.SourceText?.Trim() ?? "", Rolling = e.Rolling,
            SortOrder = all.Select(d => d.SortOrder).DefaultIfEmpty(0).Max() + 1, Engine = "formula", UpdatedBy = user, UpdatedAt = now,
        });
        var f = fromFormula is null ? new FormulaEdit(FormulaOps.Rows, null, null, null, null, null, null, true, null, true, null, null)
            : ToEdit(fromFormula) with { Notes = $"Cloned from {from!.Code} v{fromFormula.Version}" + (string.IsNullOrWhiteSpace(fromFormula.Notes) ? "" : $". {fromFormula.Notes}") };
        db.KpiFormulas.Add(new KpiFormula
        {
            Id = Guid.NewGuid(), Code = code, Version = 1, Status = Draft, Mode = f.Mode, DatasetKey = N(f.DatasetKey), FilterExpr = N(f.FilterExpr),
            NumeratorExpr = N(f.NumeratorExpr), DenominatorExpr = N(f.DenominatorExpr), ValueExpr = N(f.ValueExpr), MinExpr = N(f.MinExpr), MinInclusive = f.MinInclusive,
            MaxExpr = N(f.MaxExpr), MaxInclusive = f.MaxInclusive, DetailTemplate = N(f.DetailTemplate), Notes = N(f.Notes), CreatedBy = user, CreatedAt = now,
        });
        await db.KpiTargets.Where(t => t.Code == code).ExecuteDeleteAsync(ct);
        var copied = 0;
        if (from is not null && n.CopyTargets)
        {
            var targets = await db.KpiTargets.AsNoTracking().Where(t => t.Code == from.Code).ToListAsync(ct);
            db.KpiTargets.AddRange(targets.Select(t => new KpiTarget { Id = Guid.NewGuid(), Code = code, HospitalId = t.HospitalId, Baseline = t.Baseline, Target = t.Target }));
            copied = targets.Count;
        }
        Log("kpi", code, from is null ? $"Created the KPI: {e.Name.Trim()}"
            : $"Created the KPI by cloning {from.Code}: {e.Name.Trim()}" + (copied > 0 ? " (with its targets)" : ""), user);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await GetAsync(code, ct);
    }

    /// <summary>
    /// Delete a KPI created in the KPI Engine: its definition, formula versions, parity, targets and its place on the dashboards; every
    /// week is calculated again without it. Built-in KPIs cannot be deleted.
    /// </summary>
    public async Task DeleteAsync(string code, string user, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        if (KpiCatalog.IsBuiltIn(d.Code)) throw AppError.Invalid($"{d.Code} is a built-in KPI: it cannot be deleted.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.KpiFormulas.Where(f => f.Code == d.Code).ExecuteDeleteAsync(ct);
        await db.KpiParityResults.Where(p => p.Code == d.Code).ExecuteDeleteAsync(ct);
        await db.KpiTargets.Where(t => t.Code == d.Code).ExecuteDeleteAsync(ct);
        await KpiDashboards.RemoveAsync(db, d.Code, ct);
        await KpiTrendsLayout.RemoveAsync(db, d.Code, ct);
        db.KpiDefinitions.Remove(d);
        Log("kpi", d.Code, $"Deleted the KPI: {d.Name}", user);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        await kpi.RecalculateAllAsync(ct);
    }

    public async Task<FormulaDetail> SaveDefinitionAsync(string code, DefinitionEdit e, string user, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        CheckDefinition(e);
        var group = e.Group is { } g && !string.Equals(g, d.Group, StringComparison.OrdinalIgnoreCase) ? g : null;
        if (group is not null)
        {
            if (KpiCatalog.IsBuiltIn(d.Code)) throw AppError.Invalid($"{d.Code} is a built-in KPI: it stays in group {d.Group}.");
            group = (await GroupKeysAsync(ct)).FirstOrDefault(k => string.Equals(k, group, StringComparison.OrdinalIgnoreCase))
                ?? throw AppError.Invalid($"There is no KPI group {group}.");
            d.Group = group;
        }
        var changed = DefinitionChanges(d, e);
        if (group is not null) changed.Add("group");
        if (changed.Count > 0) Log("definition", d.Code, $"Edited the definition: {string.Join(", ", changed)}", user);
        (d.Name, d.Unit, d.Better, d.Method, d.SourceText, d.Rolling, d.UpdatedBy, d.UpdatedAt) =
            (e.Name.Trim(), e.Unit, e.Better, e.Method?.Trim() ?? "", e.SourceText?.Trim() ?? "", e.Rolling, user, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        // A created KPI's name, unit and direction are in every stored week's result: calculate them again.
        if (changed.Count > 0 && !KpiCatalog.IsBuiltIn(d.Code)) await kpi.RecalculateAllAsync(ct);
        return await GetAsync(code, ct);
    }

    /// <summary>Save the KPI's draft (one per KPI). It may have problems: publishing refuses then.</summary>
    public async Task<FormulaDetail> SaveDraftAsync(string code, FormulaEdit e, string user, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        if (!FormulaOps.Modes.Contains(e.Mode)) throw AppError.Invalid($"The mode is one of: {string.Join(", ", FormulaOps.Modes)}.");
        var draft = await db.KpiFormulas.FirstOrDefaultAsync(f => f.Code == d.Code && f.Status == Draft, ct);
        if (draft is null)
        {
            var max = await db.KpiFormulas.Where(f => f.Code == d.Code).MaxAsync(f => (int?)f.Version, ct) ?? 0;
            draft = new KpiFormula { Id = Guid.NewGuid(), Code = d.Code, Version = max + 1, Status = Draft };
            db.KpiFormulas.Add(draft);
        }
        (draft.Mode, draft.DatasetKey, draft.FilterExpr, draft.NumeratorExpr, draft.DenominatorExpr, draft.ValueExpr, draft.MinExpr, draft.MinInclusive,
            draft.MaxExpr, draft.MaxInclusive, draft.DetailTemplate, draft.Notes) =
            (e.Mode, N(e.DatasetKey), N(e.FilterExpr), N(e.NumeratorExpr), N(e.DenominatorExpr), N(e.ValueExpr), N(e.MinExpr), e.MinInclusive,
                N(e.MaxExpr), e.MaxInclusive, N(e.DetailTemplate), N(e.Notes));
        (draft.CreatedBy, draft.CreatedAt, draft.SeedHash) = (user, DateTime.UtcNow, null);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await GetAsync(code, ct);
    }

    public async Task<FormulaDetail> PublishAsync(string code, string user, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        var draft = await db.KpiFormulas.FirstOrDefaultAsync(f => f.Code == d.Code && f.Status == Draft, ct) ?? throw AppError.Invalid("There is no draft to publish.");
        var problems = (await CheckerAsync(null, ct)).CheckFormula(ToDef(d.Code, d.Aggregation, ToEdit(draft)));
        if (problems.Count > 0) throw AppError.Invalid($"Fix the draft first: {problems[0].Where}: {problems[0].Message}");
        await db.KpiFormulas.Where(f => f.Code == d.Code && f.Status == Published).ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, Archived), ct);
        (draft.Status, draft.PublishedBy, draft.PublishedAt) = (Published, user, DateTime.UtcNow);
        Log("formula", d.Code, $"Published version {draft.Version}" + (string.IsNullOrWhiteSpace(draft.Notes) ? "" : $": {draft.Notes}"), user);
        await db.SaveChangesAsync(ct);
        await db.KpiParityResults.Where(p => p.Code == d.Code).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await RecalculateIfLiveAsync(ct);
        return await GetAsync(code, ct);
    }

    public async Task<FormulaDetail> DiscardDraftAsync(string code, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        await db.KpiFormulas.Where(f => f.Code == d.Code && f.Status == Draft).ExecuteDeleteAsync(ct);
        return await GetAsync(code, ct);
    }

    /// <summary>Copy an earlier version into the draft (publish it to make it current).</summary>
    public async Task<FormulaDetail> RestoreAsync(string code, int version, string user, CancellationToken ct)
    {
        var d = await DefinitionAsync(code, ct);
        var v = await db.KpiFormulas.AsNoTracking().FirstOrDefaultAsync(f => f.Code == d.Code && f.Version == version, ct) ?? throw AppError.NotFound($"Version {version}");
        return await SaveDraftAsync(code, ToEdit(v) with { Notes = $"Restored from version {version}" + (string.IsNullOrWhiteSpace(v.Notes) ? "" : $". {v.Notes}") }, user, ct);
    }

    // ── Datasets ─────────────────────────────────────────────────────────────

    public async Task<List<DatasetListItem>> ListDatasetsAsync(CancellationToken ct)
    {
        var sets = await db.KpiDatasets.AsNoTracking().Where(d => d.Status != Archived).ToListAsync(ct);
        var ids = sets.Select(s => s.Id).ToList();
        var counts = await db.KpiDatasetSteps.AsNoTracking().Where(s => ids.Contains(s.DatasetId)).GroupBy(s => s.DatasetId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var published = await DatasetsAsync(null, ct);
        var formulas = await PublishedFormulasAsync(ct);
        var usedBy = formulas.Values.SelectMany(f => DatasetsUsed(f, published).Select(k => (k, f.Code))).ToLookup(x => x.k, x => x.Code, StringComparer.OrdinalIgnoreCase);
        return sets.GroupBy(s => s.Key).Select(g =>
        {
            var pub = g.FirstOrDefault(s => s.Status == Published);
            var draft = g.FirstOrDefault(s => s.Status == Draft);
            var cur = draft ?? pub!;
            return new DatasetListItem(g.Key, cur.Name, cur.Description, cur.BaseKey, counts.GetValueOrDefault(cur.Id), pub?.Version, draft is not null,
                usedBy[g.Key].Distinct().OrderBy(c => c).ToList());
        }).OrderBy(x => x.Key).ToList();
    }

    public async Task<DatasetDetail> GetDatasetAsync(string key, CancellationToken ct)
    {
        var versions = await db.KpiDatasets.AsNoTracking().Where(d => d.Key == key).OrderByDescending(d => d.Version).ToListAsync(ct);
        if (versions.Count == 0) throw AppError.NotFound($"Dataset {key}");
        var ids = versions.Select(v => v.Id).ToList();
        var steps = (await db.KpiDatasetSteps.AsNoTracking().Where(s => ids.Contains(s.DatasetId)).ToListAsync(ct)).ToLookup(s => s.DatasetId);
        DatasetVersionDto Dto(KpiDataset d) => new(d.Id, d.Version, d.Status, ToEdit(d, steps[d.Id]), d.CreatedBy, d.CreatedAt, d.PublishedBy, d.PublishedAt,
            d.SeedHash is not null && d.SeedHash == KpiFormulaSeed.HashOf(d, steps[d.Id]));
        var pub = versions.FirstOrDefault(v => v.Status == Published);
        var draft = versions.FirstOrDefault(v => v.Status == Draft);
        var cur = draft ?? pub!;
        var overrides = draft is null ? null : new Dictionary<string, DatasetEdit> { [key] = ToEdit(draft, steps[draft.Id]) };
        var sets = await DatasetsAsync(overrides, ct);
        var checker = new FormulaChecker(sets, await db.KpiParameters.AsNoTracking().Select(p => p.Key).ToListAsync(ct));
        var problems = checker.CheckDataset(sets[cur.Key]);
        var formulas = await PublishedFormulasAsync(ct);
        var published = await DatasetsAsync(null, ct);
        var usedBy = formulas.Values.Where(f => DatasetsUsed(f, published).Contains(key, StringComparer.OrdinalIgnoreCase)).Select(f => f.Code).OrderBy(c => c).ToList();
        var usedByDatasets = published.Values.Where(d => !string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)
                && (string.Equals(d.BaseKey, key, StringComparison.OrdinalIgnoreCase) || d.Steps.Any(s => string.Equals(s.RefDataset, key, StringComparison.OrdinalIgnoreCase))))
            .Select(d => d.Key).OrderBy(k => k).ToList();
        var fields = checker.Schema(cur.Key)?.Fields.ToList() ?? [];
        return new DatasetDetail(key, pub is null ? null : Dto(pub), draft is null ? null : Dto(draft), versions.Select(Dto).ToList(), usedBy, usedByDatasets, fields, problems);
    }

    public async Task<DatasetDetail> SaveDatasetDraftAsync(string key, DatasetEdit e, string user, CancellationToken ct)
    {
        key = key.Trim();
        if (FormulaSources.Find(key) is not null) throw AppError.Invalid($"'{key}' is a source's name.");
        if (key.Length == 0 || !key.All(c => char.IsLetterOrDigit(c) || c == '_') || !char.IsLetter(key[0])) throw AppError.Invalid("A dataset key uses letters, digits and _ only, and starts with a letter.");
        if (string.IsNullOrWhiteSpace(e.Name)) throw AppError.Invalid("Give the dataset a name.");
        if (string.IsNullOrWhiteSpace(e.BaseKey)) throw AppError.Invalid("Choose what the dataset starts from.");
        foreach (var s in e.Steps)
            if (!FormulaOps.All.Contains(s.Op)) throw AppError.Invalid($"Unknown step '{s.Op}'.");
        var draft = await db.KpiDatasets.FirstOrDefaultAsync(d => d.Key == key && d.Status == Draft, ct);
        if (draft is null)
        {
            var max = await db.KpiDatasets.Where(d => d.Key == key).MaxAsync(d => (int?)d.Version, ct) ?? 0;
            draft = new KpiDataset { Id = Guid.NewGuid(), Key = key, Version = max + 1, Status = Draft };
            db.KpiDatasets.Add(draft);
        }
        else await db.KpiDatasetSteps.Where(s => s.DatasetId == draft.Id).ExecuteDeleteAsync(ct);
        (draft.Name, draft.Description, draft.BaseKey, draft.CreatedBy, draft.CreatedAt, draft.SeedHash) = (e.Name.Trim(), N(e.Description), e.BaseKey.Trim(), user, DateTime.UtcNow, null);
        db.KpiDatasetSteps.AddRange(e.Steps.Select((s, i) => new KpiDatasetStep
        {
            Id = Guid.NewGuid(), DatasetId = draft.Id, Order = i + 1, Op = s.Op, Expr = N(s.Expr), KeyExpr = N(s.KeyExpr), OrderExpr = N(s.OrderExpr),
            Alias = N(s.Alias), RefDataset = N(s.RefDataset), RefKeyExpr = N(s.RefKeyExpr), Notes = N(s.Notes),
        }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await GetDatasetAsync(key, ct);
    }

    public async Task<DatasetDetail> PublishDatasetAsync(string key, string user, CancellationToken ct)
    {
        var draft = await db.KpiDatasets.FirstOrDefaultAsync(d => d.Key == key && d.Status == Draft, ct) ?? throw AppError.Invalid("There is no draft to publish.");
        var steps = await db.KpiDatasetSteps.AsNoTracking().Where(s => s.DatasetId == draft.Id).ToListAsync(ct);
        var edit = ToEdit(draft, steps);
        var sets = await DatasetsAsync(new Dictionary<string, DatasetEdit> { [key] = edit }, ct);
        var checker = new FormulaChecker(sets, await db.KpiParameters.AsNoTracking().Select(p => p.Key).ToListAsync(ct));
        var problems = checker.CheckDataset(sets[key]);
        if (problems.Count > 0) throw AppError.Invalid($"Fix the draft first: {problems[0].Where}: {problems[0].Message}");
        // The published formulas must still check with the new dataset (e.g. a field they read is gone).
        foreach (var f in (await PublishedFormulasAsync(ct)).Values.Where(f => DatasetsUsed(f, sets).Contains(key, StringComparer.OrdinalIgnoreCase)))
            if (checker.CheckFormula(f) is [var first, ..]) throw AppError.Invalid($"KPI {f.Code} would break: {first.Where}: {first.Message}");
        await db.KpiDatasets.Where(d => d.Key == key && d.Status == Published).ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, Archived), ct);
        (draft.Status, draft.PublishedBy, draft.PublishedAt) = (Published, user, DateTime.UtcNow);
        Log("dataset", key, $"Published version {draft.Version}", user);
        await db.SaveChangesAsync(ct);
        await db.KpiParityResults.ExecuteDeleteAsync(ct); // the results may have changed: check again
        db.ChangeTracker.Clear();
        await RecalculateIfLiveAsync(ct);
        return await GetDatasetAsync(key, ct);
    }

    public async Task<DatasetDetail?> DiscardDatasetDraftAsync(string key, CancellationToken ct)
    {
        await db.KpiDatasets.Where(d => d.Key == key && d.Status == Draft).ExecuteDeleteAsync(ct);
        return await db.KpiDatasets.AnyAsync(d => d.Key == key, ct) ? await GetDatasetAsync(key, ct) : null;
    }

    public async Task<DatasetDetail> RestoreDatasetAsync(string key, int version, string user, CancellationToken ct)
    {
        var v = await db.KpiDatasets.AsNoTracking().FirstOrDefaultAsync(d => d.Key == key && d.Version == version, ct) ?? throw AppError.NotFound($"Version {version}");
        var steps = await db.KpiDatasetSteps.AsNoTracking().Where(s => s.DatasetId == v.Id).ToListAsync(ct);
        return await SaveDatasetDraftAsync(key, ToEdit(v, steps), user, ct);
    }

    // ── Engine config ────────────────────────────────────────────────────────

    public const string CalculationSourceKey = "calculationSource";
    public static readonly string[] CalculationSources = ["code", "engine"];

    /// <summary>The chosen calculation source ("code" until someone changes it), and the parity of the published formulas.</summary>
    public async Task<EngineConfigDto> EngineConfigAsync(CancellationToken ct)
    {
        var s = await db.KpiEngineSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == CalculationSourceKey, ct);
        var kpis = await db.KpiDefinitions.CountAsync(ct);
        var parity = await db.KpiParityResults.AsNoTracking().ToListAsync(ct);
        return new EngineConfigDto(s?.Value ?? "code", s?.UpdatedBy, s?.UpdatedAt, kpis, parity.Count,
            parity.Count(p => p.Weeks > 0 && p.Matches == p.Weeks), parity.Count == 0 ? null : parity.Max(p => p.CheckedAt));
    }

    /// <summary>Store the calculation source. It is a stored choice only: the dashboards keep their built-in calculation.</summary>
    public async Task<EngineConfigDto> SaveEngineConfigAsync(EngineConfigEdit edit, string user, CancellationToken ct)
    {
        var value = edit.CalculationSource?.Trim().ToLowerInvariant() ?? "";
        if (!CalculationSources.Contains(value)) throw AppError.Invalid("The calculation source must be code or engine.");
        var s = await db.KpiEngineSettings.FirstOrDefaultAsync(x => x.Key == CalculationSourceKey, ct);
        if (s is null) db.KpiEngineSettings.Add(s = new KpiEngineSetting { Key = CalculationSourceKey });
        if (s.Value != value)
        {
            Log("source", "", $"Switched the calculation source from {SourceName(s.Value)} to {SourceName(value)}; every stored week was recalculated", user);
            (s.Value, s.UpdatedBy, s.UpdatedAt) = (value, user, DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            // Every stored week again, with the chosen calculation: the dashboards read the stored results.
            await kpi.RecalculateAllAsync(ct);
        }
        return await EngineConfigAsync(ct);
    }

    /// <summary>
    /// A published change changes the dashboards when the KPI Engine is the calculation source, or when there are KPIs created in the
    /// engine (always calculated by their formulas): calculate every week again then.
    /// </summary>
    private async Task RecalculateIfLiveAsync(CancellationToken ct)
    {
        if (await FormulasInUseAsync(ct)) await kpi.RecalculateAllAsync(ct);
    }

    /// <summary>Whether the dashboards read any published formula: the engine is the source, or a KPI was created in the engine.</summary>
    public async Task<bool> FormulasInUseAsync(CancellationToken ct) =>
        await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine || (await KpiFormulaStore.CustomKpisAsync(db, ct)).Count > 0;

    // ── Parameters ───────────────────────────────────────────────────────────

    public async Task<List<ParameterDto>> ParametersListAsync(CancellationToken ct)
    {
        var rows = await db.KpiParameters.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        var sets = await DatasetsAsync(null, ct);
        var formulas = await PublishedFormulasAsync(ct);
        var used = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in formulas.Values)
        {
            var names = ParamsIn(f.FilterExpr, f.NumeratorExpr, f.DenominatorExpr, f.ValueExpr, f.MinExpr, f.MaxExpr, f.DetailTemplate)
                .Concat(DatasetsUsed(f, sets).Where(sets.ContainsKey).SelectMany(k => ParamsIn(sets[k])));
            foreach (var n in names) (used.TryGetValue(n, out var s) ? s : used[n] = []).Add(f.Code);
        }
        return rows.Select(p => new ParameterDto(p.Key, p.Label, p.Type, JsonDocument.Parse(p.ValueJson).RootElement.Clone(), JsonDocument.Parse(p.DefaultJson).RootElement.Clone(),
            p.Unit, p.Min, p.Max, p.Description, used.GetValueOrDefault(p.Key)?.OrderBy(c => c, StringComparer.Ordinal).ToList() ?? [], p.ValueJson != p.DefaultJson, p.UpdatedBy, p.UpdatedAt)).ToList();
    }

    /// <summary>Set parameter values (key → JSON value); null resets one to its default.</summary>
    public async Task<List<ParameterDto>> SaveParametersAsync(Dictionary<string, JsonElement?> values, string user, CancellationToken ct)
    {
        var rows = await db.KpiParameters.ToDictionaryAsync(p => p.Key, StringComparer.OrdinalIgnoreCase, ct);
        var changed = new List<string>();
        foreach (var (k, v) in values)
        {
            if (!rows.TryGetValue(k, out var p)) throw AppError.Invalid($"There is no parameter @{k}.");
            var json = ParamJson(p, v);
            if (json == p.ValueJson) continue;
            changed.Add($"@{p.Key}: {Shown(p.ValueJson)} → {Shown(json)}");
            (p.ValueJson, p.UpdatedBy, p.UpdatedAt) = (json, user, DateTime.UtcNow);
        }
        if (changed.Count > 0)
            Log("parameters", "", changed.Count == 1 ? $"Changed {changed[0]}" : $"Changed {changed.Count} parameters", user, changed.Count == 1 ? null : changed);
        await db.SaveChangesAsync(ct);
        await db.KpiParityResults.ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await RecalculateIfLiveAsync(ct);
        return await ParametersListAsync(ct);
    }

    /// <summary>A parameter's new value as stored JSON, checked against its type and range; null gives its default.</summary>
    private static string ParamJson(KpiParameter p, JsonElement? v)
    {
        if (v is null || v.Value.ValueKind == JsonValueKind.Null) return p.DefaultJson;
        string json;
        var e = v.Value;
        switch (p.Type)
        {
            case "number":
                var d = e.ValueKind == JsonValueKind.Number ? e.GetDouble()
                    : e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x
                    : throw AppError.Invalid($"{p.Label} must be a number.");
                if (p.Min is { } lo && d < lo || p.Max is { } hi && d > hi) throw AppError.Invalid($"{p.Label} must be between {p.Min} and {p.Max}.");
                json = JsonSerializer.Serialize(d);
                break;
            case "list":
                if (e.ValueKind != JsonValueKind.Array) throw AppError.Invalid($"{p.Label} must be a list.");
                var items = e.EnumerateArray().Select(i => i.ToString().Trim()).Where(i => i.Length > 0).ToList();
                if (items.Count == 0) throw AppError.Invalid($"{p.Label} needs at least one value.");
                json = JsonSerializer.Serialize(items);
                break;
            default:
                var t = e.ValueKind == JsonValueKind.String ? e.GetString()?.Trim() : e.ToString();
                if (string.IsNullOrEmpty(t)) throw AppError.Invalid($"{p.Label} cannot be empty.");
                json = JsonSerializer.Serialize(t);
                break;
        }
        return json;
    }

    /// <summary>A stored JSON value as the change log shows it: 30, "text", [a, b].</summary>
    private static string Shown(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        return e.ValueKind == JsonValueKind.Array ? "[" + string.Join(", ", e.EnumerateArray().Select(x => x.ToString())) + "]" : e.ToString();
    }

    // ── Catalog and checks ───────────────────────────────────────────────────

    public async Task<FormulaCatalog> CatalogAsync(CancellationToken ct)
    {
        var fields = await db.KpiFields.AsNoTracking().OrderBy(f => f.SortOrder).ToListAsync(ct);
        var sources = FormulaSources.All.Select(s => new CatalogSource(s.Key, s.Name, s.Description,
            fields.Where(f => f.Source == s.Key).Select(f => new CatalogField(f.Name, f.Type, f.Origin, f.Description)).ToList())).ToList();
        var context = FormulaSources.ContextFields.Select(c => new CatalogField($"{c.Object}.{c.Field}", c.Type, "context", c.Description)).ToList();
        var sets = await db.KpiDatasets.AsNoTracking().Where(d => d.Status != Archived).Select(d => d.Key).Distinct().OrderBy(k => k).ToListAsync(ct);
        var parameters = await db.KpiParameters.AsNoTracking().OrderBy(p => p.SortOrder).Select(p => p.Key).ToListAsync(ct);
        var hospitals = await db.Hospitals.AsNoTracking().OrderBy(h => h.SortOrder).Select(h => h.Slug).ToListAsync(ct);
        return new FormulaCatalog(sources, context, FormulaFunctions.Catalog.ToList(), FormulaOps.Help, FormulaFunctions.TemplateVariables.Select(v => new TemplateVar(v.Name, v.Description)).ToList(), sets,
            ["ListA", "ListB", .. parameters], hospitals);
    }

    public async Task<ValidateResult> ValidateAsync(ValidateRequest r, CancellationToken ct)
    {
        var checker = await CheckerAsync(r.Datasets, ct);
        var problems = new List<FormulaProblem>();
        var row = string.IsNullOrWhiteSpace(r.DatasetKey) ? null : checker.Schema(r.DatasetKey);
        if (!string.IsNullOrWhiteSpace(r.DatasetKey) && row is null && r.Kind is "row" or "order")
            problems.Add(new FormulaProblem("Dataset", $"There is no dataset '{r.DatasetKey}'."));
        else switch (r.Kind)
        {
            case "order": checker.CheckOrder(r.Expr, row ?? new RowSchema(), problems, "Order"); break;
            case "template": checker.CheckTemplate(r.Expr, new FormulaDef("", "rate", FormulaOps.Rows, r.DatasetKey), row, problems); break;
            case "scalar": checker.CheckText(r.Expr, null, problems, "Expression", required: false); break;
            default: checker.CheckText(r.Expr, row ?? new RowSchema(), problems, "Expression", required: false); break;
        }
        return new ValidateResult(problems.Count == 0, problems, row?.Fields.OrderBy(f => f).ToList() ?? []);
    }

    // ── Preview ──────────────────────────────────────────────────────────────

    private static Dictionary<string, object?> Show(FormulaRow r)
    {
        var d = new Dictionary<string, object?>();
        foreach (var (k, v) in r.Fields())
        {
            if (k.Equals("PatientName", StringComparison.OrdinalIgnoreCase)) continue;
            d[k] = k.Equals("PatientId", StringComparison.OrdinalIgnoreCase) ? KpiCalculator.Mask(v as string)
                : v is FormulaRow m ? (k.Equals("prev", StringComparison.OrdinalIgnoreCase) ? "(previous row)" : "matched")
                : v is null && r.TryGet(k, out _) && IsRowField(k) ? "no match" : FormulaValues.Display(v);
        }
        return d;
        static bool IsRowField(string k) => k is "adm" or "latest";
    }

    /// <summary>The value range of a mean or median, as the preview explains its tick: "0 ≤ value ≤ @maxCaseMinutes".</summary>
    private static string? RangeText(FormulaDef f)
    {
        if (f.MinExpr is null && f.MaxExpr is null) return "has a value (no range)";
        var lo = f.MinExpr is null ? "" : $"{f.MinExpr} {(f.MinInclusive ? "≤" : "<")} ";
        var hi = f.MaxExpr is null ? "" : $" {(f.MaxInclusive ? "≤" : "<")} {f.MaxExpr}";
        return lo + "value" + hi;
    }

    public async Task<PreviewResult> PreviewAsync(PreviewRequest r, CancellationToken ct)
    {
        var hospitals = await db.Hospitals.AsNoTracking().OrderBy(h => h.SortOrder).ToListAsync(ct);
        var h = (string.IsNullOrWhiteSpace(r.Hospital) ? null : hospitals.FirstOrDefault(x => x.Slug == r.Hospital))
                ?? (r.WeekId is { } wid ? hospitals.FirstOrDefault(x => db.KpiWeeks.Any(w => w.Id == wid && w.HospitalId == x.Id)) : null);
        // Default: the hospital with the latest calculated week.
        if (h is null)
        {
            var latest = await db.KpiWeeks.AsNoTracking().Where(w => !w.Imported).OrderByDescending(w => w.WeekStart).FirstOrDefaultAsync(ct);
            h = latest is null ? hospitals.FirstOrDefault() : hospitals.First(x => x.Id == latest.HospitalId);
        }
        string unit = "count";
        FormulaDef? formula = null;
        if (r.Code is not null)
        {
            var d = await DefinitionAsync(r.Code, ct);
            unit = d.Unit;
            var edit = r.Formula;
            if (edit is null)
            {
                var stored = await db.KpiFormulas.AsNoTracking().Where(f => f.Code == d.Code && f.Status != Archived).OrderByDescending(f => f.Status == Draft).FirstOrDefaultAsync(ct);
                if (stored is not null) edit = ToEdit(stored);
            }
            if (edit is not null) formula = ToDef(d.Code, d.Aggregation, edit);
        }
        var empty = new PreviewResult(null, [], null, null, null, null, null, unit, null, null, [], [], 0, [], [], null);
        if (h is null) return empty with { Error = "There is no hospital." };

        var sets = await DatasetsAsync(r.Datasets, ct);
        var parameters = await ParametersAsync(r.Parameters, ct);
        var checker = new FormulaChecker(sets, parameters.Keys);
        var problems = formula is not null ? checker.CheckFormula(formula)
            : !string.IsNullOrWhiteSpace(r.DatasetKey) && sets.TryGetValue(r.DatasetKey, out var dd) ? checker.CheckDataset(dd) : [];

        var (fh, weeks) = await HospitalAsync(h, ct);
        var weekDtos = weeks.OrderByDescending(w => w.WeekStart)
            .Select(w => new PreviewWeek(w.Id, w.Title, w.WeekStart.ToString("yyyy-MM-dd"), h.Slug, h.Name, w.Imported)).ToList();
        var week = (r.WeekId is { } id ? weeks.FirstOrDefault(w => w.Id == id) : null) ?? weeks.Where(w => !w.Imported).MaxBy(w => w.WeekStart);
        if (week is null) return empty with { Weeks = weekDtos, Problems = problems, Error = $"{h.Name} has no week with files yet." };
        var weekDto = weekDtos.First(w => w.Id == week.Id);
        if (week.Imported) return empty with { Week = weekDto, Weeks = weekDtos, Problems = problems, Error = "This week holds only imported KPI values (no rows): choose another week." };

        var engine = new FormulaEngine(sets, parameters, fh);
        var ctx = engine.Week(await WeekInputsAsync(week, fh, ct));
        // A KPI created in the engine has no built-in value to compare with (its stored value is its own published formula's).
        var builtIn = formula is not null && KpiCatalog.IsBuiltIn(formula.Code);
        var coded = builtIn ? await CodedAsync(week, ct) : null;
        var codedValue = formula is null ? null : coded?.FirstOrDefault(k => k.Code == formula.Code);
        PreviewCoded? codedDto = codedValue is null ? null : new PreviewCoded(codedValue.Value, codedValue.Numerator, codedValue.Denominator, codedValue.Basis, codedValue.Detail);

        List<PreviewDataset> Funnel(IEnumerable<string> keys) => keys.Where(k => ctx.Traces.ContainsKey(k)).Select(k =>
        {
            var t = ctx.Traces[k];
            return new PreviewDataset(k, sets.TryGetValue(k, out var ds) ? ds.Name : k, t.BaseKey, t.BaseRows,
                t.Steps.Select(s => new PreviewStep(s.Order, s.Op, s.Label, s.In, s.Out, s.Note, s.Dropped.Select(Show).ToList())).ToList(), t.Rows);
        }).ToList();

        try
        {
            if (formula is null)
            {
                if (string.IsNullOrWhiteSpace(r.DatasetKey)) return empty with { Week = weekDto, Weeks = weekDtos, Error = "Choose a KPI or a dataset to preview." };
                var rows = ctx.Rows(r.DatasetKey);
                return empty with
                {
                    Week = weekDto, Weeks = weekDtos, Value = rows.Count, Funnel = Funnel(ctx.Chain(r.DatasetKey)),
                    Rows = rows.Take(50).Select(x => new PreviewRow(true, null, Show(x))).ToList(), RowCount = rows.Count, Problems = problems,
                };
            }
            var o = ctx.Evaluate(formula);
            var counted = o.Counted.ToHashSet(ReferenceEqualityComparer.Instance);
            var valueNode = formula.Mode == FormulaOps.Rows && formula.Aggregation is "mean" or "median" && formula.ValueExpr is not null ? formula.ValueExpr : null;
            var sample = o.Rows.Take(50).Select(x => new PreviewRow(counted.Contains(x),
                valueNode is null ? null : FormulaValues.Num(Safe(() => ctx.Eval(valueNode, x))), Show(x))).ToList();
            var used = DatasetsUsed(formula, sets);
            var funnelKeys = formula.DatasetKey is null ? used : ctx.Chain(formula.DatasetKey).Concat(used).Distinct(StringComparer.OrdinalIgnoreCase);

            // The same formula on the hospital's last weeks, next to the coded values.
            var series = new List<PreviewSeriesPoint>();
            foreach (var w in weeks.Where(w => !w.Imported).OrderByDescending(w => w.WeekStart).Take(Math.Clamp(r.Weeks ?? 8, 1, 26)).Reverse())
            {
                var c = builtIn ? (await CodedAsync(w, ct))?.FirstOrDefault(k => k.Code == formula.Code) : null;
                try
                {
                    var v = w.Id == week.Id ? o.Value : engine.Week(await WeekInputsAsync(w, fh, ct)).Evaluate(formula).Value;
                    series.Add(new PreviewSeriesPoint(w.Id, w.Title, w.WeekStart.ToString("yyyy-MM-dd"), v, c?.Value, !builtIn || Same(v, c?.Value), null));
                }
                catch (FormulaException e) { series.Add(new PreviewSeriesPoint(w.Id, w.Title, w.WeekStart.ToString("yyyy-MM-dd"), null, c?.Value, false, e.Message)); }
            }
            var match = !builtIn || codedValue is null ? (bool?)null : Same(o.Value, codedValue.Value) && Basis(o.Agg) == codedValue.Basis;
            return new PreviewResult(weekDto, weekDtos, o.Value,
                o.Agg.Kind switch { "rate" => o.Agg.Num, "mean" => o.Agg.Sum, _ => null },
                o.Agg.Kind switch { "rate" => o.Agg.Den, "mean" => o.Agg.N, _ => null },
                Basis(o.Agg), o.Detail, unit, codedDto, match, Funnel(funnelKeys), sample, o.Rows.Count, series, problems, null,
                formula.Mode != FormulaOps.Rows ? null : formula.Aggregation switch { "rate" => "numerator", "mean" or "median" => "range", _ => null },
                formula.Mode != FormulaOps.Rows ? null : formula.Aggregation == "rate" ? formula.NumeratorExpr : formula.Aggregation is "mean" or "median" ? RangeText(formula) : null,
                o.Counted.Count);
        }
        catch (FormulaException e)
        {
            return empty with
            {
                Week = weekDto, Weeks = weekDtos, Coded = codedDto, Funnel = Funnel(ctx.Traces.Keys), Problems = problems,
                Error = e.Message,
            };
        }
    }

    private static object? Safe(Func<object?> f)
    {
        try { return f(); }
        catch (FormulaException) { return null; }
    }

    // ── Parity ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Every published formula on every stored week with files, against the coded result (value and basis). Kept per KPI
    /// (KpiParityResults); the list shows it. This is the check a KPI must pass before its Engine can become "formula".
    /// </summary>
    public async Task<List<FormulaListItem>> ParityAsync(CancellationToken ct)
    {
        // A KPI created in the engine has no built-in calculation to compare with.
        var formulas = (await PublishedFormulasAsync(ct)).Where(f => KpiCatalog.IsBuiltIn(f.Key)).ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        var sets = await DatasetsAsync(null, ct);
        var parameters = await ParametersAsync(null, ct);
        var tally = formulas.Keys.ToDictionary(k => k, _ => (Weeks: 0, Matches: 0, Mismatches: new List<ParityMismatch>()), StringComparer.OrdinalIgnoreCase);
        foreach (var h in await db.Hospitals.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(ct))
        {
            var (fh, weeks) = await HospitalAsync(h, ct);
            var engine = new FormulaEngine(sets, parameters, fh);
            foreach (var week in weeks.Where(w => !w.Imported))
            {
                var coded = await CodedAsync(week, ct);
                if (coded is null) continue;
                var ctx = engine.Week(await WeekInputsAsync(week, fh, ct));
                foreach (var (code, f) in formulas)
                {
                    var c = coded.FirstOrDefault(k => k.Code == code);
                    var t = tally[code];
                    t.Weeks++;
                    try
                    {
                        var o = ctx.Evaluate(f);
                        if (c is not null && Same(o.Value, c.Value) && Basis(o.Agg) == c.Basis) t.Matches++;
                        else if (t.Mismatches.Count < 10)
                            t.Mismatches.Add(new ParityMismatch(h.Name, week.Title, week.Id, o.Value, c?.Value, Basis(o.Agg), c?.Basis, null));
                    }
                    catch (FormulaException e)
                    {
                        if (t.Mismatches.Count < 10) t.Mismatches.Add(new ParityMismatch(h.Name, week.Title, week.Id, null, c?.Value, null, c?.Basis, e.Message));
                    }
                    tally[code] = t;
                }
            }
        }
        var now = DateTime.UtcNow;
        await db.KpiParityResults.ExecuteDeleteAsync(ct);
        db.KpiParityResults.AddRange(tally.Select(x => new KpiParityResult
        {
            Code = x.Key, CheckedAt = now, Weeks = x.Value.Weeks, Matches = x.Value.Matches,
            MismatchesJson = x.Value.Mismatches.Count == 0 ? null : JsonSerializer.Serialize(x.Value.Mismatches, KpiService.Json),
        }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await ListAsync(ct);
    }
}
