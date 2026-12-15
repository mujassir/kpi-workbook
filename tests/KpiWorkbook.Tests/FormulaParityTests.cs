using System.Text;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace KpiWorkbook.Tests;

/// <summary>
/// The seeded KPI formulas (Kpi/formulas.json, run by the formula engine) give the same values as KpiCalculator on every
/// sample week of every hospital: the gate for ever switching a KPI to its stored formula.
/// </summary>
public sealed class FormulaParityTests(ITestOutputHelper output)
{
    internal static string? SamplesFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KpiWorkbook.sln"))) dir = dir.Parent;
        var folder = dir is null ? null : Path.Combine(dir.FullName, "samples");
        return folder is not null && Directory.Exists(folder) ? folder : null;
    }

    /// <summary>A database with the formulas seeded and every sample week imported.</summary>
    internal static async Task<(SqliteConnection Conn, KpiDbContext Db, KpiService Service, DirectoryInfo Data)> SampleDbAsync(string folder, bool ssi = true)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-formulas");
        var service = new KpiService(db, new DataPaths(data.FullName));
        await service.SeedAsync(default);
        await KpiFormulaSeed.RunAsync(db);
        var kinds = new[] { KpiService.Admissions, KpiService.Approvals, KpiService.Cancellations, KpiService.Ssi };
        foreach (var hospital in Directory.GetDirectories(folder).Select(Path.GetFileName).Order())
            foreach (var weekDir in Directory.GetDirectories(Path.Combine(folder, hospital!)).Order())
            {
                var uploads = Directory.GetFiles(weekDir).Order().Select((f, i) => (f, i)).Where(x => ssi || kinds[x.i] != KpiService.Ssi)
                    .Select(x => new KpiUpload(kinds[x.i], Path.GetFileName(x.f), File.OpenRead(x.f))).ToList();
                await service.CreateAsync("test", hospital!, "Week " + Path.GetFileName(weekDir), null, null, uploads, default);
                foreach (var u in uploads) await u.Content.DisposeAsync();
            }
        return (conn, db, service, data);
    }

    [Fact]
    public async Task Seeded_formulas_match_the_coded_calculation_on_every_sample_week()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        var (conn, db, service, data) = await SampleDbAsync(folder);
        try
        {
            var formulas = new KpiFormulaService(db, service);
            var list = await formulas.ParityAsync(default);
            Assert.Equal(KpiCatalog.All.Length, list.Count);
            foreach (var k in list)
            {
                output.WriteLine($"{k.Definition.Code,-4} {k.Parity!.Matches}/{k.Parity.Weeks}" + string.Concat(k.Parity.Mismatches.Take(3)
                    .Select(m => $" · {m.Hospital} {m.Week}: formula {m.Formula} (n {m.FormulaBasis}) vs coded {m.Coded} (n {m.CodedBasis}) {m.Error}")));
            }
            Assert.All(list, k => Assert.True(k.Parity!.Weeks > 0 && k.Parity.Matches == k.Parity.Weeks, $"{k.Definition.Code}: {k.Parity.Matches} of {k.Parity.Weeks} weeks match"));

            // Every seeded formula and dataset checks clean.
            foreach (var k in list) Assert.Empty((await formulas.GetAsync(k.Definition.Code, default)).Problems);
            foreach (var d in await formulas.ListDatasetsAsync(default)) Assert.Empty((await formulas.GetDatasetAsync(d.Key, default)).Problems);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }

    [Fact]
    public async Task Switching_to_the_engine_calculates_the_dashboards_with_the_formulas()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        var (conn, db, service, data) = await SampleDbAsync(folder);
        try
        {
            var formulas = new KpiFormulaService(db, service);
            var weeks = await db.KpiWeeks.AsNoTracking().Where(w => !w.Imported).Select(w => w.Id).ToListAsync();
            async Task<Dictionary<Guid, List<KpiValue>>> Shown()
            {
                var shown = new Dictionary<Guid, List<KpiValue>>();
                foreach (var id in weeks) shown[id] = System.Text.Json.JsonSerializer.Deserialize<KpiWeekResult>(await service.ResultJsonAsync(id, default), KpiService.Json)!.Kpis;
                return shown;
            }
            var coded = await Shown();

            // The engine: the same figures (the formulas match), and the built-in ones are kept for the parity check.
            Assert.Equal("engine", (await formulas.SaveEngineConfigAsync(new EngineConfigEdit("engine"), "admin", default)).CalculationSource);
            var engine = await Shown();
            foreach (var id in weeks)
                foreach (var k in coded[id])
                {
                    var e = engine[id].Single(x => x.Code == k.Code);
                    Assert.True(k.Value is null ? e.Value is null : e.Value is not null && Math.Abs(e.Value.Value - k.Value.Value) < 1e-9, $"{k.Code}: {e.Value} vs {k.Value}");
                    Assert.Equal(k.Basis, e.Basis);
                    Assert.Equal(k.Status, e.Status);
                }
            Assert.All(await db.KpiWeeks.AsNoTracking().Where(w => !w.Imported).ToListAsync(), w => Assert.NotNull(w.CodedKpisJson));
            Assert.All((await formulas.ListAsync(default)).Where(k => k.Mode != "not-measured"), k => Assert.Equal("formula", k.Definition.Engine));

            // A parameter change moves the dashboards' C7 (on time with a 30-minute grace), not the built-in values.
            await formulas.SaveParametersAsync(new() { ["onTimeGraceMin"] = System.Text.Json.JsonDocument.Parse("30").RootElement }, "admin", default);
            var wider = await Shown();
            Assert.Contains(weeks, id => wider[id].Single(k => k.Code == "C7").Value > coded[id].Single(k => k.Code == "C7").Value);
            foreach (var id in weeks) Assert.Equal(coded[id].Single(k => k.Code == "C7").Value, (await service.CodedKpisAsync(id, default)).Single(k => k.Code == "C7").Value);
            Assert.Contains(await formulas.ParityAsync(default), k => k.Definition.Code == "C7" && k.Parity!.Matches < k.Parity.Weeks);

            // A setting changed without a recalculation (as on an upgrade): the start-up check brings the weeks in line.
            await db.KpiWeeks.ExecuteUpdateAsync(x => x.SetProperty(w => w.CodedKpisJson, (string?)null));
            await service.RecalculateOutdatedAsync(default);
            Assert.All(await db.KpiWeeks.AsNoTracking().Where(w => !w.Imported).ToListAsync(), w => Assert.NotNull(w.CodedKpisJson));

            // Back to the built-in code: the dashboards show the built-in values again.
            await formulas.SaveEngineConfigAsync(new EngineConfigEdit("code"), "admin", default);
            var back = await Shown();
            foreach (var id in weeks) Assert.Equal(coded[id].Select(k => k.Value), back[id].Select(k => k.Value));
            Assert.All(await db.KpiWeeks.AsNoTracking().ToListAsync(), w => Assert.Null(w.CodedKpisJson));
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }

    [Fact]
    public async Task Preview_of_a_draft_changes_the_formula_value_but_not_the_coded_one()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        var (conn, db, service, data) = await SampleDbAsync(folder);
        try
        {
            var formulas = new KpiFormulaService(db, service);
            var seeded = await formulas.PreviewAsync(new PreviewRequest("A5", null, null, null, null, "al-rayan", null, 4), default);
            Assert.Null(seeded.Error);
            Assert.True(seeded.Match);
            Assert.NotEmpty(seeded.Funnel);
            Assert.Equal(4, seeded.Series.Count);
            Assert.All(seeded.Series, p => Assert.True(p.Match));

            // A wider grace (parameter override) moves C7 up or keeps it; the coded value stays.
            var c7 = await formulas.PreviewAsync(new PreviewRequest("C7", null, null, null, null, "al-rayan", null, 1), default);
            var wide = await formulas.PreviewAsync(new PreviewRequest("C7", null, null, null,
                new() { ["onTimeGraceMin"] = System.Text.Json.JsonDocument.Parse("240").RootElement }, "al-rayan", null, 1), default);
            Assert.True(c7.Match);
            Assert.Equal(c7.Coded!.Value, wide.Coded!.Value);
            Assert.True(wide.Value >= c7.Value);
            output.WriteLine($"C7 {c7.Value} → {wide.Value} with a 240 min grace (coded {wide.Coded.Value})");

            // A broken expression comes back as a problem with its position, not an exception.
            var draft = (await formulas.GetAsync("A5", default)).Published!.Formula with { NumeratorExpr = "Reserved and NoSuchField" };
            var bad = await formulas.PreviewAsync(new PreviewRequest("A5", draft, null, null, null, "al-rayan", null, 1), default);
            Assert.Contains(bad.Problems, p => p.Message.Contains("NoSuchField") && p.Position == 13);

            // Draft → publish → version 2; restore v1 into a draft.
            var saved = await formulas.SaveDraftAsync("A5", draft with { NumeratorExpr = "Reserved" , Notes = "test" }, "tester", default);
            Assert.NotNull(saved.Draft);
            var published = await formulas.PublishAsync("A5", "tester", default);
            Assert.Equal(2, published.Published!.Version);
            var restored = await formulas.RestoreAsync("A5", 1, "tester", default);
            Assert.Equal(3, restored.Draft!.Version);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }

    /// <summary>
    /// The paths the samples do not take by themselves: weeks with no SSI report (cases from the admissions files, C14 entered on the
    /// week), OR capacity set (C13) and cases performed typed on the week (A6, D6). And the detail lines read the same as the coded ones.
    /// </summary>
    [Fact]
    public async Task Seeded_formulas_match_without_the_SSI_report_with_capacity_and_typed_entries()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        var (conn, db, service, data) = await SampleDbAsync(folder, ssi: false);
        try
        {
            await service.SaveHospitalAsync("al-rayan", null, 160, default);
            await service.SaveHospitalAsync("al-sahafa", null, 87.5, default);
            var weeks = await db.KpiWeeks.AsNoTracking().OrderBy(w => w.WeekStart).ToListAsync();
            await service.UpdateAsync("test", weeks[0].Id, null, 42, true, null, false, new KpiWeekEntries(95.5, 7), default);
            await service.UpdateAsync("test", weeks[1].Id, null, null, false, null, false, new KpiWeekEntries(80, null), default);
            await service.RecalculateAllAsync(default);

            var formulas = new KpiFormulaService(db, service);
            var list = await formulas.ParityAsync(default);
            foreach (var k in list)
                output.WriteLine($"{k.Definition.Code,-4} {k.Parity!.Matches}/{k.Parity.Weeks}" + string.Concat(k.Parity.Mismatches.Take(3)
                    .Select(m => $" · {m.Hospital} {m.Week}: formula {m.Formula} (n {m.FormulaBasis}) vs coded {m.Coded} (n {m.CodedBasis}) {m.Error}")));
            Assert.All(list, k => Assert.True(k.Parity!.Weeks > 0 && k.Parity.Matches == k.Parity.Weeks, $"{k.Definition.Code}: {k.Parity.Matches} of {k.Parity.Weeks} weeks match"));

            // The detail lines, on every week of every hospital.
            var differ = new List<string>();
            foreach (var w in weeks)
            {
                var slug = (await db.Hospitals.AsNoTracking().FirstAsync(h => h.Id == w.HospitalId)).Slug;
                foreach (var d in KpiCatalog.All)
                {
                    var p = await formulas.PreviewAsync(new PreviewRequest(d.Code, null, null, null, null, slug, w.Id, 1), default);
                    if ((p.Detail ?? "") != (p.Coded?.Detail ?? "")) differ.Add($"{slug} {w.WeekStart:yyyy-MM-dd} {d.Code}: '{p.Detail}' vs coded '{p.Coded?.Detail}'");
                }
            }
            foreach (var x in differ.Take(20)) output.WriteLine(x);
            Assert.Empty(differ);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }
}
