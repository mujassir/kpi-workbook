using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>One line of the Engine settings change log.</summary>
public sealed record EngineChangeDto(Guid Id, DateTime At, string By, string Kind, string Subject, string Summary, List<string> Details);

/// <summary>
/// The KPI Engine's setup as a file: every KPI's definition and published formula, the published datasets and the parameter values.
/// Exported from one app (say staging) and imported into another (production), or kept as a backup.
/// </summary>
public sealed record EngineSetupFile(string App, int Format, DateTime ExportedAt, string ExportedBy, string CalculationSource,
    List<EngineSetupKpi> Kpis, List<EngineSetupDataset> Datasets, Dictionary<string, JsonElement> Parameters);
public sealed record EngineSetupKpi(string Code, DefinitionEdit Definition, FormulaEdit? Formula, int? Version);
public sealed record EngineSetupDataset(string Key, DatasetEdit Dataset, int Version);

/// <summary>What an import changes (or changed, when Applied): one line per KPI, dataset or parameter that differs from this app.</summary>
public sealed record EngineImportResult(bool Applied, string? FileName, string? ExportedBy, DateTime? ExportedAt, List<EngineImportChange> Changes,
    List<string> Warnings, bool Recalculated);
public sealed record EngineImportChange(string Kind, string Subject, string Summary);

public sealed partial class KpiFormulaService
{
    public const string SetupApp = "kpi-engine", ChangeKindImport = "import";
    public const int SetupFormat = 1;

    // ── Change log ───────────────────────────────────────────────────────────

    /// <summary>Add a change log line; it is saved with the change it records (the caller's SaveChangesAsync).</summary>
    private void Log(string kind, string subject, string summary, string user, IEnumerable<string>? details = null)
    {
        var lines = details?.ToList();
        db.KpiEngineChanges.Add(new KpiEngineChange
        {
            Id = Guid.NewGuid(), At = DateTime.UtcNow, By = user, Kind = kind, Subject = subject, Summary = summary,
            DetailsJson = lines is { Count: > 0 } ? JsonSerializer.Serialize(lines) : null,
        });
    }

    private static string SourceName(string? source) => source == KpiFormulaStore.Engine ? "KPI Engine formulas" : "built-in code";

    /// <summary>The definition fields an edit changes, by name.</summary>
    private static List<string> DefinitionChanges(KpiDefinition d, DefinitionEdit e)
    {
        var l = new List<string>();
        if (d.Name != e.Name.Trim()) l.Add("name");
        if (d.Unit != e.Unit) l.Add("unit");
        if (d.Better != e.Better) l.Add("better");
        if (d.Method != (e.Method?.Trim() ?? "")) l.Add("method");
        if (d.SourceText != (e.SourceText?.Trim() ?? "")) l.Add("source");
        if (d.Rolling != e.Rolling) l.Add("rolling");
        return l;
    }

    /// <summary>The change log, newest first.</summary>
    public async Task<List<EngineChangeDto>> ChangesAsync(int take, CancellationToken ct)
    {
        var rows = await db.KpiEngineChanges.AsNoTracking().OrderByDescending(c => c.At).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);
        return rows.Select(c => new EngineChangeDto(c.Id, c.At, c.By, c.Kind, c.Subject, c.Summary,
            string.IsNullOrEmpty(c.DetailsJson) ? [] : JsonSerializer.Deserialize<List<string>>(c.DetailsJson) ?? [])).ToList();
    }

    // ── Export ───────────────────────────────────────────────────────────────

    public async Task<EngineSetupFile> ExportAsync(string user, CancellationToken ct)
    {
        var defs = await db.KpiDefinitions.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync(ct);
        var formulas = await db.KpiFormulas.AsNoTracking().Where(f => f.Status == Published).ToDictionaryAsync(f => f.Code, ct);
        var sets = await db.KpiDatasets.AsNoTracking().Where(d => d.Status == Published).OrderBy(d => d.Key).ToListAsync(ct);
        var ids = sets.Select(s => s.Id).ToList();
        var steps = (await db.KpiDatasetSteps.AsNoTracking().Where(s => ids.Contains(s.DatasetId)).ToListAsync(ct)).ToLookup(s => s.DatasetId);
        var parameters = await db.KpiParameters.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        return new EngineSetupFile(SetupApp, SetupFormat, DateTime.UtcNow, user, await KpiFormulaStore.SourceAsync(db, ct),
            defs.Select(d => new EngineSetupKpi(d.Code, new DefinitionEdit(d.Name, d.Unit, d.Better, d.Method, d.SourceText, d.Rolling),
                formulas.TryGetValue(d.Code, out var f) ? ToEdit(f) : null, formulas.GetValueOrDefault(d.Code)?.Version)).ToList(),
            sets.Select(d => new EngineSetupDataset(d.Key, ToEdit(d, steps[d.Id]), d.Version)).ToList(),
            parameters.ToDictionary(p => p.Key, p => JsonDocument.Parse(p.ValueJson).RootElement.Clone()));
    }

    /// <summary>The same setup as a workbook to read and review (KpiEngineSetupExcel).</summary>
    public async Task<byte[]> ExportExcelAsync(string user, CancellationToken ct)
    {
        var file = await ExportAsync(user, ct);
        var defs = await db.KpiDefinitions.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync(ct);
        var parameters = await db.KpiParameters.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        return KpiEngineSetupExcel.Build(file, defs, parameters);
    }

    // ── Import ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Read a setup file and compare it with this app. With apply, publish each formula and dataset that differs as a new version
    /// (the earlier ones stay in their history), save the definitions and parameter values that differ, and recalculate every week
    /// when the KPI Engine is the calculation source. Everything is checked first: a file with a problem changes nothing.
    /// The calculation source is never changed by an import.
    /// </summary>
    public async Task<EngineImportResult> ImportAsync(JsonElement body, string? fileName, bool apply, string user, CancellationToken ct)
    {
        EngineSetupFile? file;
        try { file = body.Deserialize<EngineSetupFile>(KpiService.Json); }
        catch (JsonException e) { throw AppError.Invalid($"This is not a KPI Engine setup file: {e.Message}"); }
        if (file is null || file.App != SetupApp) throw AppError.Invalid("This is not a KPI Engine setup file (exported from Engine settings).");
        if (file.Format != SetupFormat) throw AppError.Invalid($"The file is format {file.Format}; this app reads format {SetupFormat}.");

        var changes = new List<EngineImportChange>();
        var warnings = new List<string>();
        var now = DateTime.UtcNow;

        // Datasets: the published version of each, compared on what it holds.
        var sets = await db.KpiDatasets.Where(d => d.Status != Archived).ToListAsync(ct);
        var setIds = sets.Select(s => s.Id).ToList();
        var setSteps = (await db.KpiDatasetSteps.AsNoTracking().Where(s => setIds.Contains(s.DatasetId)).ToListAsync(ct)).ToLookup(s => s.DatasetId);
        var newSets = new Dictionary<string, DatasetEdit>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in file.Datasets ?? [])
        {
            var key = x.Key?.Trim() ?? "";
            if (key.Length == 0 || !key.All(c => char.IsLetterOrDigit(c) || c == '_') || !char.IsLetter(key[0]) || FormulaSources.Find(key) is not null)
                throw AppError.Invalid($"The file has a dataset with the key '{x.Key}', which is not a dataset key.");
            if (x.Dataset is null || string.IsNullOrWhiteSpace(x.Dataset.Name) || string.IsNullOrWhiteSpace(x.Dataset.BaseKey))
                throw AppError.Invalid($"Dataset {key} in the file has no name or no base.");
            foreach (var s in x.Dataset.Steps ?? []) if (!FormulaOps.All.Contains(s.Op)) throw AppError.Invalid($"Dataset {key} has an unknown step '{s.Op}'.");
            var edit = Clean(x.Dataset);
            var pub = sets.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase) && d.Status == Published);
            if (pub is not null && Same(Clean(ToEdit(pub, setSteps[pub.Id])), edit)) continue;
            newSets[pub?.Key ?? key] = edit;
            changes.Add(new EngineImportChange("dataset", pub?.Key ?? key, pub is null ? $"New dataset ({edit.Steps.Count} steps)"
                : $"Published as version {NextVersion(sets.Where(d => d.Key == pub.Key).Select(d => d.Version))} (was {pub.Version})"));
        }

        // KPIs: definitions and formulas. A KPI this app does not have is left out.
        var defs = await db.KpiDefinitions.ToDictionaryAsync(d => d.Code, StringComparer.OrdinalIgnoreCase, ct);
        var formulas = await db.KpiFormulas.Where(f => f.Status != Archived).ToListAsync(ct);
        var allVersions = await db.KpiFormulas.AsNoTracking().GroupBy(f => f.Code).Select(g => new { g.Key, Max = g.Max(f => f.Version) }).ToDictionaryAsync(x => x.Key, x => x.Max, ct);
        var newFormulas = new Dictionary<string, FormulaEdit>(StringComparer.OrdinalIgnoreCase);
        var newDefs = new Dictionary<string, DefinitionEdit>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in file.Kpis ?? [])
        {
            if (!defs.TryGetValue(k.Code ?? "", out var d)) { warnings.Add($"KPI {k.Code} is not in this app: left out."); continue; }
            if (k.Definition is { } e)
            {
                if (string.IsNullOrWhiteSpace(e.Name) || !Units.Contains(e.Unit) || !Betters.Contains(e.Better))
                    throw AppError.Invalid($"KPI {d.Code}'s definition in the file needs a name, a unit ({string.Join(", ", Units)}) and better (higher, lower or none).");
                var fields = DefinitionChanges(d, e);
                if (fields.Count > 0)
                {
                    newDefs[d.Code] = e;
                    changes.Add(new EngineImportChange("definition", d.Code, $"Definition: {string.Join(", ", fields)}"));
                }
            }
            if (k.Formula is not { } f) continue;
            if (!FormulaOps.Modes.Contains(f.Mode)) throw AppError.Invalid($"KPI {d.Code}'s formula in the file has an unknown mode '{f.Mode}'.");
            var clean = Clean(f);
            var pub = formulas.FirstOrDefault(x => x.Code == d.Code && x.Status == Published);
            if (pub is not null && Clean(ToEdit(pub)) == clean) continue;
            newFormulas[d.Code] = clean;
            changes.Add(new EngineImportChange("formula", d.Code, pub is null ? "Formula published (it had none)"
                : $"Formula published as version {allVersions.GetValueOrDefault(d.Code) + 1} (was {pub.Version})"));
        }

        // Parameters: values only; a parameter this app does not have is left out.
        var parameters = await db.KpiParameters.ToDictionaryAsync(p => p.Key, StringComparer.OrdinalIgnoreCase, ct);
        var newParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in file.Parameters ?? [])
        {
            if (!parameters.TryGetValue(key, out var p)) { warnings.Add($"Parameter @{key} is not in this app: left out."); continue; }
            var json = ParamJson(p, value);
            if (Compact(json) == Compact(p.ValueJson)) continue;
            newParams[p.Key] = json;
            changes.Add(new EngineImportChange("parameter", "@" + p.Key, $"{Shown(p.ValueJson)} → {Shown(json)}"));
        }

        var source = await KpiFormulaStore.SourceAsync(db, ct);
        if (!string.Equals(file.CalculationSource, source, StringComparison.OrdinalIgnoreCase))
            warnings.Add($"The file's app used the {SourceName(file.CalculationSource)}; this app keeps the {SourceName(source)} (change it on this page).");

        // Every formula and dataset as they would be, checked together.
        var allSets = await DatasetsAsync(newSets, ct);
        var checker = new FormulaChecker(allSets, parameters.Keys);
        var problems = new List<string>();
        foreach (var k in newSets.Keys)
            problems.AddRange(checker.CheckDataset(allSets[k]).Select(p => $"Dataset {k}: {p.Where}: {p.Message}"));
        var published = formulas.Where(f => f.Status == Published).ToDictionary(f => f.Code, ToEdit, StringComparer.OrdinalIgnoreCase);
        foreach (var (code, f) in newFormulas) published[code] = f;
        foreach (var (code, f) in published)
            if (defs.TryGetValue(code, out var d) && (newFormulas.ContainsKey(code) || newSets.Count > 0))
                problems.AddRange(checker.CheckFormula(ToDef(d.Code, d.Aggregation, f)).Select(p => $"KPI {code}: {p.Where}: {p.Message}"));
        if (problems.Count > 0)
            throw AppError.Invalid($"The file cannot be imported: {string.Join(" · ", problems.Take(3))}" + (problems.Count > 3 ? $" (and {problems.Count - 3} more)" : ""));

        var result = new EngineImportResult(false, fileName, file.ExportedBy, file.ExportedAt, changes, warnings, false);
        if (!apply || changes.Count == 0) return result;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var (key, e) in newSets)
        {
            var mine = sets.Where(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)).ToList();
            var version = NextVersion(mine.Select(d => d.Version));
            foreach (var p in mine.Where(d => d.Status == Published)) p.Status = Archived;
            // A draft in progress stays a draft, after the imported version.
            foreach (var dr in mine.Where(d => d.Status == Draft)) dr.Version = version + 1;
            await db.SaveChangesAsync(ct);
            var row = new KpiDataset
            {
                Id = Guid.NewGuid(), Key = key, Version = version, Status = Published, Name = e.Name, Description = e.Description, BaseKey = e.BaseKey,
                CreatedBy = user, CreatedAt = now, PublishedBy = user, PublishedAt = now,
            };
            db.KpiDatasets.Add(row);
            db.KpiDatasetSteps.AddRange(e.Steps.Select((s, i) => new KpiDatasetStep
            {
                Id = Guid.NewGuid(), DatasetId = row.Id, Order = i + 1, Op = s.Op, Expr = s.Expr, KeyExpr = s.KeyExpr, OrderExpr = s.OrderExpr,
                Alias = s.Alias, RefDataset = s.RefDataset, RefKeyExpr = s.RefKeyExpr, Notes = s.Notes,
            }));
        }
        await db.SaveChangesAsync(ct);
        foreach (var (code, f) in newFormulas)
        {
            var version = allVersions.GetValueOrDefault(code) + 1;
            foreach (var p in formulas.Where(x => x.Code == code && x.Status == Published)) p.Status = Archived;
            foreach (var dr in formulas.Where(x => x.Code == code && x.Status == Draft)) dr.Version = version + 1;
            // Archive and renumber first: the unique (code, version) index is checked row by row.
            await db.SaveChangesAsync(ct);
            db.KpiFormulas.Add(new KpiFormula
            {
                Id = Guid.NewGuid(), Code = code, Version = version, Status = Published, Mode = f.Mode, DatasetKey = f.DatasetKey, FilterExpr = f.FilterExpr,
                NumeratorExpr = f.NumeratorExpr, DenominatorExpr = f.DenominatorExpr, ValueExpr = f.ValueExpr, MinExpr = f.MinExpr, MinInclusive = f.MinInclusive,
                MaxExpr = f.MaxExpr, MaxInclusive = f.MaxInclusive, DetailTemplate = f.DetailTemplate, Notes = f.Notes,
                CreatedBy = user, CreatedAt = now, PublishedBy = user, PublishedAt = now,
            });
        }
        foreach (var (code, e) in newDefs)
        {
            var d = defs[code];
            (d.Name, d.Unit, d.Better, d.Method, d.SourceText, d.Rolling, d.UpdatedBy, d.UpdatedAt) =
                (e.Name.Trim(), e.Unit, e.Better, e.Method?.Trim() ?? "", e.SourceText?.Trim() ?? "", e.Rolling, user, now);
        }
        foreach (var (key, json) in newParams) (parameters[key].ValueJson, parameters[key].UpdatedBy, parameters[key].UpdatedAt) = (json, user, now);

        var counts = changes.GroupBy(c => c.Kind).Select(g => $"{g.Count()} {Plural(g.Key, g.Count())}");
        Log(ChangeKindImport, fileName ?? "", $"Imported {string.Join(", ", counts)}" + (file.ExportedBy is { Length: > 0 } by ? $" (exported by {by}, {file.ExportedAt:d MMM yyyy})" : ""),
            user, changes.Select(c => $"{c.Subject}: {c.Summary}"));
        await db.SaveChangesAsync(ct);
        await db.KpiParityResults.ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        var live = source == KpiFormulaStore.Engine;
        if (live) await kpi.RecalculateAllAsync(ct);
        return result with { Applied = true, Recalculated = live };
    }

    /// <summary>A JSON value without its spacing: the seed writes lists as the file has them.</summary>
    private static string Compact(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(doc.RootElement);
    }

    private static int NextVersion(IEnumerable<int> versions) => versions.DefaultIfEmpty(0).Max() + 1;

    private static string Plural(string kind, int n) => n == 1 ? kind : kind + "s";

    private static FormulaEdit Clean(FormulaEdit f) => new(f.Mode, N(f.DatasetKey), N(f.FilterExpr), N(f.NumeratorExpr), N(f.DenominatorExpr), N(f.ValueExpr),
        N(f.MinExpr), f.MinInclusive, N(f.MaxExpr), f.MaxInclusive, N(f.DetailTemplate), N(f.Notes));

    private static DatasetEdit Clean(DatasetEdit d) => new(d.Name.Trim(), N(d.Description), d.BaseKey.Trim(),
        (d.Steps ?? []).Select(s => new StepEdit(s.Op, N(s.Expr), N(s.KeyExpr), N(s.OrderExpr), N(s.Alias), N(s.RefDataset), N(s.RefKeyExpr), N(s.Notes))).ToList());

    private static bool Same(DatasetEdit a, DatasetEdit b) => a.Name == b.Name && a.Description == b.Description && a.BaseKey == b.BaseKey && a.Steps.SequenceEqual(b.Steps);
}
