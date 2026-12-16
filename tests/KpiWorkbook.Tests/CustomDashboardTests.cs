using System.Text.Json;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Tests;

/// <summary>The custom dashboards: seeded once as copies of the app's pages, then added, laid out, retired and deleted by group admins.</summary>
public sealed class CustomDashboardTests : IAsyncLifetime
{
    private SqliteConnection _conn = null!;
    private KpiDbContext _db = null!;
    private KpiDashboards _boards = null!;
    private KpiFormulaService _s = null!;
    private DirectoryInfo _data = null!;

    public async Task InitializeAsync()
    {
        (_conn, _db, _data) = await OpenAsync(arrange: true);
        var kpi = new KpiService(_db, new DataPaths(_data.FullName));
        _boards = new KpiDashboards(_db, kpi);
        _s = new KpiFormulaService(_db, kpi);
    }

    /// <summary>A new app; with arrange, the Overview tiles were arranged before the custom dashboards came.</summary>
    private static async Task<(SqliteConnection, KpiDbContext, DirectoryInfo)> OpenAsync(bool arrange)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-pages");
        await new KpiService(db, new DataPaths(data.FullName)).SeedAsync(default);
        await KpiFormulaSeed.RunAsync(db);
        if (arrange)
        {
            db.KpiDashboardLayouts.Add(new KpiDashboardLayout { Section = "overview", CodesJson = """["A5","A2"]""", UpdatedBy = "admin", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await KpiDashboards.SeedPagesAsync(db, default);
        return (conn, db, data);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conn.DisposeAsync();
        _data.Delete(true);
    }

    [Fact]
    public async Task The_seed_copies_the_apps_pages_once_with_their_arranged_tiles()
    {
        var pages = await _boards.ListPagesAsync(default);
        Assert.Equal(["overview", "opd", "er", "booking", "intra-op", "supporting", "cancellations", "rejections", "above-target"], pages.Select(p => p.Key));
        Assert.All(pages, p => Assert.True(p.Seeded));
        var overview = pages[0];
        Assert.Equal(["A5", "A2"], overview.Layout.Sections.Single().Codes);
        Assert.Equal("Headline KPIs", overview.Layout.Sections[0].Title);
        Assert.Equal(["compare"], overview.Layout.Lists.Select(l => l.Key));
        var supporting = pages.Single(p => p.Key == "supporting");
        Assert.Equal(["Supporting KPIs", "Data quality"], supporting.Layout.Sections.Select(s => s.Title));
        Assert.All(supporting.Layout.Sections, s => Assert.NotEmpty(s.Codes));
        // The app's own page keeps its arranged tiles.
        Assert.Single(await _boards.ListAsync(default));

        // A deleted seeded page does not come back on the next start.
        await _boards.DeletePageAsync("er", "admin", default);
        await KpiDashboards.SeedPagesAsync(_db, default);
        Assert.DoesNotContain(await _boards.ListPagesAsync(default), p => p.Key == "er");
    }

    [Fact]
    public async Task A_group_admin_adds_lays_out_retires_and_deletes_a_page()
    {
        var p = await _boards.AddPageAsync(new DashboardPageEdit("theatre", "Theatre", "Theatre week", "Rooms and cases.", "periods"), "admin", default);
        Assert.Equal(("active", false, 10), (p.Status, p.Seeded, p.SortOrder));
        Assert.Single(p.Layout.Sections);
        await Assert.ThrowsAsync<AppError>(() => _boards.AddPageAsync(new DashboardPageEdit("theatre", "Again", "Again", null, null), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _boards.AddPageAsync(new DashboardPageEdit("Bad Key", "X", "X", null, null), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _boards.AddPageAsync(new DashboardPageEdit("trends", "X", "X", null, null), "admin", default));

        p = await _boards.SaveLayoutAsync("theatre", new DashboardPageLayoutEdit("Theatre this week",
            [new("Volume", ["C1"]), new("", ["C2", "c3"])], [new("rooms", "Rooms", "full"), new("reasons", null, "half")]), "admin", default);
        Assert.Equal(("Theatre this week", "Rooms and cases."), (p.Title, p.Purpose));
        p = await _boards.SaveLayoutAsync("theatre", new DashboardPageLayoutEdit("Theatre this week",
            [new("Volume", ["C1"]), new("", ["C2", "c3"])], [new("rooms", "Rooms", "full"), new("reasons", null, "half")], "  Every room, every case. "), "admin", default);
        Assert.Equal("Every room, every case.", p.Purpose);
        await Assert.ThrowsAsync<AppError>(() => _boards.SaveLayoutAsync("theatre", new DashboardPageLayoutEdit("T", [], [], new string('x', 301)), "admin", default));
        Assert.Equal(["C2", "C3"], p.Layout.Sections[1].Codes);
        Assert.Equal(("rooms", "Rooms", "full"), (p.Layout.Lists[0].Key, p.Layout.Lists[0].Title, p.Layout.Lists[0].Width));
        await Assert.ThrowsAsync<AppError>(() => _boards.SaveLayoutAsync("theatre", new DashboardPageLayoutEdit("T", [new("", ["C1"]), new("", ["C1"])], []), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => _boards.SaveLayoutAsync("theatre", new DashboardPageLayoutEdit("T", [], [new("nope", null, "half")]), "admin", default));

        Assert.Equal("retired", (await _boards.SetStatusAsync("theatre", true, "admin", default)).Status);
        Assert.Equal("active", (await _boards.SetStatusAsync("theatre", false, "admin", default)).Status);
        var order = (await _boards.ListPagesAsync(default)).Select(x => x.Key).Reverse().ToList();
        Assert.Equal("theatre", (await _boards.OrderAsync(new DashboardPageOrder(order), "admin", default))[0].Key);
        var copy = await _boards.ClonePageAsync("theatre", new DashboardPageEdit("theatre-2", "Theatre 2", "Theatre copy", null, null), "admin", default);
        Assert.Equal(("periods", "Every room, every case.", false), (copy.Icon, copy.Purpose, copy.Seeded));
        Assert.Equal(["C2", "C3"], copy.Layout.Sections[1].Codes);
        await _boards.DeletePageAsync("theatre", "admin", default);
        Assert.DoesNotContain(await _boards.ListPagesAsync(default), x => x.Key == "theatre");

        var log = await _s.ChangesAsync(50, default);
        Assert.Contains(log, c => c.Kind == "page" && c.Subject == "theatre" && c.Summary.StartsWith("Saved the page layout") && c.Details.Count == 4);
        Assert.Contains(log, c => c.Kind == "page" && c.Summary.StartsWith("Deleted the dashboard"));
        Assert.Contains(log, c => c.Kind == "page" && c.Subject == "theatre-2" && c.Summary.StartsWith("Cloned Theatre"));
    }

    [Fact]
    public async Task Default_widgets_brings_back_the_seeded_page()
    {
        await _boards.SaveLayoutAsync("intra-op", new DashboardPageLayoutEdit("Theatre", [new("Mine", ["C1"])], [new("clinicCases", null, "half"), new("rooms", null, "half")]), "admin", default);
        var p = await _boards.ResetLayoutAsync("intra-op", "admin", default);
        Assert.Equal("Intra-op", p.Title);
        Assert.Equal(["rooms", "clinicCases"], p.Layout.Lists.Select(l => l.Key));
        Assert.True(p.Layout.Sections.Single().Codes.Count > 5);
    }

    [Fact]
    public async Task The_setup_file_carries_the_custom_dashboards()
    {
        await _boards.AddPageAsync(new DashboardPageEdit("theatre", "Theatre", "Theatre", null, "periods"), "admin", default);
        await _boards.SaveLayoutAsync("overview", new DashboardPageLayoutEdit("Home", [new("Top", ["A2"])], [new("reasons", null, "full")]), "admin", default);
        await _boards.SetStatusAsync("booking", true, "admin", default);
        var file = await _s.ExportAsync("admin", default);
        Assert.Equal(10, file.Pages!.Count);

        var (conn, db, data) = await OpenAsync(arrange: false);
        try
        {
            var other = new KpiFormulaService(db, new KpiService(db, new DataPaths(data.FullName)));
            var json = JsonSerializer.SerializeToElement(file, KpiService.Json);
            var plan = await other.ImportAsync(json, "setup.json", apply: false, "admin", default);
            Assert.Equal(["booking", "overview", "theatre"], plan.Changes.Where(c => c.Kind == "page").Select(c => c.Subject).Order());
            await other.ImportAsync(json, "setup.json", apply: true, "admin", default);
            var pages = await new KpiDashboards(db, new KpiService(db, new DataPaths(data.FullName))).ListPagesAsync(default);
            Assert.Equal("Home", pages.Single(p => p.Key == "overview").Title);
            Assert.Equal("retired", pages.Single(p => p.Key == "booking").Status);
            Assert.Contains(pages, p => p.Key == "theatre");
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
    public async Task A_group_admin_lays_out_the_trends_page()
    {
        var kpi = new KpiService(_db, new DataPaths(_data.FullName));
        var trends = new KpiTrendsLayout(_db, kpi);
        Assert.Null((await trends.GetAsync(default)).Layout);
        var saved = await trends.SaveAsync(new TrendsLayout(" Weekly trends ", [new("Theatre", [new("C1", "full"), new("c2", "half")]), new("Booking", [new("A6", "x")])]), "admin", default);
        Assert.Equal("Weekly trends", saved.Layout!.Title);
        Assert.Equal(["C1", "C2"], saved.Layout.Tabs[0].Charts.Select(c => c.Code));
        Assert.Equal("half", saved.Layout.Tabs[1].Charts[0].Width);
        await Assert.ThrowsAsync<AppError>(() => trends.SaveAsync(new TrendsLayout(null, [new("", [])]), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => trends.SaveAsync(new TrendsLayout(null, [new("A", []), new("a", [])]), "admin", default));
        await Assert.ThrowsAsync<AppError>(() => trends.SaveAsync(new TrendsLayout(null, [new("A", [new("ZZ9", "half")])]), "admin", default));
        Assert.Equal("Weekly trends", (await trends.GetAsync(default)).Layout!.Title);

        var file = await _s.ExportAsync("admin", default);
        Assert.Equal("Weekly trends", file.Trends!.Title);
        await trends.ResetAsync("admin", default);
        Assert.Null((await trends.GetAsync(default)).Layout);
        var log = await _s.ChangesAsync(20, default);
        Assert.Contains(log, c => c.Kind == "trends" && c.Summary.StartsWith("Saved the Trends page"));
        Assert.Contains(log, c => c.Kind == "trends" && c.Summary == "Back to the default Trends page");

        // The exported layout comes back with an import.
        var json = JsonSerializer.SerializeToElement(file, KpiService.Json);
        Assert.Contains((await _s.ImportAsync(json, "setup.json", apply: true, "admin", default)).Changes, c => c.Kind == "trends");
        Assert.Equal(2, (await trends.GetAsync(default)).Layout!.Tabs.Count);
    }

    // ── Export and import as JSON (Settings → Dashboards) ──

    private static JsonElement ToJson(object o) => JsonSerializer.SerializeToElement(o, KpiService.Json);

    [Fact]
    public async Task Exported_dashboards_import_back_with_nothing_to_change()
    {
        var file = await _boards.ExportAsync("admin", default);
        Assert.Equal(KpiDashboards.FileApp, file.App);
        Assert.Equal((await _boards.ListPagesAsync(default)).Select(p => p.Key), file.Pages.Select(p => p.Key));
        var r = await _boards.ImportAsync(ToJson(file), "same.json", apply: true, "admin", default);
        Assert.Empty(r.Changes);
        Assert.False(r.Applied);
    }

    [Fact]
    public async Task An_import_adds_new_dashboards_updates_others_and_deletes_none()
    {
        var file = await _boards.ExportAsync("admin", default);
        var pages = file.Pages.Skip(1).ToList();
        pages[0] = pages[0] with { Label = "OPD (renamed)" };
        pages.Add(pages[0] with { Key = "new-one", Label = "New one", Seeded = false,
            Layout = new([new DashboardSection("S", ["A2", "ZZ9"])], [new DashboardList("nope", null, "half")]) });
        var edited = file with { Pages = pages };

        var preview = await _boards.ImportAsync(ToJson(edited), "f.json", apply: false, "admin", default);
        Assert.Equal(["opd", "new-one"], preview.Changes.Select(c => c.Subject));
        Assert.Contains(preview.Warnings, w => w.Contains("ZZ9"));
        Assert.Contains(preview.Warnings, w => w.Contains("nope"));
        Assert.Null((await _boards.ListPagesAsync(default)).FirstOrDefault(p => p.Key == "new-one"));

        var applied = await _boards.ImportAsync(ToJson(edited), "f.json", apply: true, "admin", default);
        Assert.True(applied.Applied);
        var after = await _boards.ListPagesAsync(default);
        Assert.Equal("OPD (renamed)", after.Single(p => p.Key == "opd").Label);
        Assert.Equal("new-one", after[^1].Key);
        Assert.Equal(["A2"], after[^1].Layout.Sections[0].Codes);
        Assert.Contains(after, p => p.Key == "overview"); // not in the file, not deleted
    }

    [Fact]
    public async Task An_engine_setup_file_imports_its_dashboards()
    {
        var setup = await _s.ExportAsync("admin", default);
        var r = await _boards.ImportAsync(ToJson(setup), "engine.json", apply: false, "admin", default);
        Assert.Empty(r.Changes);
    }

    [Theory]
    [InlineData("""{"app":"kpi-dashboards","format":1,"exportedAt":"2026-01-01T00:00:00Z","exportedBy":"a","pages":[],"extra":1}""", "'extra'")]
    [InlineData("""{"app":"kpi-dashboards","format":"1","exportedAt":"2026-01-01T00:00:00Z","exportedBy":"a","pages":[]}""", "format")]
    [InlineData("""{"app":"kpi-dashboards","format":1,"exportedAt":"2026-01-01T00:00:00Z","exportedBy":"a","pages":[{"key":"x1","label":"X","title":"X","purpose":"","icon":"list","status":"active","seeded":false,"layout":{"sections":[{"title":"","codes":[3]}],"lists":[]}}]}""", "pages[0].layout.sections[0].codes[0]")]
    [InlineData("""{"app":"kpi-dashboards","format":1,"exportedAt":"2026-01-01T00:00:00Z","exportedBy":"a","pages":[{"key":"x1","title":"X","purpose":"","icon":"list","status":"active","seeded":false,"layout":{"sections":[],"lists":[]}}]}""", "pages[0].label")]
    [InlineData("""{"app":"something","format":1}""", "not a dashboards file")]
    public async Task A_file_that_does_not_check_out_changes_nothing(string json, string named)
    {
        var e = await Assert.ThrowsAsync<AppError>(() => _boards.ImportAsync(JsonDocument.Parse(json).RootElement, "bad.json", true, "admin", default));
        Assert.Contains(named, e.Message);
    }
}
