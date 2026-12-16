using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using KpiWorkbook.Sync.ErrorLog;
using KpiWorkbook.SyncData;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KpiWorkbook.Sync;

/// <summary>
/// The sync loop. Every tick it reads the group admin's settings and requests, plans what is due, starts pulls within
/// the limits and writes its heartbeat. Each pull runs on its own and stores the week's result as a snapshot when it changed.
/// </summary>
public sealed class SyncWorker(
    IDbContextFactory<SyncDbContext> dbs,
    HospitalDirectory directory,
    SourcePuller puller,
    IOptions<SyncOptions> options,
    ILogger<SyncWorker> log,
    IServiceProvider services) : BackgroundService
{
    private sealed record RunningJob(long Id, string Hospital, Task Task, CancellationTokenSource Cancel);

    private readonly ConcurrentDictionary<long, RunningJob> _running = new();
    private readonly ConcurrentDictionary<string, (DateTime Until, string Message)> _breakers = new(StringComparer.OrdinalIgnoreCase);
    private readonly DateTime _startedAt = DateTime.UtcNow;
    private DateTime _lastCleanup = DateTime.MinValue;
    private CancellationToken _stopping;
    /// <summary>Released when a pull ends, so the hospital's next queued pull starts at once instead of at the next tick.</summary>
    private readonly SemaphoreSlim _wake = new(0, 1);

    private SyncOptions O => options.Value;

    // SQL Server errors that mean the database cannot be reached or entered (not a failing procedure).
    private static readonly HashSet<int> ConnectionErrors = [-1, 2, 40, 53, 64, 233, 4060, 10053, 10054, 10060, 10061, 11001, 18456, 18452];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stopping = stoppingToken;
        await StartupAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await TickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { log.LogError(e, "The sync tick failed"); }
            try
            {
                if (await _wake.WaitAsync(TimeSpan.FromSeconds(Math.Clamp(O.Worker.TickSeconds, 2, 120)), stoppingToken))
                    await Task.Delay(250, stoppingToken); // let pulls that end together share one tick
            }
            catch (OperationCanceledException) { break; }
        }
        foreach (var r in _running.Values) r.Cancel.Cancel();
        try { await Task.WhenAll(_running.Values.Select(r => r.Task)).WaitAsync(TimeSpan.FromSeconds(20)); } catch { /* stopping */ }
    }

    private async Task StartupAsync(CancellationToken ct)
    {
        await using var db = await dbs.CreateDbContextAsync(ct);
        // Pulls cut short by the last stop run again.
        await db.Jobs.Where(j => j.Status == JobStatuses.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, JobStatuses.Queued).SetProperty(j => j.StartedAt, (DateTime?)null), ct);
    }

    internal async Task TickAsync(CancellationToken ct)
    {
        await using var db = await dbs.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        var local = DateTime.Now;
        var control = await db.Controls.FirstAsync(c => c.Id == 1, ct);
        var hospitals = await db.HospitalControls.ToListAsync(ct);
        var sources = await db.SourceControls.AsNoTracking().ToListAsync(ct);

        EndPauses(db, control, hospitals, now);
        await db.SaveChangesAsync(ct);
        var mode = SyncEffective.Mode(control, now);

        var requests = await db.RunRequests.Where(r => r.DoneAt == null).OrderBy(r => r.Id).ToListAsync(ct);
        var chosen = hospitals.Where(h => h.Enabled).Select(h => h.ProjectId).ToList();
        var refreshAsked = requests.Any(r => r.Kind == RequestKinds.RefreshHospitals);
        var lastRefresh = directory.LastRefreshAt;
        var missing = chosen.Any(p => directory.Get(p) is null);
        if (refreshAsked || lastRefresh is null || now - lastRefresh > TimeSpan.FromMinutes(Math.Max(5, O.GroupDb.RefreshMinutes))
            || (missing && now - lastRefresh > TimeSpan.FromMinutes(1)))
        {
            string result;
            try { result = $"Read {await directory.RefreshAsync(db, chosen, ct)} projects from {O.GroupDb.ProjectTable}."; }
            catch (Exception e) when (e is not OperationCanceledException) { result = "Could not read the hospital list: " + directory.LastError; }
            foreach (var r in requests.Where(r => r.Kind == RequestKinds.RefreshHospitals)) { r.DoneAt = now; r.Result = Cut(result, 1000); }
        }

        await HandleRequestsAsync(db, requests.Where(r => r.Kind != RequestKinds.RefreshHospitals).ToList(), control, hospitals, sources, mode, now, local, ct);

        if (mode == SyncModes.Stopped)
        {
            CancelRunning(null);
            await db.Jobs.Where(j => j.Status == JobStatuses.Queued).ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, JobStatuses.Cancelled)
                .SetProperty(j => j.FinishedAt, now).SetProperty(j => j.Error, "The sync was stopped."), ct);
        }

        // Queued pulls of hospitals or reports turned off (or removed) will not run: cancel them. A paused hospital keeps its queue.
        var live = hospitals.Where(h => h.Enabled).ToDictionary(h => h.HospitalSlug, StringComparer.OrdinalIgnoreCase);
        var offSources = sources.Where(s => !s.Enabled).Select(s => s.Kind).ToList();
        var queued = await db.Jobs.Where(j => j.Status == JobStatuses.Queued).ToListAsync(ct);
        foreach (var j in queued.Where(j => !live.TryGetValue(j.HospitalSlug, out var h) || !h.SourceOn(j.Source) || offSources.Contains(j.Source)))
        {
            j.Status = JobStatuses.Cancelled; j.FinishedAt = now;
            j.Error = live.ContainsKey(j.HospitalSlug) ? "The report was turned off." : "The hospital was removed or turned off.";
        }
        await db.SaveChangesAsync(ct);

        var states = await LoadStatesAsync(db, live.Keys.ToList(), ct);
        var open = (await db.Jobs.AsNoTracking().Where(j => j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running)
            .Select(j => new { j.HospitalSlug, j.Source, j.WeekStart }).ToListAsync(ct)).Select(j => (j.HospitalSlug, j.Source, j.WeekStart)).ToHashSet();
        var plan = SyncPlanner.Plan(new PlanInput(now, local, control,
            live.Values.Select(h => new PlanHospital(h, directory.Get(h.ProjectId) is not null && !BreakerOpen(h.HospitalSlug, now))).ToList(),
            sources, states, open, k => puller.Source(k) is not null));
        if (mode == SyncModes.Running && plan.ToQueue.Count > 0)
        {
            db.Jobs.AddRange(plan.ToQueue);
            await db.SaveChangesAsync(ct);
        }

        if (mode == SyncModes.Running) await DispatchAsync(db, control, live, sources, now, ct);
        await WriteStatusAsync(db, mode, plan, hospitals, now, ct);
        if (now - _lastCleanup > TimeSpan.FromHours(6)) await CleanupAsync(db, now, ct);
    }

    private static void EndPauses(SyncDbContext db, SyncControl control, List<SyncHospitalControl> hospitals, DateTime now)
    {
        if (control.Mode != SyncModes.Running && control.PausedUntil is { } u && u <= now)
        {
            db.ControlLog.Add(new SyncControlLog { At = now, UserName = "sync", Scope = "global", Setting = "Mode", OldValue = control.Mode, NewValue = SyncModes.Running, Reason = "The pause ended." });
            control.Mode = SyncModes.Running; control.PausedUntil = null; control.Reason = null; control.ModeChangedBy = "sync"; control.ModeChangedAt = now;
        }
        foreach (var h in hospitals.Where(h => h.Mode == SyncModes.Paused && h.PausedUntil is { } hu && hu <= now))
        {
            db.ControlLog.Add(new SyncControlLog { At = now, UserName = "sync", Scope = "hospital:" + h.ProjectId, Setting = "Mode", OldValue = h.Mode, NewValue = SyncModes.Running, Reason = "The pause ended." });
            h.Mode = SyncModes.Running; h.PausedUntil = null; h.Reason = null; h.ModeChangedBy = "sync"; h.ModeChangedAt = now;
        }
    }

    private static async Task<Dictionary<(string, string, DateTime), SyncState>> LoadStatesAsync(SyncDbContext db, List<string> slugs, CancellationToken ct) =>
        (await db.States.AsNoTracking().Where(s => slugs.Contains(s.HospitalSlug)).ToListAsync(ct))
            .ToDictionary(s => (s.HospitalSlug, s.Source, s.WeekStart.Date));

    // ── Requests from the KPI app ───────────────────────────────────────────

    private async Task HandleRequestsAsync(SyncDbContext db, List<SyncRunRequest> requests, SyncControl control, List<SyncHospitalControl> hospitals,
        List<SyncSourceControl> sources, string mode, DateTime now, DateTime local, CancellationToken ct)
    {
        if (requests.Count == 0) return;
        var cw = SyncWeeks.Sunday(local);
        var open = (await db.Jobs.Where(j => j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running).ToListAsync(ct))
            .GroupBy(j => (j.HospitalSlug, j.Source, j.WeekStart.Date)).ToDictionary(g => g.Key, g => g.First());
        var paused = mode != SyncModes.Running ? $" The sync is {mode.ToLowerInvariant()}: they run when it is resumed." : "";
        foreach (var r in requests)
        {
            var targets = hospitals.Where(h => h.Enabled && (r.HospitalSlug is null || string.Equals(h.HospitalSlug, r.HospitalSlug, StringComparison.OrdinalIgnoreCase))).ToList();
            IEnumerable<string> Kinds(SyncHospitalControl h) => SyncSources.All.Where(k => (r.Source is null || r.Source == k) && h.SourceOn(k)
                && (sources.FirstOrDefault(s => s.Kind == k)?.Enabled ?? true) && puller.Source(k) is not null);
            int Queue(SyncHospitalControl h, string kind, DateTime week, string trigger)
            {
                if (open.TryGetValue((h.HospitalSlug, kind, week), out var existing))
                {
                    // Already waiting: asked for now, it moves to the front.
                    if (existing.Status == JobStatuses.Queued && existing.Priority > 0) { existing.Priority = 0; existing.Trigger = JobTriggers.Request; existing.RequestId = r.Id; }
                    return 0;
                }
                var job = SyncPlanner.Job(h, kind, week, trigger, now, r.Id);
                db.Jobs.Add(job);
                open[(h.HospitalSlug, kind, week)] = job;
                return 1;
            }
            switch (r.Kind)
            {
                case RequestKinds.Run:
                {
                    var from = SyncWeeks.Sunday(r.FromWeek ?? cw);
                    var to = SyncWeeks.Sunday(r.ToWeek ?? r.FromWeek ?? cw);
                    if (to < from) (from, to) = (to, from);
                    if ((to - from).TotalDays > 7 * 156) { r.Result = "Ask for at most 156 weeks at a time."; break; }
                    var n = 0;
                    foreach (var h in targets) foreach (var k in Kinds(h)) for (var w = to; w >= from; w = w.AddDays(-7)) n += Queue(h, k, w, JobTriggers.Request);
                    r.Result = targets.Count == 0 ? "No hospital to pull: it is not in the list or is turned off." : $"Queued {n} pulls.{paused}";
                    break;
                }
                case RequestKinds.Backfill:
                {
                    var n = 0;
                    foreach (var h in targets)
                    {
                        var from = cw.AddDays(-7 * control.BackfillWeeks);
                        if (h.BackfillFrom is { } bf && SyncWeeks.Sunday(bf) > from) from = SyncWeeks.Sunday(bf);
                        foreach (var k in Kinds(h)) for (var w = cw; w >= from; w = w.AddDays(-7)) n += Queue(h, k, w, JobTriggers.Backfill);
                    }
                    r.Result = $"Queued {n} pulls: every week of the backfill, pulled again now.{paused}";
                    break;
                }
                case RequestKinds.RetryFailed:
                {
                    var slugs = targets.Select(h => h.HospitalSlug).ToList();
                    var failed = await db.States.Where(s => s.Status == "Failed" && slugs.Contains(s.HospitalSlug) && (r.Source == null || s.Source == r.Source)).ToListAsync(ct);
                    var n = 0;
                    foreach (var s in failed)
                    {
                        s.NextRetryAt = null; s.Attempts = 0;
                        var h = targets.First(t => t.HospitalSlug == s.HospitalSlug);
                        if (Kinds(h).Contains(s.Source)) n += Queue(h, s.Source, s.WeekStart.Date, JobTriggers.Request);
                    }
                    foreach (var h in targets) _breakers.TryRemove(h.HospitalSlug, out _);
                    r.Result = failed.Count == 0 ? "Nothing had failed." : $"Retrying {n} failed weeks.{paused}";
                    break;
                }
                case RequestKinds.CancelRunning:
                {
                    var n = CancelRunning(r.HospitalSlug);
                    r.Result = n == 0 ? "No pull was running." : $"Cancelled {n} running pulls.";
                    break;
                }
                default:
                    r.Result = $"Unknown request \"{r.Kind}\".";
                    break;
            }
            r.DoneAt = now;
            r.Result = Cut(r.Result, 1000);
        }
        await db.SaveChangesAsync(ct);
    }

    private int CancelRunning(string? hospital)
    {
        var n = 0;
        foreach (var r in _running.Values.Where(r => hospital is null || string.Equals(r.Hospital, hospital, StringComparison.OrdinalIgnoreCase)))
            if (!r.Cancel.IsCancellationRequested) { r.Cancel.Cancel(); n++; }
        return n;
    }

    // ── Pulls ───────────────────────────────────────────────────────────────

    private bool BreakerOpen(string hospital, DateTime now) => _breakers.TryGetValue(hospital, out var b) && b.Until > now;

    private async Task DispatchAsync(SyncDbContext db, SyncControl control, Dictionary<string, SyncHospitalControl> live, List<SyncSourceControl> sources,
        DateTime now, CancellationToken ct)
    {
        var busy = _running.Values.Select(r => r.Hospital).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (busy.Count >= control.MaxParallelHospitals) return;
        var queued = await db.Jobs.AsNoTracking().Where(j => j.Status == JobStatuses.Queued)
            .OrderBy(j => j.Priority).ThenByDescending(j => j.WeekStart).ThenBy(j => j.Id).Take(500).ToListAsync(ct);
        var start = SyncPlanner.Dispatch(queued, busy, control.MaxParallelHospitals, j =>
            live.TryGetValue(j.HospitalSlug, out var h)
            && SyncEffective.Pulls(control, h, sources.FirstOrDefault(s => s.Kind == j.Source), j.Source, now)
            && directory.Get(j.ProjectId) is not null && !BreakerOpen(j.HospitalSlug, now));
        foreach (var j in start)
        {
            var timeout = sources.FirstOrDefault(s => s.Kind == j.Source)?.CommandTimeoutSec ?? puller.Source(j.Source)?.CommandTimeoutSec ?? 120;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
            var task = Task.Run(() => RunJobAsync(j.Id, timeout, cts.Token), CancellationToken.None);
            _running[j.Id] = new RunningJob(j.Id, j.HospitalSlug, task, cts);
        }
    }

    internal async Task RunJobAsync(long jobId, int timeoutSec, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        SyncJob? job = null;
        try
        {
            await using var db = await dbs.CreateDbContextAsync(CancellationToken.None);
            job = await db.Jobs.FirstAsync(j => j.Id == jobId, CancellationToken.None);
            if (job.Status != JobStatuses.Queued) return;
            job.Status = JobStatuses.Running;
            job.StartedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            var week = job.WeekStart.Date;
            using var scope = log.BeginScope(new Dictionary<string, object?>
            {
                [ErrorLogFields.Hospital] = job.HospitalSlug, [ErrorLogFields.Source] = job.Source, [ErrorLogFields.WeekStart] = week, [ErrorLogFields.JobId] = job.Id,
            });

            var state = await db.States.FirstOrDefaultAsync(s => s.HospitalSlug == job.HospitalSlug && s.Source == job.Source && s.WeekStart == week, CancellationToken.None);
            if (state is null) db.States.Add(state = new SyncState { HospitalSlug = job.HospitalSlug, Source = job.Source, WeekStart = week });
            state.LastJobId = job.Id;
            try
            {
                var h = directory.Get(job.ProjectId) ?? throw new SyncPullException($"ProjectId {job.ProjectId} was not found in {O.GroupDb.ProjectTable} at the last refresh.");
                var sets = await puller.PullAsync(h, job.Source, week, timeoutSec, ct);
                if (SyncContract.Check(job.Source, sets) is { } bad) throw new SyncPullException(bad);
                var json = SyncResultSets.Serialize(sets);
                var hash = SyncResultSets.Hash(json);
                var snap = await db.Snapshots.FirstOrDefaultAsync(s => s.HospitalSlug == job.HospitalSlug && s.Source == job.Source && s.WeekStart == week, CancellationToken.None);
                var changed = snap?.Hash != hash;
                var now = DateTime.UtcNow;
                if (changed)
                {
                    if (snap is null) db.Snapshots.Add(snap = new SyncSnapshot { HospitalSlug = job.HospitalSlug, Source = job.Source, WeekStart = week });
                    snap.ResultSetsJson = json; snap.Hash = hash; snap.RowCount = SyncResultSets.RowCount(sets); snap.PulledAt = now;
                    state.LastChangedAt = now;
                }
                state.Status = "Done"; state.Hash = hash; state.RowCount = SyncResultSets.RowCount(sets); state.LastCheckedAt = now;
                state.Attempts = 0; state.NextRetryAt = null; state.Error = null;
                job.Status = JobStatuses.Done; job.Changed = changed; job.RowCount = state.RowCount; job.Error = null;
                _breakers.TryRemove(job.HospitalSlug, out _);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (_stopping.IsCancellationRequested) { job.Status = JobStatuses.Queued; job.StartedAt = null; }
                else { job.Status = JobStatuses.Cancelled; job.Error = "Cancelled."; }
            }
            catch (Exception e)
            {
                var now = DateTime.UtcNow;
                var message = SyncSecrets.Mask(e is SqlException { Number: -2 } ? $"The procedure did not finish within {timeoutSec} s (command timeout)." : e.Message, directory.Secrets);
                if (e is SqlException se && (ConnectionErrors.Contains(se.Number) || se.Message.Contains("network-related", StringComparison.OrdinalIgnoreCase)))
                {
                    var until = now.AddMinutes(Math.Max(1, O.Worker.BreakerMinutes));
                    _breakers[job.HospitalSlug] = (until, "Hospital database unreachable: " + Cut(message, 300));
                }
                state.Status = "Failed"; state.Attempts++; state.NextRetryAt = now + SyncPlanner.RetryAfter(state.Attempts, O.Worker.MaxRetryMinutes);
                state.Error = Cut(message, 1000); state.LastCheckedAt = now;
                job.Status = JobStatuses.Failed; job.Error = Cut(message, 1000);
                if (e is SyncPullException) log.LogWarning("{Message}", message);
                else log.LogError(e, "Pulling {Source} for {Hospital}, week {WeekStart:yyyy-MM-dd} failed", job.Source, job.HospitalSlug, week);
            }
            job.FinishedAt = job.Status == JobStatuses.Queued ? null : DateTime.UtcNow;
            job.DurationMs = (int)sw.ElapsedMilliseconds;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            log.LogError(e, "Could not record pull {JobId}", jobId);
        }
        finally
        {
            if (_running.TryRemove(jobId, out var r)) r.Cancel.Dispose();
            try { if (_wake.CurrentCount == 0) _wake.Release(); } catch (SemaphoreFullException) { /* already woken */ }
        }
    }

    // ── Status and cleanup ──────────────────────────────────────────────────

    private async Task WriteStatusAsync(SyncDbContext db, string mode, PlanResult plan, List<SyncHospitalControl> hospitals, DateTime now, CancellationToken ct)
    {
        var s = await db.WorkerStatus.FirstOrDefaultAsync(w => w.Id == 1, ct);
        if (s is null) db.WorkerStatus.Add(s = new SyncWorkerStatus { Id = 1 });
        var problems = new List<SyncProblem>();
        foreach (var (hospital, b) in _breakers.Where(b => b.Value.Until > now))
            problems.Add(new SyncProblem(hospital, hospitals.FirstOrDefault(h => h.HospitalSlug == hospital)?.ProjectId, $"{b.Message} Retrying at {b.Until.ToLocalTime():HH:mm}.", b.Until));
        if (directory.LastRefreshAt is not null)
            foreach (var h in hospitals.Where(h => h.Enabled && directory.Get(h.ProjectId) is null))
                problems.Add(new SyncProblem(h.HospitalSlug, h.ProjectId, $"ProjectId {h.ProjectId} not found in {O.GroupDb.ProjectTable}", null));
        s.State = mode;
        s.StartedAt = _startedAt;
        s.LastTickAt = now;
        s.Machine = Environment.MachineName;
        s.AppVersion = typeof(SyncWorker).Assembly.GetName().Version?.ToString(3);
        s.BackfillDone = plan.BackfillDone;
        s.BackfillTotal = plan.BackfillTotal;
        s.BackfillWindowOpen = plan.WindowOpen;
        s.LastDirectoryRefreshAt = directory.LastRefreshAt;
        s.DirectoryError = Cut(directory.LastError, 1000);
        s.NextCurrentWeekRun = plan.NextCurrentWeekRun;
        s.NextRecentWeeksRun = plan.NextRecentWeeksRun;
        s.ProblemsJson = JsonSerializer.Serialize(problems, SyncReads.Json);
        s.DroppedLogEntries = services.GetService<ErrorLogStats>()?.Dropped ?? 0;
        await db.SaveChangesAsync(ct);
    }

    private async Task CleanupAsync(SyncDbContext db, DateTime now, CancellationToken ct)
    {
        var before = now.AddDays(-Math.Max(1, O.Worker.JobRetentionDays));
        await db.Jobs.Where(j => j.FinishedAt != null && j.FinishedAt < before).ExecuteDeleteAsync(ct);
        await db.RunRequests.Where(r => r.DoneAt != null && r.DoneAt < before).ExecuteDeleteAsync(ct);
        _lastCleanup = now;
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

/// <summary>A pull that failed for a reason the sync names itself (no exception detail worth a stack trace).</summary>
public sealed class SyncPullException(string message) : Exception(message);
