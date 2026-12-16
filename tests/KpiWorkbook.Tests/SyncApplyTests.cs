using System.Text;
using System.Text.Json;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using KpiWorkbook.SyncData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace KpiWorkbook.Tests;

/// <summary>
/// HIS sync → KPI weeks. Each sample week's files are turned into what the HIS procedures return (one result set per
/// sheet, its header row as the column names, none for SSI), sent through the snapshot codec, and applied: the synced
/// week must give the same rows and KPIs as the same files uploaded. Also the apply rules: uploaded weeks are locked,
/// unchanged snapshots are skipped, a switched week is replaced.
/// </summary>
public sealed class SyncApplyTests(ITestOutputHelper output)
{
    private static string? SamplesFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KpiWorkbook.sln"))) dir = dir.Parent;
        var folder = dir is null ? null : Path.Combine(dir.FullName, "samples");
        return folder is not null && Directory.Exists(folder) ? folder : null;
    }

    private static readonly string[] Kinds = [KpiService.Admissions, KpiService.Approvals, KpiService.Cancellations, KpiService.Ssi];

    private sealed class Env : IAsyncDisposable
    {
        public required SqliteConnection Conn { get; init; }
        public required KpiDbContext Db { get; init; }
        public required KpiService Service { get; init; }
        public required DirectoryInfo Data { get; init; }

        public static async Task<Env> CreateAsync()
        {
            var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
            await db.Database.EnsureCreatedAsync();
            await SchemaUpgrade.RunAsync(db);
            var data = Directory.CreateTempSubdirectory("kpi-sync");
            var service = new KpiService(db, new DataPaths(data.FullName));
            await service.SeedAsync(default);
            return new Env { Conn = conn, Db = db, Service = service, Data = data };
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Conn.DisposeAsync();
            Data.Delete(true);
        }
    }

    private static string Cell(object? v) => KpiFileReader.Text(v)?.Trim() ?? "";

    /// <summary>The header row of a sheet for a report, or -1.</summary>
    private static int HeaderRow(string kind, KpiSheet s) => s.Rows.FindIndex(r =>
    {
        var cells = r.Select(Cell).ToList();
        return kind switch
        {
            KpiService.Admissions => cells.Contains("AdmissionRequestNo", StringComparer.OrdinalIgnoreCase),
            KpiService.Approvals => cells.Contains("ApprovalStatus", StringComparer.OrdinalIgnoreCase) || cells.Contains("Category", StringComparer.OrdinalIgnoreCase),
            KpiService.Cancellations => cells.Count > 0 && (string.Equals(cells[0], "DATE", StringComparison.OrdinalIgnoreCase) || cells.Any(c => c.Contains("FILE NUMBER", StringComparison.OrdinalIgnoreCase))),
            _ => false,
        };
    });

    /// <summary>What a HIS procedure returning the same output as the export gives for this file's sheets.</summary>
    internal static List<SyncResultSet> AsResultSets(string kind, List<KpiSheet> sheets)
    {
        static SyncResultSet Set(string[] header, IEnumerable<object?[]> rows)
        {
            var list = rows.ToList();
            var width = Math.Max(header.Length, list.Count == 0 ? 0 : list.Max(r => r.Length));
            var cols = Enumerable.Range(0, width).Select(i => i < header.Length && header[i].Length > 0 ? header[i] : $"Column{i + 1}").ToArray();
            // Duplicate column names would be one column to a SQL result set: number the repeats.
            for (var i = 0; i < cols.Length; i++)
                if (Array.FindIndex(cols, c => string.Equals(c, cols[i], StringComparison.OrdinalIgnoreCase)) < i) cols[i] += $" ({i + 1})";
            return new SyncResultSet(cols, list.Select(r => Enumerable.Range(0, width).Select(i => i < r.Length ? SyncResultSets.Normalize(r[i]) : null).ToArray()).ToList());
        }
        if (kind == KpiService.Ssi)
        {
            // The procedure returns the cases only: no title or total rows (rows without a surgery date in column B).
            var sheet = sheets.OrderByDescending(s => s.Rows.Count).First();
            return [Set([], sheet.Rows.Where(r => r.Length > 1 && r[1] is DateTime))];
        }
        var sets = new List<(int Order, SyncResultSet Set)>();
        foreach (var s in sheets)
        {
            var h = HeaderRow(kind, s);
            if (h < 0) continue;
            var header = s.Rows[h].Select(Cell).ToArray();
            var order = kind == KpiService.Approvals && header.Contains("ApprovalStatus", StringComparer.OrdinalIgnoreCase) ? 0 : 1;
            sets.Add((order, Set(header, s.Rows.Skip(h + 1))));
        }
        return sets.OrderBy(x => x.Order).Select(x => x.Set).ToList();
    }

    /// <summary>A sample week as the sync would store it: each report's result sets through the snapshot codec, and the week's hash.</summary>
    private static SyncedWeek Synced(string weekDir, DateTime weekStart, Func<string, List<SyncResultSet>, List<SyncResultSet>>? change = null)
    {
        var files = Directory.GetFiles(weekDir).Order().ToList();
        var sources = new Dictionary<string, IReadOnlyList<SyncResultSet>>();
        var hashes = new List<(string, string)>();
        for (var i = 0; i < 4; i++)
        {
            using var f = File.OpenRead(files[i]);
            var sets = AsResultSets(Kinds[i], KpiFileReader.Read(Path.GetFileName(files[i]), f));
            if (change is not null) sets = change(Kinds[i], sets);
            Assert.Null(SyncContract.Check(Kinds[i], sets));
            var json = SyncResultSets.Serialize(sets);
            hashes.Add((Kinds[i], SyncResultSets.Hash(json)));
            sources[Kinds[i]] = SyncResultSets.Deserialize(json);
        }
        return new SyncedWeek(weekStart, SyncResultSets.WeekHash(hashes), sources);
    }

    private static async Task<KpiWeekResult> UploadAsync(KpiService s, string hospital, string weekDir)
    {
        var files = Directory.GetFiles(weekDir).Order().ToList();
        var uploads = files.Select((f, i) => new KpiUpload(Kinds[i], Path.GetFileName(f), File.OpenRead(f))).ToList();
        try { return await s.CreateAsync("tester", hospital, "Week " + Path.GetFileName(weekDir), null, null, uploads, default); }
        finally { foreach (var u in uploads) await u.Content.DisposeAsync(); }
    }

    private static async Task<KpiWeekResult> ResultAsync(KpiService s, Guid id) =>
        JsonSerializer.Deserialize<KpiWeekResult>(await s.ResultJsonAsync(id, default), KpiService.Json)!;

    [Fact]
    public async Task Synced_sample_weeks_give_the_same_kpis_as_uploads()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        await using var up = await Env.CreateAsync();
        await using var sy = await Env.CreateAsync();
        var compared = 0;
        foreach (var hospital in Directory.GetDirectories(folder).Select(Path.GetFileName).Order())
        {
            var weekDirs = Directory.GetDirectories(Path.Combine(folder, hospital!)).Order().ToList();
            var uploaded = new List<KpiWeekResult>();
            foreach (var dir in weekDirs) uploaded.Add(await UploadAsync(up.Service, hospital!, dir));
            var synced = weekDirs.Select((d, i) => Synced(d, DateTime.Parse(uploaded[i].Week.WeekStart))).ToList();
            var r = await sy.Service.UpsertSyncedWeeksAsync(hospital!, synced, default);
            Assert.Empty(r.Rejected);
            Assert.Equal(weekDirs.Count, r.Created);
            for (var i = 0; i < weekDirs.Count; i++)
            {
                var u = uploaded[i];
                var start = DateTime.Parse(u.Week.WeekStart);
                var week = await sy.Db.KpiWeeks.AsNoTracking().Join(sy.Db.Hospitals, w => w.HospitalId, h => h.Id, (w, h) => new { w, h.Slug })
                    .Where(x => x.Slug == hospital && x.w.WeekStart == start).Select(x => x.w).SingleAsync();
                Assert.Equal(KpiOrigins.Sync, week.Origin);
                Assert.Equal(synced[i].Hash, week.SyncHash);
                var s = await ResultAsync(sy.Service, week.Id);
                Assert.Equal((u.Week.AdmissionRows, u.Week.ApprovalRows, u.Week.CancellationRows, u.Week.SsiRows),
                    (s.Week.AdmissionRows, s.Week.ApprovalRows, s.Week.CancellationRows, s.Week.SsiRows));
                var sk = s.Kpis.ToDictionary(k => k.Code);
                foreach (var k in u.Kpis)
                {
                    Assert.True(sk.ContainsKey(k.Code), $"{hospital} {start:yyyy-MM-dd}: {k.Code} missing from the synced week");
                    Assert.True(k.Value == sk[k.Code].Value, $"{hospital} {start:yyyy-MM-dd} {k.Code}: uploaded {k.Value}, synced {sk[k.Code].Value}");
                }
                Assert.Equal(u.Checks.Select(c => (c.Check, c.Status)), s.Checks.Select(c => (c.Check, c.Status)));
                compared++;
            }
        }
        output.WriteLine($"{compared} weeks compared");
        Assert.True(compared > 0);
    }

    [Fact]
    public async Task Apply_rules_lock_uploads_skip_unchanged_and_replace_switched_weeks()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        await using var env = await Env.CreateAsync();
        var hospital = Directory.GetDirectories(folder).Select(Path.GetFileName).Order().First()!;
        var dirs = Directory.GetDirectories(Path.Combine(folder, hospital)).Order().ToList();

        // An uploaded week is left alone.
        var uploaded = await UploadAsync(env.Service, hospital, dirs[0]);
        var start = DateTime.Parse(uploaded.Week.WeekStart);
        var r = await env.Service.UpsertSyncedWeeksAsync(hospital, [Synced(dirs[0], start)], default);
        Assert.Single(r.Locked);
        Assert.Equal(0, r.Created + r.Updated);
        await Assert.ThrowsAsync<AppError>(() => env.Service.SwitchToSyncAsync("tester", Guid.NewGuid(), default));

        // Switched to the sync, the next apply replaces it; the same snapshots again change nothing.
        var id = Guid.Parse(uploaded.Week.Id.ToString());
        await env.Service.SwitchToSyncAsync("admin", id, default);
        var synced = Synced(dirs[0], start);
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [synced], default);
        Assert.Equal(1, r.Updated);
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [synced], default);
        Assert.Equal(1, r.Unchanged);
        Assert.False(r.Changed);

        // HIS changes a week (one admission request fewer): the week is updated with the new rows.
        var fewer = Synced(dirs[0], start, (kind, sets) => kind == KpiService.Admissions
            ? [new SyncResultSet(sets[0].Columns, sets[0].Rows.Skip(1).ToList()), .. sets.Skip(1)] : sets);
        Assert.NotEqual(synced.Hash, fewer.Hash);
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [fewer], default);
        Assert.Equal(1, r.Updated);
        var week = await env.Db.KpiWeeks.AsNoTracking().SingleAsync(w => w.Id == id);
        Assert.Equal(KpiOrigins.Sync, week.Origin);
        Assert.Equal(KpiService.SyncUser, week.UpdatedBy);
        Assert.Equal(uploaded.Week.AdmissionRows - 1, (await ResultAsync(env.Service, id)).Week.AdmissionRows);

        // Replacing a file of a synced week by hand is refused.
        await using (var f = File.OpenRead(Directory.GetFiles(dirs[0]).Order().First()))
            await Assert.ThrowsAsync<AppError>(() => env.Service.ReplaceFileAsync("admin", id, new KpiUpload(KpiService.Admissions, "a.csv", f), default));

        // A week without its Approval Desk report waits; a new week is created with the sync's title.
        var next = DateTime.Parse((await UploadAsync(new KpiService(env.Db, new DataPaths(env.Data.FullName)), hospital, dirs[1])).Week.WeekStart);
        var later = next.AddDays(14);
        var partial = Synced(dirs[1], later);
        var waiting = new SyncedWeek(later, partial.Hash, partial.Sources.Where(s => s.Key != KpiService.Approvals).ToDictionary(s => s.Key, s => s.Value));
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [waiting], default);
        Assert.Single(r.Waiting);
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [partial], default);
        Assert.Equal(1, r.Created);
        Assert.True(await env.Db.KpiWeeks.AnyAsync(w => w.Title == SyncWeeks.Title(later) && w.Origin == KpiOrigins.Sync));

        // A week HIS has no admission requests for makes no KPI week.
        var empty = Synced(dirs[1], later.AddDays(14), (kind, sets) => kind == KpiService.Admissions
            ? [new SyncResultSet(sets[0].Columns, []), .. sets.Skip(1)] : sets);
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [empty], default);
        Assert.False(r.Changed);
        Assert.False(await env.Db.KpiWeeks.AnyAsync(w => w.Title == SyncWeeks.Title(later.AddDays(14))));

        // Data a parser cannot read is rejected with its message, and the other weeks still apply.
        var bad = new SyncedWeek(later.AddDays(7), "x", new Dictionary<string, IReadOnlyList<SyncResultSet>>
        {
            [KpiService.Admissions] = [new SyncResultSet(["Something"], [["else"]])],
            [KpiService.Approvals] = partial.Sources[KpiService.Approvals],
        });
        r = await env.Service.UpsertSyncedWeeksAsync(hospital, [bad], default);
        Assert.Single(r.Rejected);
    }
}
