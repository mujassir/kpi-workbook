using System.Text.Json;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Tests;

/// <summary>The KPI Engine's setup file (export, then import elsewhere) and the change log of Engine settings.</summary>
public sealed class EngineSetupTests : IAsyncLifetime
{
    private SqliteConnection _conn = null!;
    private KpiDbContext _db = null!;
    private KpiFormulaService _s = null!;
    private DirectoryInfo _data = null!;

    public async Task InitializeAsync()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        await _conn.OpenAsync();
        _db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(_conn).Options);
        await _db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(_db);
        _data = Directory.CreateTempSubdirectory("kpi-setup");
        var kpi = new KpiService(_db, new DataPaths(_data.FullName));
        await kpi.SeedAsync(default);
        await KpiFormulaSeed.RunAsync(_db);
        _s = new KpiFormulaService(_db, kpi);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conn.DisposeAsync();
        _data.Delete(true);
    }

    private static JsonElement Json(EngineSetupFile f) => JsonSerializer.SerializeToElement(f, KpiService.Json);

    [Fact]
    public async Task Importing_the_apps_own_export_changes_nothing()
    {
        var file = await _s.ExportAsync("admin", default);
        Assert.NotEmpty(file.Kpis);
        Assert.NotEmpty(file.Datasets);
        var r = await _s.ImportAsync(Json(file), "same.json", apply: true, "admin", default);
        Assert.Empty(r.Changes);
        Assert.False(r.Applied);
        Assert.Empty(await _s.ChangesAsync(50, default));
    }

    [Fact]
    public async Task An_import_publishes_what_differs_as_new_versions_and_logs_it()
    {
        var file = await _s.ExportAsync("admin", default);
        var k = file.Kpis.First(x => x.Formula is not null);
        var p = (await _db.KpiParameters.AsNoTracking().FirstAsync(x => x.Type == "number")).Key;
        var value = JsonSerializer.SerializeToElement(file.Parameters[p].GetDouble() + 1);
        var edited = file with
        {
            Kpis = file.Kpis.Select(x => x.Code == k.Code ? x with { Formula = x.Formula! with { Notes = "From staging" } } : x).ToList(),
            Parameters = file.Parameters.ToDictionary(x => x.Key, x => x.Key == p ? value : x.Value),
        };

        // Preview: says what changes, changes nothing.
        var preview = await _s.ImportAsync(Json(edited), "staging.json", apply: false, "admin", default);
        Assert.False(preview.Applied);
        Assert.Equal(2, preview.Changes.Count);
        Assert.Contains(preview.Changes, c => c.Kind == "formula" && c.Subject == k.Code);
        Assert.Contains(preview.Changes, c => c.Kind == "parameter" && c.Subject == "@" + p);
        Assert.Equal(k.Version, (await _s.GetAsync(k.Code, default)).Published!.Version);

        // Apply: a new published version, the earlier one archived; the parameter saved; one log line.
        var applied = await _s.ImportAsync(Json(edited), "staging.json", apply: true, "admin", default);
        Assert.True(applied.Applied);
        var detail = await _s.GetAsync(k.Code, default);
        Assert.Equal(k.Version + 1, detail.Published!.Version);
        Assert.Equal("From staging", detail.Published.Formula.Notes);
        Assert.Contains(detail.Versions, v => v.Version == k.Version && v.Status == KpiFormulaService.Archived);
        Assert.Equal(value.GetDouble(), (await _s.ParametersListAsync(default)).First(x => x.Key == p).Value.GetDouble());
        var log = Assert.Single(await _s.ChangesAsync(50, default));
        Assert.Equal("import", log.Kind);
        Assert.Equal("staging.json", log.Subject);
        Assert.Equal(2, log.Details.Count);

        // Again: nothing left to change.
        Assert.Empty((await _s.ImportAsync(Json(edited), "staging.json", apply: false, "admin", default)).Changes);
    }

    [Fact]
    public async Task A_draft_in_progress_stays_after_the_imported_version()
    {
        var file = await _s.ExportAsync("admin", default);
        var k = file.Kpis.First(x => x.Formula is not null);
        await _s.SaveDraftAsync(k.Code, k.Formula! with { Notes = "Work in progress" }, "admin", default);
        var edited = file with { Kpis = file.Kpis.Select(x => x.Code == k.Code ? x with { Formula = x.Formula! with { Notes = "Imported" } } : x).ToList() };
        await _s.ImportAsync(Json(edited), "f.json", apply: true, "admin", default);
        var d = await _s.GetAsync(k.Code, default);
        Assert.Equal("Imported", d.Published!.Formula.Notes);
        Assert.Equal("Work in progress", d.Draft!.Formula.Notes);
        Assert.True(d.Draft.Version > d.Published.Version);
    }

    [Fact]
    public async Task A_file_with_a_broken_formula_changes_nothing()
    {
        var file = await _s.ExportAsync("admin", default);
        var k = file.Kpis.First(x => x.Formula is { Mode: "rows" });
        var edited = file with { Kpis = file.Kpis.Select(x => x.Code == k.Code ? x with { Formula = x.Formula! with { NumeratorExpr = "noSuchField = 1" } } : x).ToList() };
        var e = await Assert.ThrowsAsync<AppError>(() => _s.ImportAsync(Json(edited), "bad.json", apply: true, "admin", default));
        Assert.Contains(k.Code, e.Message);
        Assert.Equal(k.Version, (await _s.GetAsync(k.Code, default)).Published!.Version);
        Assert.Empty(await _s.ChangesAsync(50, default));
    }

    [Fact]
    public async Task A_setup_file_with_an_unknown_field_a_wrong_type_or_a_missing_value_changes_nothing()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(Json(await _s.ExportAsync("admin", default)).GetRawText())!;
        async Task<string> Refused(Action<System.Text.Json.Nodes.JsonNode> edit)
        {
            var n = node.DeepClone();
            edit(n);
            return (await Assert.ThrowsAsync<AppError>(() => _s.ImportAsync(JsonDocument.Parse(n.ToJsonString()).RootElement, "bad.json", true, "admin", default))).Message;
        }
        Assert.Contains("'nmae'", await Refused(n => n["kpis"]![0]!["definition"]!["nmae"] = "x"));
        Assert.Contains("kpis[0].definition.rolling", await Refused(n => n["kpis"]![0]!["definition"]!["rolling"] = "yes"));
        Assert.Contains("kpis[0].definition.unit", await Refused(n => n["kpis"]![0]!["definition"]!["unit"] = null));
        Assert.Contains("datasets", await Refused(n => n.AsObject().Remove("datasets")));
    }

    [Fact]
    public async Task Not_a_setup_file_is_refused()
    {
        var e = await Assert.ThrowsAsync<AppError>(() => _s.ImportAsync(JsonSerializer.SerializeToElement(new { hello = 1 }), "x.json", false, "admin", default));
        Assert.Contains("not a KPI Engine setup file", e.Message);
    }

    [Fact]
    public async Task Publishing_and_saving_parameters_are_logged()
    {
        var k = (await _s.ListAsync(default)).First(x => x.PublishedVersion is not null).Definition.Code;
        var cur = (await _s.GetAsync(k, default)).Published!.Formula;
        await _s.SaveDraftAsync(k, cur with { Notes = "Tweak" }, "alice", default);
        await _s.PublishAsync(k, "alice", default);
        var p = (await _db.KpiParameters.AsNoTracking().FirstAsync(x => x.Type == "number"));
        var v = JsonSerializer.Deserialize<double>(p.ValueJson) + 1;
        await _s.SaveParametersAsync(new() { [p.Key] = JsonSerializer.SerializeToElement(v) }, "bob", default);
        await _s.SaveParametersAsync(new() { [p.Key] = JsonSerializer.SerializeToElement(v) }, "bob", default); // unchanged: no line

        var log = await _s.ChangesAsync(50, default);
        Assert.Equal(2, log.Count);
        Assert.Equal(("parameters", "bob"), (log[0].Kind, log[0].By));
        Assert.Contains("@" + p.Key, log[0].Summary);
        Assert.Equal(("formula", k, "alice"), (log[1].Kind, log[1].Subject, log[1].By));
        Assert.StartsWith("Published version", log[1].Summary);
    }

    [Fact]
    public async Task The_apps_own_time_stamps_come_back_as_UTC()
    {
        var k = (await _s.ListAsync(default))[0];
        Assert.Equal(DateTimeKind.Utc, k.Definition.UpdatedAt.Kind);
        var f = await _s.GetAsync(k.Definition.Code, default);
        Assert.Equal(DateTimeKind.Utc, f.Published!.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, f.Published.PublishedAt!.Value.Kind);
        // The hospital files' clock times are not time stamps of the app: they keep no kind.
        var model = _db.Model.FindEntityType(typeof(KpiAdmissionRow))!;
        Assert.Null(model.FindProperty(nameof(KpiAdmissionRow.RequestedAt))!.GetValueConverter());
        Assert.Null(_db.Model.FindEntityType(typeof(KpiWeek))!.FindProperty(nameof(KpiWeek.WeekStart))!.GetValueConverter());
    }

    [Fact]
    public async Task The_setup_exports_as_a_workbook()
    {
        var file = await _s.ExportAsync("admin", default);
        using var wb = new ClosedXML.Excel.XLWorkbook(new MemoryStream(await _s.ExportExcelAsync("admin", default)));
        Assert.Equal(["KPIs", "Datasets", "Parameters"], wb.Worksheets.Select(w => w.Name));
        var kpis = wb.Worksheet("KPIs");
        Assert.Equal(file.Kpis.Count, kpis.LastRowUsed()!.RowNumber() - 4);
        Assert.Equal(file.Kpis[0].Code, kpis.Cell(5, 1).GetString());
        Assert.Equal(file.Datasets.Sum(d => Math.Max(1, d.Dataset.Steps.Count)), wb.Worksheet("Datasets").LastRowUsed()!.RowNumber() - 4);
        Assert.Equal(file.Parameters.Count, wb.Worksheet("Parameters").LastRowUsed()!.RowNumber() - 4);
    }
}
