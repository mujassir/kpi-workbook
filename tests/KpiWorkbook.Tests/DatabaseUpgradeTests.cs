using KpiWorkbook.Api;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace KpiWorkbook.Tests;

/// <summary>
/// A kpi.db made by an earlier version (OldDatabases/*.sql: the database each version made on its first start, users left out) is
/// brought up to date by the app's start: the same tables, columns, types, keys and indexes as a new database, and the same seed data
/// (KPI definitions, formulas, datasets, parameters, groups, the dashboards...).
/// </summary>
public sealed class DatabaseUpgradeTests
{
    /// <summary>Columns of tables the app no longer reads: nullable, left in place by the upgrade, harmless.</summary>
    private static readonly HashSet<string> Leftovers = ["Hospitals.OrRooms", "Hospitals.SessionStart", "Hospitals.SessionEnd", "Hospitals.WorkingDays"];

    /// <summary>Tables of seed data: an upgraded database has as many rows as a new one.</summary>
    private static readonly string[] SeedTables =
    [
        "Hospitals", "KpiDefinitions", "KpiFormulas", "KpiDatasets", "KpiDatasetSteps", "KpiParameters", "KpiFields", "KpiGroups",
        "KpiDashboardPages", "KpiCategories", "KpiCancellationRules", "KpiRejectionRules", "KpiClinics", "KpiTargets", "KpiEngineSettings",
    ];

    public static TheoryData<string> Versions()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "OldDatabases"), "*.sql").Order()) data.Add(Path.GetFileNameWithoutExtension(f));
        return data;
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task A_database_of_an_earlier_version_starts_up_like_a_new_one(string version)
    {
        await using var fresh = await StartAsync(null);
        await using var old = await StartAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "OldDatabases", version + ".sql")));

        var want = await SchemaAsync(fresh.Conn);
        var have = await SchemaAsync(old.Conn);
        Assert.Equal(want.Keys.Order(), have.Keys.Order());
        foreach (var (table, (cols, indexes)) in want)
        {
            var (hc, hi) = have[table];
            Assert.Equal(cols, hc.Where(c => !Leftovers.Contains($"{table}.{c.Split(' ')[0]}")).ToHashSet());
            Assert.Equal(indexes, hi);
        }
        foreach (var t in SeedTables) Assert.True(await CountAsync(fresh.Conn, t) == await CountAsync(old.Conn, t), $"{t}: rows differ from a new database");

        // The dashboards and the Trends page work on it.
        var pages = await old.Boards.ListPagesAsync(default);
        Assert.Equal((await fresh.Boards.ListPagesAsync(default)).Select(p => p.Key), pages.Select(p => p.Key));
        Assert.All(pages, p => Assert.NotEmpty(p.Layout.Sections.Concat<object>(p.Layout.Lists)));
        Assert.Null((await new KpiTrendsLayout(old.Db, old.Kpi).GetAsync(default)).Layout); // the built-in Trends page
        var exported = await old.Boards.ExportAsync("admin", default);
        Assert.Empty((await old.Boards.ImportAsync(System.Text.Json.JsonSerializer.SerializeToElement(exported, KpiService.Json), "x.json", false, "admin", default)).Changes);
        Assert.NotNull(await old.Db.Users.SingleOrDefaultAsync(u => u.UserName == "admin"));

        // A second start changes nothing.
        await DatabaseStartup.RunAsync(old.Db, old.Users, old.Kpi);
        Assert.Equal(have.Keys.Order(), (await SchemaAsync(old.Conn)).Keys.Order());
        foreach (var t in SeedTables) Assert.True(await CountAsync(fresh.Conn, t) == await CountAsync(old.Conn, t), $"{t}: rows differ after a second start");
    }

    [Fact]
    public async Task Rules_seeded_before_the_OR_Data_tab_get_its_four_phrases_once()
    {
        await using var old = await StartAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "OldDatabases", "96189b1.sql")));
        var phrases = await old.Db.KpiCancellationRules.Select(r => r.Phrase).ToListAsync();
        Assert.Contains("SICK", phrases);
        Assert.Contains("RESCHEDULE", phrases);
        // Deleted by an admin: not added again.
        await old.Db.KpiCancellationRules.Where(r => r.Phrase == "SICK").ExecuteDeleteAsync();
        await DatabaseStartup.RunAsync(old.Db, old.Users, old.Kpi);
        Assert.DoesNotContain("SICK", await old.Db.KpiCancellationRules.Select(r => r.Phrase).ToListAsync());
    }

    private sealed class App(SqliteConnection conn, KpiDbContext db, KpiService kpi, UserService users, DirectoryInfo data) : IAsyncDisposable
    {
        public SqliteConnection Conn => conn;
        public KpiDbContext Db => db;
        public KpiService Kpi => kpi;
        public UserService Users => users;
        public KpiDashboards Boards { get; } = new(db, kpi);
        public async ValueTask DisposeAsync() { await db.DisposeAsync(); await conn.DisposeAsync(); data.Delete(true); }
    }

    /// <summary>A database (new, or made from an old version's SQL) after the app's start.</summary>
    private static async Task<App> StartAsync(string? sql)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        if (sql is not null)
        {
            await using var cmd = conn.CreateCommand();
            // The dump lists tables by name, so a row can come before the table its foreign key points to.
            cmd.CommandText = "PRAGMA foreign_keys = OFF;";
            await cmd.ExecuteNonQueryAsync();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync();
            cmd.CommandText = "PRAGMA foreign_keys = ON;";
            await cmd.ExecuteNonQueryAsync();
        }
        var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        var data = Directory.CreateTempSubdirectory("kpi-upgrade");
        var kpi = new KpiService(db, new DataPaths(data.FullName));
        var users = new UserService(db, new ConfigurationBuilder().Build());
        await DatabaseStartup.RunAsync(db, users, kpi);
        return new App(conn, db, kpi, users, data);
    }

    /// <summary>Each table's columns ("name TYPE notnull pk") and indexes ("name unique cols").</summary>
    private static async Task<Dictionary<string, (HashSet<string> Columns, HashSet<string> Indexes)>> SchemaAsync(SqliteConnection conn)
    {
        var tables = await ListAsync(conn, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", r => r.GetString(0));
        var result = new Dictionary<string, (HashSet<string>, HashSet<string>)>();
        foreach (var t in tables)
        {
            var cols = await ListAsync(conn, $"PRAGMA table_info(\"{t}\")", r => $"{r.GetString(1)} {r.GetString(2).ToUpperInvariant()} {r.GetInt32(3)} {r.GetInt32(5)}");
            var indexes = new HashSet<string>();
            foreach (var (name, unique) in await ListAsync(conn, $"PRAGMA index_list(\"{t}\")", r => (r.GetString(1), r.GetInt32(2))))
            {
                if (name.StartsWith("sqlite_autoindex", StringComparison.Ordinal)) continue;
                var on = await ListAsync(conn, $"PRAGMA index_info(\"{name}\")", r => r.GetString(2));
                indexes.Add($"{name} {unique} {string.Join(",", on)}");
            }
            result[t] = (cols.ToHashSet(), indexes);
        }
        return result;
    }

    private static async Task<long> CountAsync(SqliteConnection conn, string table) =>
        (await ListAsync(conn, $"SELECT count(*) FROM \"{table}\"", r => r.GetInt64(0)))[0];

    private static async Task<List<T>> ListAsync<T>(SqliteConnection conn, string sql, Func<SqliteDataReader, T> read)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await r.ReadAsync()) list.Add(read(r));
        return list;
    }
}
