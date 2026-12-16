using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using KpiWorkbook.SyncData;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.HisSync;

/// <summary>The HIS sync settings of the KPI app: on when Sync:Enabled is true and ConnectionStrings:Sync is set.</summary>
public sealed class HisSyncConfig(IConfiguration config)
{
    /// <summary>The SQL Server database holding the sync schema (the KPI database itself once the KPI app runs on SQL Server).</summary>
    public string? ConnectionString { get; } = config.GetConnectionString("Sync") is { Length: > 0 } cs ? cs : null;
    public bool Enabled { get; } = config.GetValue("Sync:Enabled", false);
    public bool On => Enabled && ConnectionString is not null;
    /// <summary>
    /// Settings → HIS sync (the page and its API) is shown only where Sync:ShowPage is true: the development setup
    /// (docker-compose.yml). Elsewhere, an IIS install at a hospital included, nobody sees it, group admins included, even when sync runs.
    /// </summary>
    public bool ShowPage { get; } = config.GetValue("Sync:ShowPage", false);
    /// <summary>The sync service's status page, for a link only: the two services talk through the database.</summary>
    public string? UiUrl { get; } = config["Sync:UiUrl"] is { Length: > 0 } u ? u : null;
    public int ApplySeconds { get; } = Math.Clamp(config.GetValue("Sync:ApplySeconds", 60), 10, 3600);
    /// <summary>The most weeks of one hospital applied in one pass (each pass recalculates the hospital once).</summary>
    public int BatchWeeks { get; } = Math.Clamp(config.GetValue("Sync:BatchWeeks", 60), 1, 500);
}

/// <summary>How the applier is doing, for the HIS sync page; also kept in KpiEngineSettings (sync.*) to survive a restart.</summary>
public sealed record HisSyncApplyStatus(DateTime? LastRunAt, DateTime? LastAppliedAt, string? LastError, int Pending, string State, List<SyncApplyResult> LastBatch);

/// <summary>
/// Builds the KPI weeks from the HIS sync's snapshots. Every pass it compares each (hospital, week)'s snapshot hashes with
/// the hash the KPI week was built from, and applies the weeks that differ: the snapshot tables are small, and comparing
/// hashes (not a cursor) also catches up on weeks held back while "apply to dashboards" was off. One KPI instance applies
/// at a time (sp_getapplock).
/// </summary>
public sealed class HisSyncApplier(IServiceScopeFactory scopes, HisSyncConfig config, ILogger<HisSyncApplier> log) : BackgroundService
{
    public const string LastRunKey = "sync.lastRunAt", LastAppliedKey = "sync.lastAppliedAt", LastErrorKey = "sync.lastApplyError",
        PendingKey = "sync.pending", LastBatchKey = "sync.lastBatch", StateKey = "sync.applyState";

    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>Run a pass now (Apply now on the HIS sync page).</summary>
    public void Wake()
    {
        if (_wake.CurrentCount == 0) _wake.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.On) return;
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ContinueWith(_ => { });
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                log.LogError(e, "Applying the HIS sync failed");
                try { await SaveAsync(new Dictionary<string, string?> { [LastErrorKey] = Cut(e.Message, 1000), [LastRunKey] = Iso(DateTime.UtcNow) }, stoppingToken); }
                catch (Exception) { /* the KPI database itself failed */ }
            }
            try { await _wake.WaitAsync(TimeSpan.FromSeconds(config.ApplySeconds), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await using var applock = new SqlConnection(config.ConnectionString);
        await applock.OpenAsync(ct);
        await using (var cmd = new SqlCommand("DECLARE @r int; EXEC @r = sp_getapplock @Resource = 'kpi-sync-applier', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0; SELECT @r;", applock))
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) < 0) return; // another KPI instance is applying

        using var scope = scopes.CreateScope();
        var sync = scope.ServiceProvider.GetRequiredService<SyncDbContext>();
        var kpiDb = scope.ServiceProvider.GetRequiredService<KpiDbContext>();
        var kpi = scope.ServiceProvider.GetRequiredService<KpiService>();
        var now = DateTime.UtcNow;

        var pending = await PendingAsync(sync, kpiDb, ct);
        var control = await sync.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct);
        var hospitals = await sync.HospitalControls.AsNoTracking().ToDictionaryAsync(h => h.HospitalSlug, StringComparer.OrdinalIgnoreCase, ct);
        var save = new Dictionary<string, string?> { [LastRunKey] = Iso(now), [PendingKey] = pending.Count.ToString() };
        if (control is { ApplyToDashboards: false })
        {
            save[StateKey] = "Held: apply to dashboards is off";
            await SaveAsync(save, ct);
            return;
        }
        var batch = new List<SyncApplyResult>();
        string? error = null;
        foreach (var g in pending.GroupBy(p => p.Hospital, StringComparer.OrdinalIgnoreCase))
        {
            if (!hospitals.TryGetValue(g.Key, out var h) || !h.Enabled || !h.ApplyToDashboards) continue;
            try
            {
                var weeks = g.OrderByDescending(p => p.WeekStart).Take(config.BatchWeeks).ToList();
                var starts = weeks.Select(w => w.WeekStart).ToList();
                var snaps = await sync.Snapshots.AsNoTracking().Where(s => s.HospitalSlug == g.Key && starts.Contains(s.WeekStart)).ToListAsync(ct);
                var synced = weeks.Select(w => new SyncedWeek(w.WeekStart, w.Hash,
                    snaps.Where(s => s.WeekStart == w.WeekStart && h.SourceOn(s.Source))
                        .ToDictionary(s => s.Source, s => (IReadOnlyList<SyncResultSet>)SyncResultSets.Deserialize(s.ResultSetsJson)))).ToList();
                batch.Add(await kpi.UpsertSyncedWeeksAsync(g.Key, synced, ct));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                error = $"{g.Key}: {e.Message}";
                log.LogError(e, "Applying the HIS sync for {Hospital} failed", g.Key);
            }
        }
        save[StateKey] = "Applying";
        save[LastErrorKey] = Cut(error, 1000);
        if (batch.Any(b => b.Changed || b.Locked.Count > 0 || b.Rejected.Count > 0)) save[LastBatchKey] = JsonSerializer.Serialize(batch, SyncReads.Json);
        if (batch.Any(b => b.Changed)) save[LastAppliedKey] = Iso(DateTime.UtcNow);
        save[PendingKey] = (await PendingAsync(sync, kpiDb, ct)).Count.ToString();
        await SaveAsync(save, ct);
    }

    public sealed record PendingWeek(string Hospital, DateTime WeekStart, string Hash);

    /// <summary>The (hospital, week)s whose snapshots differ from what their KPI week was built from (uploaded weeks excluded: they are locked).</summary>
    public static async Task<List<PendingWeek>> PendingAsync(SyncDbContext sync, KpiDbContext kpiDb, CancellationToken ct)
    {
        var hospitals = await sync.HospitalControls.AsNoTracking().Select(h => new { h.HospitalSlug, h.AdmissionsOn, h.ApprovalsOn, h.CancellationsOn, h.SsiOn }).ToListAsync(ct);
        var on = hospitals.ToDictionary(h => h.HospitalSlug, h => new SyncHospitalControl
            { HospitalSlug = h.HospitalSlug, AdmissionsOn = h.AdmissionsOn, ApprovalsOn = h.ApprovalsOn, CancellationsOn = h.CancellationsOn, SsiOn = h.SsiOn }, StringComparer.OrdinalIgnoreCase);
        var snaps = await sync.Snapshots.AsNoTracking().Select(s => new { s.HospitalSlug, s.Source, s.WeekStart, s.Hash, s.RowCount }).ToListAsync(ct);
        var weeks = (await kpiDb.KpiWeeks.AsNoTracking().Join(kpiDb.Hospitals, w => w.HospitalId, h => h.Id, (w, h) => new { h.Slug, w.WeekStart, w.Origin, w.Imported, w.SyncHash })
            .ToListAsync(ct)).Where(w => !w.Imported).GroupBy(w => (w.Slug.ToLowerInvariant(), w.WeekStart.Date)).ToDictionary(g => g.Key, g => g.First());
        return snaps.Where(s => on.TryGetValue(s.HospitalSlug, out var h) && h.SourceOn(s.Source))
            .GroupBy(s => (s.HospitalSlug, s.WeekStart.Date))
            .Where(g => g.Any(s => s.Source == SyncSources.Admissions) && g.Any(s => s.Source == SyncSources.Approvals))
            .Select(g => new
            {
                Week = new PendingWeek(g.Key.HospitalSlug, g.Key.Date, SyncResultSets.WeekHash(g.Select(s => (s.Source, s.Hash)))),
                HasRequests = g.Any(s => s.Source == SyncSources.Admissions && s.RowCount > 0),
            })
            // A week HIS has no admission requests for makes no KPI week; a synced week that HIS has emptied is still updated.
            .Where(x => weeks.TryGetValue((x.Week.Hospital.ToLowerInvariant(), x.Week.WeekStart), out var w)
                ? w.Origin == KpiOrigins.Sync && w.SyncHash != x.Week.Hash
                : x.HasRequests)
            .Select(x => x.Week)
            .ToList();
    }

    /// <summary>The applier's state as last saved.</summary>
    public static async Task<HisSyncApplyStatus> StatusAsync(KpiDbContext db, CancellationToken ct)
    {
        var keys = new[] { LastRunKey, LastAppliedKey, LastErrorKey, PendingKey, LastBatchKey, StateKey };
        var s = await db.KpiEngineSettings.AsNoTracking().Where(x => keys.Contains(x.Key)).ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        DateTime? D(string k) => s.TryGetValue(k, out var v) && DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : null;
        var batch = s.TryGetValue(LastBatchKey, out var b) && b.Length > 0 ? JsonSerializer.Deserialize<List<SyncApplyResult>>(b, SyncReads.Json) ?? [] : [];
        return new HisSyncApplyStatus(D(LastRunKey), D(LastAppliedKey), s.GetValueOrDefault(LastErrorKey) is { Length: > 0 } e ? e : null,
            int.TryParse(s.GetValueOrDefault(PendingKey), out var p) ? p : 0, s.GetValueOrDefault(StateKey) ?? "Not run yet", batch);
    }

    private async Task SaveAsync(Dictionary<string, string?> values, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KpiDbContext>();
        foreach (var (k, v) in values)
        {
            var row = await db.KpiEngineSettings.FirstOrDefaultAsync(x => x.Key == k, ct);
            if (row is null) db.KpiEngineSettings.Add(row = new KpiEngineSetting { Key = k });
            row.Value = v ?? "";
            row.UpdatedBy = KpiService.SyncUser;
            row.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Iso(DateTime d) => d.ToString("O");
    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
