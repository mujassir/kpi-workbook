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
/// <param name="Groups">The KPI groups and their names, in order. Null in files from before groups could be edited.</param>
/// <param name="Dashboards">The arranged dashboard sections (section → KPI codes in tile order); a section not listed shows its default tiles. Null in files from before dashboard layouts: they are left as they are.</param>
public sealed record EngineSetupFile(string App, int Format, DateTime ExportedAt, string ExportedBy, string CalculationSource,
    List<EngineSetupKpi> Kpis, List<EngineSetupDataset> Datasets, Dictionary<string, JsonElement> Parameters,
    Dictionary<string, List<string>>? Dashboards = null, List<EngineSetupGroup>? Groups = null, List<EngineSetupPage>? Pages = null,
    TrendsLayout? Trends = null);
/// <summary>A custom dashboard in the file. An import adds the ones this app lacks and updates the others; it deletes none. Null list: files from before custom dashboards.</summary>
public sealed record EngineSetupPage(string Key, string Label, string Title, string Purpose, string Icon, string Status, bool Seeded, DashboardLayoutJson Layout);
/// <summary>A KPI group in the file, in the file's order. An import adds the groups this app lacks and renames the others; it deletes none.</summary>
public sealed record EngineSetupGroup(string Key, string Name);
/// <param name="Custom">A KPI created in the KPI Engine: an import creates it in an app that does not have it (with its Group and Aggregation).</param>
public sealed record EngineSetupKpi(string Code, DefinitionEdit Definition, FormulaEdit? Formula, int? Version,
    string? Group = null, string? Aggregation = null, bool Custom = false);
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
        var layouts = await db.KpiDashboardLayouts.AsNoTracking().ToListAsync(ct);
        var groups = await GroupNamesAsync(db, ct);
        var pages = await db.KpiDashboardPages.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        var trends = KpiTrendsLayout.Read((await db.KpiEngineSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == KpiTrendsLayout.SettingKey, ct))?.Value);
        return new EngineSetupFile(SetupApp, SetupFormat, DateTime.UtcNow, user, await KpiFormulaStore.SourceAsync(db, ct),
            defs.Select(d => new EngineSetupKpi(d.Code, new DefinitionEdit(d.Name, d.Unit, d.Better, d.Method, d.SourceText, d.Rolling),
                formulas.TryGetValue(d.Code, out var f) ? ToEdit(f) : null, formulas.GetValueOrDefault(d.Code)?.Version,
                d.Group, d.Aggregation, !KpiCatalog.IsBuiltIn(d.Code))).ToList(),
            sets.Select(d => new EngineSetupDataset(d.Key, ToEdit(d, steps[d.Id]), d.Version)).ToList(),
            parameters.ToDictionary(p => p.Key, p => JsonDocument.Parse(p.ValueJson).RootElement.Clone()),
            layouts.Where(l => KpiDashboards.Sections.Contains(l.Section)).OrderBy(l => Array.IndexOf(KpiDashboards.Sections, l.Section))
                .ToDictionary(l => l.Section, KpiDashboards.Codes),
            groups.Select(g => new EngineSetupGroup(g.Key, g.Value)).ToList(),
            pages.Select(p => new EngineSetupPage(p.Key, p.Label, p.Title, p.Purpose, p.Icon, p.Status, p.Seeded, KpiDashboards.Layout(p))).ToList(),
            trends);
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

        // KPI groups: the ones this app lacks are added (last in the order), the others take the file's name.
        var groupRows = await db.KpiGroups.ToListAsync(ct);
        var newGroups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in file.Groups ?? [])
        {
            var key = (g.Key ?? "").Trim().ToUpperInvariant();
            var name = (g.Name ?? "").Trim();
            if (!GroupKey().IsMatch(key) || name.Length == 0 || name.Length > MaxGroupName || newGroups.ContainsKey(key))
                throw AppError.Invalid($"The file has a KPI group '{g.Key}' that is not a group key, has no name, or is listed twice.");
            var mine = groupRows.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
            if (mine is null)
            {
                newGroups[key] = name;
                changes.Add(new EngineImportChange("group", key, $"New group: {name}"));
            }
            else if (mine.Name != name)
            {
                renamed[mine.Key] = name;
                changes.Add(new EngineImportChange("group", mine.Key, $"Renamed: {mine.Name} → {name}"));
            }
        }
        var groupNames = groupRows.Select(r => renamed.GetValueOrDefault(r.Key, r.Name)).Concat(newGroups.Values).ToList();
        if (groupNames.Count != groupNames.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            throw AppError.Invalid("After the import two KPI groups would have the same name.");
        var knownGroups = groupRows.Select(r => r.Key).Concat(newGroups.Keys).Concat(DefaultGroups.Select(d => d.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // KPIs: definitions and formulas. A KPI created in the other app's KPI Engine is created here; another KPI this app does not have is left out.
        var defs = await db.KpiDefinitions.ToDictionaryAsync(d => d.Code, StringComparer.OrdinalIgnoreCase, ct);
        var newKpis = new Dictionary<string, (string Group, string Aggregation, DefinitionEdit Definition)>(StringComparer.OrdinalIgnoreCase);
        var formulas = await db.KpiFormulas.Where(f => f.Status != Archived).ToListAsync(ct);
        var allVersions = await db.KpiFormulas.AsNoTracking().GroupBy(f => f.Code).Select(g => new { g.Key, Max = g.Max(f => f.Version) }).ToDictionaryAsync(x => x.Key, x => x.Max, ct);
        var newFormulas = new Dictionary<string, FormulaEdit>(StringComparer.OrdinalIgnoreCase);
        var newDefs = new Dictionary<string, DefinitionEdit>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in file.Kpis ?? [])
        {
            if (!defs.ContainsKey(k.Code ?? "") && k.Custom)
            {
                var code = CleanCode(k.Code);
                if (KpiCatalog.IsBuiltIn(code) || newKpis.ContainsKey(code)) throw AppError.Invalid($"The file has KPI {code} twice, or as a new KPI with a built-in code.");
                if (!knownGroups.Contains(k.Group ?? "") || !Aggregations.Contains(k.Aggregation ?? ""))
                    throw AppError.Invalid($"New KPI {code} in the file needs a group ({string.Join(", ", knownGroups)}) and an aggregation ({string.Join(", ", Aggregations)}).");
                try { CheckDefinition(k.Definition); }
                catch (AppError err) { throw AppError.Invalid($"New KPI {code} in the file: {err.Message}"); }
                newKpis[code] = (k.Group!, k.Aggregation!, k.Definition);
                changes.Add(new EngineImportChange("kpi", code, $"New KPI: {k.Definition.Name.Trim()}"));
                if (k.Formula is { } nf)
                {
                    if (!FormulaOps.Modes.Contains(nf.Mode)) throw AppError.Invalid($"KPI {code}'s formula in the file has an unknown mode '{nf.Mode}'.");
                    newFormulas[code] = Clean(nf);
                    changes.Add(new EngineImportChange("formula", code, "Formula published (it had none)"));
                }
                continue;
            }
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

        // Dashboard layouts: each section as the file arranges it (a section it does not list goes back to its default tiles).
        var layouts = await db.KpiDashboardLayouts.ToListAsync(ct);
        var newLayouts = new Dictionary<string, List<string>?>();
        if (file.Dashboards is { } boards)
        {
            var known = defs.Keys.Concat(newKpis.Keys).ToDictionary(c => c, c => defs.TryGetValue(c, out var x) ? x.Code : c, StringComparer.OrdinalIgnoreCase);
            foreach (var section in KpiDashboards.Sections)
            {
                var mine = layouts.FirstOrDefault(l => l.Section == section) is { } l ? KpiDashboards.Codes(l) : null;
                List<string>? theirs = null;
                if (boards.TryGetValue(section, out var list))
                {
                    theirs = [];
                    foreach (var c in list ?? [])
                    {
                        if (!known.TryGetValue(c?.Trim() ?? "", out var code)) { warnings.Add($"Dashboard {section}: KPI {c} is not in this app: left out."); continue; }
                        if (!theirs.Contains(code)) theirs.Add(code);
                    }
                }
                if (mine is null ? theirs is null : theirs is not null && mine.SequenceEqual(theirs)) continue;
                newLayouts[section] = theirs;
                changes.Add(new EngineImportChange("dashboard", section, theirs is null ? "Back to the default tiles" : $"Tiles: {(theirs.Count == 0 ? "none" : string.Join(", ", theirs))}"));
            }
            foreach (var section in boards.Keys.Where(k => !KpiDashboards.Sections.Contains(k)))
                warnings.Add($"Dashboard section {section} is not in this app: left out.");
        }

        // Custom dashboards: added when this app lacks them, else updated to the file's; none deleted.
        var pageRows = await db.KpiDashboardPages.ToListAsync(ct);
        var newPages = new List<(EngineSetupPage Page, string Json)>();
        if (file.Pages is { } filePages)
        {
            var known = defs.Keys.Concat(newKpis.Keys).ToDictionary(c => c, c => defs.TryGetValue(c, out var x) ? x.Code : c, StringComparer.OrdinalIgnoreCase);
            foreach (var fp in filePages)
            {
                var key = fp?.Key?.Trim().ToLowerInvariant() ?? "";
                if (fp is null || !System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9][a-z0-9-]{1,39}$") || string.IsNullOrWhiteSpace(fp.Label) || string.IsNullOrWhiteSpace(fp.Title)
                    || fp.Label.Trim().Length > KpiDashboards.MaxLabel || fp.Title.Trim().Length > KpiDashboards.MaxTitle || (fp.Purpose?.Trim().Length ?? 0) > KpiDashboards.MaxPurpose)
                { warnings.Add($"Custom dashboard {fp?.Key}: not a custom dashboard: left out."); continue; }
                var layout = KpiDashboards.Clean(fp.Layout ?? new([], []), known, w => warnings.Add($"Custom dashboard {key}: {w}"));
                var json = KpiDashboards.Serialize(layout);
                var icon = KpiDashboards.Icons.Contains(fp.Icon) ? fp.Icon : "dashboard";
                var status = fp.Status == KpiDashboards.Retired ? KpiDashboards.Retired : KpiDashboards.Active;
                var page = fp with { Key = key, Label = fp.Label.Trim(), Title = fp.Title.Trim(), Purpose = fp.Purpose?.Trim() ?? "", Icon = icon, Status = status, Layout = layout };
                var mine = pageRows.FirstOrDefault(r => r.Key == key);
                if (mine is null) { newPages.Add((page, json)); changes.Add(new EngineImportChange("page", key, $"Add the custom dashboard {page.Label}")); continue; }
                var what = new List<string>();
                if (mine.Label != page.Label) what.Add("menu label");
                if (mine.Title != page.Title) what.Add("title");
                if (mine.Purpose != page.Purpose) what.Add("purpose");
                if (mine.Icon != page.Icon) what.Add("icon");
                if (mine.Status != page.Status) what.Add(page.Status == KpiDashboards.Retired ? "retired" : "brought back");
                if (KpiDashboards.Serialize(KpiDashboards.Layout(mine)) != json) what.Add("layout");
                if (what.Count == 0) continue;
                newPages.Add((page, json));
                changes.Add(new EngineImportChange("page", key, "Change " + string.Join(", ", what)));
            }
        }

        // The Trends page: as the file lays it out (a file without one leaves it as it is).
        var trendsRow = await db.KpiEngineSettings.FirstOrDefaultAsync(s => s.Key == KpiTrendsLayout.SettingKey, ct);
        string? newTrends = null;
        if (file.Trends is { } fileTrends)
        {
            var known = defs.Keys.Concat(newKpis.Keys).ToDictionary(c => c, c => defs.TryGetValue(c, out var x) ? x.Code : c, StringComparer.OrdinalIgnoreCase);
            var json = KpiTrendsLayout.Write(KpiTrendsLayout.Clean(fileTrends, known, warnings.Add));
            if (trendsRow is null || KpiTrendsLayout.Write(KpiTrendsLayout.Read(trendsRow.Value)!) != json)
            {
                newTrends = json;
                changes.Add(new EngineImportChange("trends", "Trends", "Lay out the Trends page as the file does"));
            }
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
        {
            var agg = defs.TryGetValue(code, out var d) ? d.Aggregation : newKpis.TryGetValue(code, out var nk) ? nk.Aggregation : null;
            if (agg is not null && (newFormulas.ContainsKey(code) || newSets.Count > 0))
                problems.AddRange(checker.CheckFormula(ToDef(code, agg, f)).Select(p => $"KPI {code}: {p.Where}: {p.Message}"));
        }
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
        var groupOrder = groupRows.Select(r => r.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var (key, name) in newGroups)
            db.KpiGroups.Add(new KpiGroupDefinition { Key = key, Name = name, SortOrder = ++groupOrder, UpdatedBy = user, UpdatedAt = now });
        foreach (var (key, name) in renamed)
        {
            var r = groupRows.First(x => x.Key == key);
            (r.Name, r.UpdatedBy, r.UpdatedAt) = (name, user, now);
        }
        await db.SaveChangesAsync(ct);
        var order = defs.Values.Select(d => d.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var (code, (group, aggregation, e)) in newKpis)
        {
            db.KpiDefinitions.Add(new KpiDefinition
            {
                Code = code, Group = group, Name = e.Name.Trim(), Unit = e.Unit, Better = e.Better, Aggregation = aggregation, Method = e.Method?.Trim() ?? "",
                SourceText = e.SourceText?.Trim() ?? "", Rolling = e.Rolling, SortOrder = ++order, Engine = "formula", UpdatedBy = user, UpdatedAt = now,
            });
            allVersions.Remove(code);
        }
        foreach (var (section, codes) in newLayouts)
        {
            var row = layouts.FirstOrDefault(l => l.Section == section);
            if (codes is null) { if (row is not null) db.KpiDashboardLayouts.Remove(row); continue; }
            if (row is null) db.KpiDashboardLayouts.Add(row = new KpiDashboardLayout { Section = section });
            (row.CodesJson, row.UpdatedBy, row.UpdatedAt) = (JsonSerializer.Serialize(codes), user, now);
        }
        if (newTrends is not null)
        {
            if (trendsRow is null) db.KpiEngineSettings.Add(trendsRow = new KpiEngineSetting { Key = KpiTrendsLayout.SettingKey });
            (trendsRow.Value, trendsRow.UpdatedBy, trendsRow.UpdatedAt) = (newTrends, user, now);
        }
        var pageOrder = pageRows.Select(r => r.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var (pg, json) in newPages)
        {
            var row = pageRows.FirstOrDefault(r => r.Key == pg.Key);
            if (row is null) db.KpiDashboardPages.Add(row = new KpiDashboardPage { Key = pg.Key, SortOrder = ++pageOrder, Seeded = pg.Seeded, CreatedBy = user, CreatedAt = now });
            (row.Label, row.Title, row.Purpose, row.Icon, row.Status, row.LayoutJson, row.UpdatedBy, row.UpdatedAt) =
                (pg.Label, pg.Title, pg.Purpose, pg.Icon, pg.Status, json, user, now);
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
        // The dashboards read the formulas when the engine is the source, and always for the KPIs created in the engine.
        var recalc = changes.Any(c => c.Kind is not ("dashboard" or "group" or "page" or "trends")) && await FormulasInUseAsync(ct);
        if (recalc) await kpi.RecalculateAllAsync(ct);
        return result with { Applied = true, Recalculated = recalc };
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
