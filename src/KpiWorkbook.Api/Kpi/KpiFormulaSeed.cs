using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The KPI formulas, datasets and parameters of Kpi/formulas.json, and their seeding into the database. Each seeded row keeps
/// SeedHash = the hash of its content; a later seed replaces only rows still equal to their seed (an admin's edits stay).
/// </summary>
public static class KpiFormulaSeed
{
    public const string SeedUser = "seed";

    public sealed record SeedParam(string Key, string Label, string Type, JsonElement Value, string? Unit, double? Min, double? Max, string? Description);
    public sealed record SeedStep(string Op, string? Expr, string? Key, string? Order, string? Alias, string? Ref, string? RefKey, string? Notes);
    public sealed record SeedDataset(string Key, string Name, string? Description, string Base, List<SeedStep> Steps);
    public sealed record SeedKpi(string Code, string Mode, string? Dataset, string? Filter, string? Numerator, string? Denominator, string? Value,
        string? Min, bool? MinInclusive, string? Max, bool? MaxInclusive, string? Detail, string? Notes);
    public sealed record SeedFile(string Source, List<SeedParam> Parameters, List<SeedDataset> Datasets, List<SeedKpi> Kpis);

    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web);
    private static SeedFile? _file;

    public static SeedFile Load()
    {
        if (_file is not null) return _file;
        using var s = typeof(KpiFormulaSeed).Assembly.GetManifestResourceStream("KpiWorkbook.Api.Kpi.formulas.json")
                      ?? throw new InvalidOperationException("formulas.json is not embedded.");
        return _file = JsonSerializer.Deserialize<SeedFile>(s, Opts) ?? throw new InvalidOperationException("formulas.json is empty.");
    }

    // ── As the engine runs them (tests, and the first start before the database has them) ──

    public static StepDef Step(SeedStep s) => new(s.Op, s.Expr, s.Key, s.Order, s.Alias, s.Ref, s.RefKey, s.Notes);

    public static Dictionary<string, DatasetDef> Datasets() =>
        Load().Datasets.ToDictionary(d => d.Key, d => new DatasetDef(d.Key, d.Name, d.Description, d.Base, d.Steps.Select(Step).ToList()), StringComparer.OrdinalIgnoreCase);

    public static Dictionary<string, FormulaDef> Formulas() =>
        Load().Kpis.ToDictionary(k => k.Code, k => Formula(k, KpiCatalog.All.First(d => d.Code == k.Code).Agg), StringComparer.OrdinalIgnoreCase);

    public static FormulaDef Formula(SeedKpi k, string aggregation) => new(k.Code, aggregation, k.Mode, k.Dataset, k.Filter, k.Numerator, k.Denominator, k.Value,
        k.Min, k.MinInclusive ?? true, k.Max, k.MaxInclusive ?? true, k.Detail);

    public static Dictionary<string, object?> Parameters() =>
        Load().Parameters.ToDictionary(p => p.Key, p => ParamValue(p.Type, p.Value.GetRawText()), StringComparer.OrdinalIgnoreCase);

    /// <summary>A parameter's JSON value as the engine reads it: a number, a text, or a list of texts.</summary>
    public static object? ParamValue(string type, string json)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "null" : json);
        var e = doc.RootElement;
        return e.ValueKind switch
        {
            JsonValueKind.Number => e.GetDouble(),
            JsonValueKind.String => type == "number" && double.TryParse(e.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : e.GetString(),
            JsonValueKind.Array => e.EnumerateArray().Select(x => (object?)(x.ValueKind == JsonValueKind.Number ? x.GetDouble() : x.ToString())).ToList(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    // ── Hashes of content (what makes a row "still as seeded") ──

    private static string Hash(params object?[] parts)
    {
        var text = string.Join("\u001e", parts.Select(p => p switch { null => "∅", bool b => b ? "1" : "0", double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture), _ => p.ToString() }));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    public static string HashOf(KpiDefinition d) => Hash(d.Group, d.Name, d.Unit, d.Better, d.Aggregation, d.Method, d.SourceText, d.Rolling, d.SortOrder);
    public static string HashOf(KpiFormula f) => Hash(f.Mode, f.DatasetKey, f.FilterExpr, f.NumeratorExpr, f.DenominatorExpr, f.ValueExpr, f.MinExpr, f.MinInclusive,
        f.MaxExpr, f.MaxInclusive, f.DetailTemplate, f.Notes);
    public static string HashOf(KpiDataset d, IEnumerable<KpiDatasetStep> steps) => Hash(d.Name, d.Description, d.BaseKey,
        string.Join("\u001d", steps.OrderBy(s => s.Order).Select(s => Hash(s.Op, s.Expr, s.KeyExpr, s.OrderExpr, s.Alias, s.RefDataset, s.RefKeyExpr, s.Notes))));
    /// <summary>What a dataset's steps calculate, without their notes: equal when only the wording differs.</summary>
    private static string CalcOf(IEnumerable<KpiDatasetStep> steps) =>
        string.Join("\u001d", steps.OrderBy(s => s.Order).Select(s => Hash(s.Op, s.Expr, s.KeyExpr, s.OrderExpr, s.Alias, s.RefDataset, s.RefKeyExpr)));
    public static string HashOf(KpiParameter p) => Hash(p.Label, p.Type, p.DefaultJson, p.Unit, p.Min, p.Max, p.Description, p.SortOrder);

    // ── Seeding ──

    public static async Task RunAsync(KpiDbContext db, CancellationToken ct = default)
    {
        var file = Load();
        var now = DateTime.UtcNow;

        // Parameters: a new default replaces the value only when the value was still the old default.
        var parameters = await db.KpiParameters.ToDictionaryAsync(p => p.Key, StringComparer.OrdinalIgnoreCase, ct);
        for (var i = 0; i < file.Parameters.Count; i++)
        {
            var s = file.Parameters[i];
            var seeded = new KpiParameter
            {
                Key = s.Key, Label = s.Label, Type = s.Type, DefaultJson = s.Value.GetRawText(), ValueJson = s.Value.GetRawText(), Unit = s.Unit,
                Min = s.Min, Max = s.Max, Description = s.Description, SortOrder = i + 1, UpdatedBy = SeedUser, UpdatedAt = now,
            };
            seeded.SeedHash = HashOf(seeded);
            if (!parameters.TryGetValue(s.Key, out var p)) { db.KpiParameters.Add(seeded); continue; }
            if (p.SeedHash == seeded.SeedHash) continue;
            if (p.ValueJson == p.DefaultJson) p.ValueJson = seeded.ValueJson;
            (p.Label, p.Type, p.DefaultJson, p.Unit, p.Min, p.Max, p.Description, p.SortOrder, p.SeedHash) =
                (seeded.Label, seeded.Type, seeded.DefaultJson, seeded.Unit, seeded.Min, seeded.Max, seeded.Description, seeded.SortOrder, seeded.SeedHash);
        }

        // Definitions: from the catalog the dashboards use, replaced only while unedited.
        var defs = await db.KpiDefinitions.ToDictionaryAsync(d => d.Code, StringComparer.OrdinalIgnoreCase, ct);
        for (var i = 0; i < KpiCatalog.All.Length; i++)
        {
            var c = KpiCatalog.All[i];
            var seeded = new KpiDefinition
            {
                Code = c.Code, Group = c.Group, Name = c.Name, Unit = c.Unit, Better = c.Better, Aggregation = c.Agg, Method = c.Method, SourceText = c.Source,
                Rolling = KpiCatalog.Rolling.Contains(c.Code), SortOrder = i + 1, Engine = "code", UpdatedBy = SeedUser, UpdatedAt = now,
            };
            seeded.SeedHash = HashOf(seeded);
            if (!defs.TryGetValue(c.Code, out var d)) { db.KpiDefinitions.Add(seeded); continue; }
            if (d.SeedHash == seeded.SeedHash || d.SeedHash != HashOf(d)) continue;
            (d.Group, d.Name, d.Unit, d.Better, d.Aggregation, d.Method, d.SourceText, d.Rolling, d.SortOrder, d.SeedHash, d.UpdatedBy, d.UpdatedAt) =
                (seeded.Group, seeded.Name, seeded.Unit, seeded.Better, seeded.Aggregation, seeded.Method, seeded.SourceText, seeded.Rolling,
                    seeded.SortOrder, seeded.SeedHash, SeedUser, now);
        }

        // Formulas: a new seed version is published only while the published one is the seed's own, unedited.
        var formulas = await db.KpiFormulas.ToListAsync(ct);
        foreach (var k in file.Kpis)
        {
            var seeded = new KpiFormula
            {
                Id = Guid.NewGuid(), Code = k.Code, Status = "published", Mode = k.Mode, DatasetKey = k.Dataset, FilterExpr = k.Filter, NumeratorExpr = k.Numerator,
                DenominatorExpr = k.Denominator, ValueExpr = k.Value, MinExpr = k.Min, MinInclusive = k.MinInclusive ?? true, MaxExpr = k.Max,
                MaxInclusive = k.MaxInclusive ?? true, DetailTemplate = k.Detail, Notes = k.Notes, CreatedBy = SeedUser, CreatedAt = now, PublishedBy = SeedUser, PublishedAt = now,
            };
            seeded.SeedHash = HashOf(seeded);
            var mine = formulas.Where(f => f.Code == k.Code).ToList();
            var published = mine.FirstOrDefault(f => f.Status == "published");
            if (published is null && mine.Count == 0) { seeded.Version = 1; db.KpiFormulas.Add(seeded); continue; }
            if (published is null || published.SeedHash == seeded.SeedHash || published.SeedHash is null || published.SeedHash != HashOf(published)) continue;
            published.Status = "archived";
            seeded.Version = mine.Max(f => f.Version) + 1;
            db.KpiFormulas.Add(seeded);
        }

        // Datasets: the same rule, with their steps.
        var datasets = await db.KpiDatasets.ToListAsync(ct);
        var steps = await db.KpiDatasetSteps.ToListAsync(ct);
        foreach (var s in file.Datasets)
        {
            var seeded = new KpiDataset
            {
                Id = Guid.NewGuid(), Key = s.Key, Status = "published", Name = s.Name, Description = s.Description, BaseKey = s.Base,
                CreatedBy = SeedUser, CreatedAt = now, PublishedBy = SeedUser, PublishedAt = now,
            };
            var seededSteps = s.Steps.Select((x, i) => new KpiDatasetStep
            {
                Id = Guid.NewGuid(), DatasetId = seeded.Id, Order = i + 1, Op = x.Op, Expr = x.Expr, KeyExpr = x.Key, OrderExpr = x.Order, Alias = x.Alias,
                RefDataset = x.Ref, RefKeyExpr = x.RefKey, Notes = x.Notes,
            }).ToList();
            seeded.SeedHash = HashOf(seeded, seededSteps);
            var mine = datasets.Where(d => d.Key == s.Key).ToList();
            var published = mine.FirstOrDefault(d => d.Status == "published");
            if (published is null && mine.Count == 0)
            {
                seeded.Version = 1;
                db.KpiDatasets.Add(seeded);
                db.KpiDatasetSteps.AddRange(seededSteps);
                continue;
            }
            if (published is null || published.SeedHash == seeded.SeedHash || published.SeedHash is null
                || published.SeedHash != HashOf(published, steps.Where(x => x.DatasetId == published.Id))) continue;
            // Only the wording changed (name, description, step notes): update the seed's own version in place rather than adding a version.
            var current = steps.Where(x => x.DatasetId == published.Id).OrderBy(x => x.Order).ToList();
            if (published.BaseKey == seeded.BaseKey && CalcOf(current) == CalcOf(seededSteps))
            {
                (published.Name, published.Description) = (seeded.Name, seeded.Description);
                for (var i = 0; i < current.Count; i++) current[i].Notes = seededSteps[i].Notes;
                published.SeedHash = seeded.SeedHash;
                continue;
            }
            published.Status = "archived";
            seeded.Version = mine.Max(d => d.Version) + 1;
            db.KpiDatasets.Add(seeded);
            db.KpiDatasetSteps.AddRange(seededSteps);
        }

        // The data dictionary follows the code's sources.
        var fields = FormulaSources.All.SelectMany(src => src.Fields.Select((f, i) => (src, f, i))).ToList();
        var stored = await db.KpiFields.OrderBy(f => f.Source).ThenBy(f => f.SortOrder).ToListAsync(ct);
        var same = stored.Count == fields.Count && stored.OrderBy(f => f.Source, StringComparer.Ordinal).ThenBy(f => f.SortOrder)
            .Zip(fields.OrderBy(x => x.src.Key, StringComparer.Ordinal).ThenBy(x => x.i))
            .All(p => p.First.Source == p.Second.src.Key && p.First.Name == p.Second.f.Name && p.First.Type == p.Second.f.Type
                      && p.First.Origin == p.Second.f.Origin && p.First.Description == p.Second.f.Description);
        if (!same)
        {
            db.KpiFields.RemoveRange(stored);
            db.KpiFields.AddRange(fields.Select(x => new KpiField
            {
                Id = Guid.NewGuid(), Source = x.src.Key, Name = x.f.Name, Type = x.f.Type, Origin = x.f.Origin, Description = x.f.Description, SortOrder = x.i + 1,
            }));
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }
}
