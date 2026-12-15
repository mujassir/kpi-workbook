using System.Text;
using System.Text.Json;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Tests;

/// <summary>KPIs created (or cloned) in the KPI Engine, and the dashboards' arranged KPI tiles.</summary>
public sealed class CustomKpiTests : IAsyncLifetime
{
    private SqliteConnection _conn = null!;
    private KpiDbContext _db = null!;
    private KpiService _kpi = null!;
    private KpiFormulaService _s = null!;
    private KpiDashboards _boards = null!;
    private DirectoryInfo _data = null!;

    public async Task InitializeAsync()
    {
        (_conn, _db, _data) = await OpenAsync();
        _kpi = new KpiService(_db, new DataPaths(_data.FullName));
        _s = new KpiFormulaService(_db, _kpi);
        _boards = new KpiDashboards(_db, _kpi);
    }

    private static async Task<(SqliteConnection, KpiDbContext, DirectoryInfo)> OpenAsync()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-custom");
        await new KpiService(db, new DataPaths(data.FullName)).SeedAsync(default);
        await KpiFormulaSeed.RunAsync(db);
        return (conn, db, data);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conn.DisposeAsync();
        _data.Delete(true);
    }

    private static string Samples()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KpiWorkbook.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "samples");
    }

    /// <summary>One sample week of Al Suwaidi, with its four files.</summary>
    private async Task<KpiWeekResult> AddWeekAsync()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var dir = Path.Combine(Samples(), "al-suwaidi", "week-08-14-nov");
        var kinds = new[] { KpiService.Admissions, KpiService.Approvals, KpiService.Cancellations, KpiService.Ssi };
        var uploads = Directory.GetFiles(dir).Order().Select((f, i) => new KpiUpload(kinds[i], Path.GetFileName(f), File.OpenRead(f))).ToList();
        try { return await _kpi.CreateAsync("test", "al-suwaidi", "Week 1", null, null, uploads, default); }
        finally { foreach (var u in uploads) await u.Content.DisposeAsync(); }
    }

    private static NewKpi Clone(string code, string from, bool targets = false) =>
        new(code, "A", "rate", new DefinitionEdit($"{from} copy", "%", "higher", "", "", false), from, targets);

    private async Task<KpiWeekResult> ResultAsync(Guid id) =>
        JsonSerializer.Deserialize<KpiWeekResult>(await _kpi.ResultJsonAsync(id, default), KpiService.Json)!;

    [Fact]
    public async Task A_cloned_kpi_starts_as_a_draft_copy_and_has_its_own_value_once_published()
    {
        var week = await AddWeekAsync();
        var a5 = week.Kpis.Single(k => k.Code == "A5");
        Assert.NotNull(a5.Value);

        var d = await _s.CreateAsync(Clone("a10", "A5"), "admin", default);
        Assert.Equal("A10", d.Definition.Code);
        Assert.True(d.Definition.Custom);
        Assert.Null(d.Published);
        Assert.NotNull(d.Draft);
        Assert.StartsWith("Cloned from A5", d.Draft!.Formula.Notes);
        Assert.Empty(d.Problems);

        // Not published yet: no value. The built-in KPIs keep the built-in code (the calculation source is "code").
        Assert.Null((await ResultAsync(week.Week.Id)).Kpis.FirstOrDefault(k => k.Code == "A10")?.Value);

        await _s.PublishAsync("A10", "admin", default);
        var r = await ResultAsync(week.Week.Id);
        var a10 = r.Kpis.Single(k => k.Code == "A10");
        Assert.Equal(a5.Value, a10.Value);
        Assert.Equal("A10", r.Kpis[^1].Code);
        Assert.Equal("A5 copy", a10.Name);
        Assert.Equal(a5.Value, r.Kpis.Single(k => k.Code == "A5").Value);

        // It is in the comparison, trends, group overview and the targets.
        Assert.Contains((await _kpi.ComparisonAsync(week.Week.Id, default)).Kpis, k => k.Code == "A10");
        Assert.Contains((await _kpi.TrendsAsync("al-suwaidi", default)).Kpis, k => k.Code == "A10");
        Assert.Equal(a5.Value, (await _kpi.GroupAsync(null, default)).Kpis.Single(k => k.Code == "A10").Total.Value);
        Assert.Contains((await _kpi.SettingsAsync(null, default)).Targets, t => t.Code == "A10");

        // The engine's list: created, calculated by its formula, left out of the parity check.
        var list = await _s.ParityAsync(default);
        var item = list.Single(k => k.Definition.Code == "A10");
        Assert.Equal("formula", item.Definition.Engine);
        Assert.Null(item.Parity);
        Assert.Contains(await _s.ChangesAsync(10, default), c => c.Kind == "kpi" && c.Subject == "A10");
    }

    [Fact]
    public async Task Cloning_copies_the_targets_only_when_asked()
    {
        var hospital = await _db.Hospitals.Select(h => h.Id).FirstAsync();
        _db.KpiTargets.Add(new KpiTarget { Id = Guid.NewGuid(), Code = "A2", HospitalId = hospital, Baseline = 0.2, Target = 0.1 });
        await _db.SaveChangesAsync();
        await _s.CreateAsync(Clone("A11", "A2"), "admin", default);
        await _s.CreateAsync(Clone("A12", "A2", targets: true), "admin", default);
        Assert.False(await _db.KpiTargets.AnyAsync(t => t.Code == "A11"));
        var source = await _db.KpiTargets.Where(t => t.Code == "A2").Select(t => new { t.HospitalId, t.Baseline, t.Target }).ToListAsync();
        var copied = await _db.KpiTargets.Where(t => t.Code == "A12").Select(t => new { t.HospitalId, t.Baseline, t.Target }).ToListAsync();
        Assert.Equal(2, copied.Count); // the group's and the hospital's
        Assert.Equal(source.OrderBy(t => t.HospitalId), copied.OrderBy(t => t.HospitalId));
    }

    [Theory]
    [InlineData("A2")]       // built in
    [InlineData("a2")]
    [InlineData("1A")]
    [InlineData("A-1")]
    [InlineData("")]
    [InlineData("ABCDEFGHIJKLM")]
    public async Task A_new_kpi_needs_a_free_well_formed_code(string code)
    {
        var e = await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(new NewKpi(code, "A", "rate", new DefinitionEdit("X", "%", "higher", "", "", false)), "admin", default));
        Assert.Equal(400, e.Status);
    }

    [Fact]
    public async Task A_new_kpi_checks_its_group_aggregation_and_definition_and_cannot_repeat_a_code()
    {
        var ok = new NewKpi("E1", "A", "mean", new DefinitionEdit("Mean thing", "days", "lower", "m", "s", true));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(ok with { Group = "Z" }, "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(ok with { Aggregation = "sum" }, "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(ok with { Definition = ok.Definition with { Unit = "kg" } }, "admin", default));
        var d = await _s.CreateAsync(ok, "admin", default);
        Assert.Equal(("mean", true, "rows"), (d.Definition.Aggregation, d.Definition.Rolling, d.Draft!.Formula.Mode));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(ok, "admin", default));
        // Built-in KPIs cannot be deleted.
        await Assert.ThrowsAsync<AppError>(() => _s.DeleteAsync("A2", "admin", default));
    }

    [Fact]
    public async Task Deleting_a_created_kpi_removes_it_everywhere()
    {
        var week = await AddWeekAsync();
        await _s.CreateAsync(Clone("A10", "A5", targets: true), "admin", default);
        await _s.PublishAsync("A10", "admin", default);
        _db.KpiTargets.Add(new KpiTarget { Id = Guid.NewGuid(), Code = "A10", Target = 0.5 });
        await _db.SaveChangesAsync();
        await _boards.SaveAsync("opd", new DashboardLayoutEdit(["A10", "A2"]), "admin", default);

        await _s.DeleteAsync("a10", "admin", default);
        _db.ChangeTracker.Clear();
        Assert.False(await _db.KpiDefinitions.AnyAsync(d => d.Code == "A10"));
        Assert.False(await _db.KpiFormulas.AnyAsync(f => f.Code == "A10"));
        Assert.False(await _db.KpiTargets.AnyAsync(t => t.Code == "A10"));
        Assert.Equal(["A2"], (await _boards.ListAsync(default)).Single(l => l.Section == "opd").Codes);
        Assert.DoesNotContain((await ResultAsync(week.Week.Id)).Kpis, k => k.Code == "A10");
        Assert.Contains(await _s.ChangesAsync(10, default), c => c.Kind == "kpi" && c.Summary.StartsWith("Deleted"));

        // The code is free again.
        var again = await _s.CreateAsync(Clone("A10", "A3"), "admin", default);
        Assert.Equal(1, again.Draft!.Version);
    }

    [Fact]
    public async Task Dashboard_layouts_take_known_kpis_once_and_reset_to_the_default()
    {
        await _s.CreateAsync(Clone("A10", "A5"), "admin", default);
        var l = await _boards.SaveAsync("opd", new DashboardLayoutEdit(["a10", "A2", "C1"]), "admin", default);
        Assert.Equal(["A10", "A2", "C1"], l.Codes);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppError>(() => _boards.SaveAsync("opd", new DashboardLayoutEdit(["A2", "A2"]), "admin", default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppError>(() => _boards.SaveAsync("opd", new DashboardLayoutEdit(["ZZ9"]), "admin", default))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppError>(() => _boards.SaveAsync("nowhere", new DashboardLayoutEdit([]), "admin", default))).Status);
        await _boards.SaveAsync("quality", new DashboardLayoutEdit([]), "admin", default);
        Assert.Equal(["opd", "quality"], (await _boards.ListAsync(default)).Select(x => x.Section));
        await _boards.ResetAsync("opd", default);
        Assert.Equal(["quality"], (await _boards.ListAsync(default)).Select(x => x.Section));
    }

    [Fact]
    public async Task The_setup_file_carries_created_kpis_and_dashboard_layouts_to_another_app()
    {
        await _s.CreateAsync(Clone("A10", "A5"), "admin", default);
        await _s.PublishAsync("A10", "admin", default);
        await _boards.SaveAsync("overview", new DashboardLayoutEdit(["A10", "A2"]), "admin", default);
        var file = await _s.ExportAsync("admin", default);
        var k = file.Kpis.Single(x => x.Code == "A10");
        Assert.True(k.Custom);
        Assert.Equal(("A", "rate"), (k.Group, k.Aggregation));
        Assert.Equal(["A10", "A2"], file.Dashboards!["overview"]);

        var (conn, db, data) = await OpenAsync();
        try
        {
            var other = new KpiFormulaService(db, new KpiService(db, new DataPaths(data.FullName)));
            var json = JsonSerializer.SerializeToElement(file, KpiService.Json);
            var plan = await other.ImportAsync(json, "setup.json", apply: false, "admin", default);
            Assert.Contains(plan.Changes, c => c.Kind == "kpi" && c.Subject == "A10");
            Assert.Contains(plan.Changes, c => c.Kind == "formula" && c.Subject == "A10");
            Assert.Contains(plan.Changes, c => c.Kind == "dashboard" && c.Subject == "overview");
            var r = await other.ImportAsync(json, "setup.json", apply: true, "admin", default);
            Assert.True(r.Applied);
            var d = await other.GetAsync("A10", default);
            Assert.True(d.Definition.Custom);
            Assert.NotNull(d.Published);
            Assert.Equal(["A10", "A2"], KpiDashboards.Codes(await db.KpiDashboardLayouts.SingleAsync(x => x.Section == "overview")));
            // Importing the same file again changes nothing.
            Assert.Empty((await other.ImportAsync(json, "setup.json", apply: false, "admin", default)).Changes);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }

    [Fact]
    public async Task The_groups_start_as_the_four_built_in_ones_and_can_be_renamed_and_ordered()
    {
        var groups = await _s.GroupsAsync(default);
        Assert.Equal(["A", "C", "D", "B"], groups.Select(g => g.Key));
        Assert.All(groups, g => Assert.True(g.BuiltIn));
        Assert.Contains("A2", groups[0].Kpis);

        await _s.SaveGroupAsync("a", new KpiGroupEdit("  Access KPIs "), "admin", default);
        Assert.Equal("Access KPIs", (await KpiFormulaService.GroupNamesAsync(_db, default))["A"]);
        await Assert.ThrowsAsync<AppError>(() => _s.SaveGroupAsync("C", new KpiGroupEdit("access kpis"), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.SaveGroupAsync("C", new KpiGroupEdit(" "), "admin", default));

        var ordered = await _s.OrderGroupsAsync(new KpiGroupOrder(["B", "a", "C", "D"]), "admin", default);
        Assert.Equal(["B", "A", "C", "D"], ordered.Select(g => g.Key));
        await Assert.ThrowsAsync<AppError>(() => _s.OrderGroupsAsync(new KpiGroupOrder(["B", "A", "C"]), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.OrderGroupsAsync(new KpiGroupOrder(["B", "A", "C", "C"]), "admin", default));
        Assert.Contains(await _s.ChangesAsync(50, default), c => c.Kind == "group" && c.Summary.Contains("Access KPIs"));
    }

    [Fact]
    public async Task An_added_group_takes_new_kpis_and_is_deleted_only_when_empty()
    {
        await Assert.ThrowsAsync<AppError>(() => _s.CreateGroupAsync(new NewKpiGroup("1X", "Bad key"), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateGroupAsync(new NewKpiGroup("A", "Taken"), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.CreateGroupAsync(new NewKpiGroup("E", "data quality"), "admin", default));
        var e = await _s.CreateGroupAsync(new NewKpiGroup("e", "Theatre flow"), "admin", default);
        Assert.Equal(("E", false), (e.Key, e.BuiltIn));
        Assert.Equal("E", (await _s.GroupsAsync(default)).Last().Key);
        await Assert.ThrowsAsync<AppError>(() => _s.DeleteGroupAsync("A", "admin", default));

        // A new KPI in it, and a created KPI moved to it; a built-in KPI cannot move.
        await _s.CreateAsync(new NewKpi("E1", "E", "count", new DefinitionEdit("Flow", "count", "none", "", "", false)), "admin", default);
        await _s.CreateAsync(Clone("A10", "A5"), "admin", default);
        await _s.SaveDefinitionAsync("A10", new DefinitionEdit("A5 copy", "%", "higher", "", "", false, "e"), "admin", default);
        Assert.Equal("E", (await _s.GetAsync("A10", default)).Definition.Group);
        await Assert.ThrowsAsync<AppError>(() => _s.SaveDefinitionAsync("A2", new DefinitionEdit("x", "%", "lower", "", "", false, "E"), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _s.SaveDefinitionAsync("A10", new DefinitionEdit("x", "%", "lower", "", "", false, "Z"), "admin", default));
        Assert.Equal(["A10", "E1"], (await _s.GroupsAsync(default)).Single(g => g.Key == "E").Kpis.Order());
        await Assert.ThrowsAsync<AppError>(() => _s.CreateAsync(new NewKpi("Z1", "Z", "count", new DefinitionEdit("x", "count", "none", "", "", false)), "admin", default));

        await Assert.ThrowsAsync<AppError>(() => _s.DeleteGroupAsync("E", "admin", default));
        await _s.DeleteAsync("E1", "admin", default);
        await _s.DeleteAsync("A10", "admin", default);
        await _s.DeleteGroupAsync("E", "admin", default);
        Assert.DoesNotContain(await _s.GroupsAsync(default), g => g.Key == "E");
    }

    [Fact]
    public async Task The_setup_file_carries_the_groups_and_their_names()
    {
        await _s.CreateGroupAsync(new NewKpiGroup("E", "Theatre flow"), "admin", default);
        await _s.SaveGroupAsync("B", new KpiGroupEdit("Data checks"), "admin", default);
        await _s.CreateAsync(new NewKpi("E1", "E", "count", new DefinitionEdit("Flow", "count", "none", "", "", false)), "admin", default);
        var file = await _s.ExportAsync("admin", default);
        Assert.Contains(file.Groups!, g => g is { Key: "E", Name: "Theatre flow" });

        var (conn, db, data) = await OpenAsync();
        try
        {
            var other = new KpiFormulaService(db, new KpiService(db, new DataPaths(data.FullName)));
            var json = JsonSerializer.SerializeToElement(file, KpiService.Json);
            var plan = await other.ImportAsync(json, "setup.json", apply: false, "admin", default);
            Assert.Contains(plan.Changes, c => c.Kind == "group" && c.Subject == "E");
            Assert.Contains(plan.Changes, c => c.Kind == "group" && c.Subject == "B" && c.Summary.Contains("Data checks"));
            await other.ImportAsync(json, "setup.json", apply: true, "admin", default);
            var names = await KpiFormulaService.GroupNamesAsync(db, default);
            Assert.Equal(("Theatre flow", "Data checks"), (names["E"], names["B"]));
            Assert.Equal("E", (await other.GetAsync("E1", default)).Definition.Group);
            Assert.Empty((await other.ImportAsync(json, "setup.json", apply: false, "admin", default)).Changes);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
            data.Delete(true);
        }
    }
}
