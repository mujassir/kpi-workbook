using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.SyncData;

public sealed record SyncProblem(string? Hospital, string? ProjectId, string Message, DateTime? Until);

public sealed record SyncWorkerView(string State, bool Offline, DateTime? StartedAt, DateTime? LastTickAt, string? Machine, string? AppVersion,
    int BackfillDone, int BackfillTotal, bool BackfillWindowOpen, DateTime? LastDirectoryRefreshAt, string? DirectoryError,
    DateTime? NextCurrentWeekRun, DateTime? NextRecentWeeksRun, int DroppedLogEntries, List<SyncProblem> Problems);

public sealed record SyncModeView(string Mode, string EffectiveMode, DateTime? PausedUntil, string? Reason, string? ChangedBy, DateTime? ChangedAt);

public sealed record SyncCounts(int Running, int Queued, int Failed24h, int Done24h, int? Exceptions24h);

/// <summary>A hospital × report cell: weeks pulled out of the backfill range, and how it stands.</summary>
/// <param name="Color">green (up to date), blue (running), grey (queued, not started or paused), amber (behind), red (last pull failed), off (turned off).</param>
public sealed record SyncCell(string Source, bool On, int Done, int Total, int Failed, int Running, int Queued, DateTime? LastCheckedAt, DateTime? LastChangedAt,
    string? LastError, string Color);

public sealed record SyncHospitalView(string ProjectId, string Hospital, string? HisName, string? SetupId, bool FoundInHis, DateTime? HisSeenAt,
    bool Enabled, string Mode, string EffectiveMode, DateTime? PausedUntil, string? Reason, string? ChangedBy, bool ApplyToDashboards, DateTime? BackfillFrom,
    List<SyncCell> Sources, List<string> Problems);

public sealed record SyncOverview(DateTime Now, SyncWorkerView Worker, SyncModeView Mode, SyncControl Control, List<SyncSourceControl> SourceControls,
    SyncCounts Counts, List<SyncHospitalView> Hospitals);

public sealed record SyncJobView(long Id, string Hospital, string ProjectId, string Source, DateTime WeekStart, string Trigger, string Status,
    DateTime QueuedAt, DateTime? StartedAt, DateTime? FinishedAt, int? RowCount, bool? Changed, string? Error, int? DurationMs, long? RequestId);

public sealed record SyncJobsPage(int Total, List<SyncJobView> Jobs, Dictionary<string, int> QueuedByTrigger);

public sealed record SyncWeekCell(string Source, string? Status, int RowCount, DateTime? LastCheckedAt, DateTime? LastChangedAt, string? Error, int Attempts,
    DateTime? NextRetryAt, string? Job);

public sealed record SyncWeekRow(DateTime WeekStart, string Title, List<SyncWeekCell> Sources);

/// <summary>
/// The read side of the sync tables, shared by the sync service's read-only pages and the KPI app's HIS sync page,
/// so both show the same state the same way.
/// </summary>
public static class SyncReads
{
    public static readonly TimeSpan OfflineAfter = TimeSpan.FromMinutes(2);
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<SyncOverview> OverviewAsync(SyncDbContext db, DateTime utcNow, Func<string, string?>? kpiName, CancellationToken ct)
    {
        var control = await db.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct) ?? new SyncControl();
        var status = await db.WorkerStatus.AsNoTracking().FirstOrDefaultAsync(w => w.Id == 1, ct);
        var hospitals = await db.HospitalControls.AsNoTracking().OrderBy(h => h.HospitalSlug).ToListAsync(ct);
        var sources = await db.SourceControls.AsNoTracking().ToListAsync(ct);
        var projects = await db.HisProjects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, ct);
        var slugs = hospitals.Select(h => h.HospitalSlug).ToList();
        var cw = SyncWeeks.Sunday(utcNow.ToLocalTime());
        var states = await db.States.AsNoTracking().Where(s => slugs.Contains(s.HospitalSlug))
            .Select(s => new { s.HospitalSlug, s.Source, s.WeekStart, s.Status, s.LastCheckedAt, s.LastChangedAt, s.Error }).ToListAsync(ct);
        var open = await db.Jobs.AsNoTracking().Where(j => j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running)
            .GroupBy(j => new { j.HospitalSlug, j.Source, j.Status }).Select(g => new { g.Key.HospitalSlug, g.Key.Source, g.Key.Status, N = g.Count() }).ToListAsync(ct);
        var since = utcNow.AddHours(-24);
        var recent = await db.Jobs.AsNoTracking().Where(j => j.FinishedAt >= since).GroupBy(j => j.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        int? exceptions = null;
        try { exceptions = await db.ErrorLog.AsNoTracking().CountAsync(e => e.At >= since, ct); }
        catch (Exception) { /* the exception log was retired: no table */ }

        var problems = status?.ProblemsJson is { Length: > 0 } pj ? JsonSerializer.Deserialize<List<SyncProblem>>(pj, Json) ?? [] : [];
        var worker = status is null
            ? new SyncWorkerView("Not started", true, null, null, null, null, 0, 0, false, null, null, null, null, 0, [])
            : new SyncWorkerView(status.State, utcNow - status.LastTickAt > OfflineAfter, status.StartedAt, status.LastTickAt, status.Machine, status.AppVersion,
                status.BackfillDone, status.BackfillTotal, status.BackfillWindowOpen, status.LastDirectoryRefreshAt, status.DirectoryError,
                status.NextCurrentWeekRun, status.NextRecentWeeksRun, status.DroppedLogEntries, problems);
        var effective = SyncEffective.Mode(control, utcNow);

        var views = hospitals.Select(h =>
        {
            projects.TryGetValue(h.ProjectId, out var p);
            var hMode = SyncEffective.HospitalMode(h, utcNow);
            var from = cw.AddDays(-7 * control.BackfillWeeks);
            if (h.BackfillFrom is { } bf && SyncWeeks.Sunday(bf) > from) from = SyncWeeks.Sunday(bf);
            var total = (int)((cw - from).TotalDays / 7) + 1;
            var cells = SyncSources.All.Select(kind =>
            {
                var sc = sources.FirstOrDefault(s => s.Kind == kind);
                var on = h.Enabled && h.SourceOn(kind) && (sc?.Enabled ?? true);
                var mine = states.Where(s => s.HospitalSlug == h.HospitalSlug && s.Source == kind).ToList();
                var inRange = mine.Where(s => s.WeekStart >= from && s.WeekStart <= cw).ToList();
                var done = inRange.Count(s => s.Status == "Done");
                var failed = inRange.Count(s => s.Status == "Failed");
                var running = open.Where(o => o.HospitalSlug == h.HospitalSlug && o.Source == kind && o.Status == JobStatuses.Running).Sum(o => o.N);
                var queued = open.Where(o => o.HospitalSlug == h.HospitalSlug && o.Source == kind && o.Status == JobStatuses.Queued).Sum(o => o.N);
                var current = mine.FirstOrDefault(s => s.WeekStart == cw);
                var lastError = mine.Where(s => s.Status == "Failed").OrderByDescending(s => s.LastCheckedAt).Select(s => s.Error).FirstOrDefault();
                var paused = effective != SyncModes.Running || hMode != SyncModes.Running;
                var color = !on ? "off"
                    : failed > 0 ? "red"
                    : running > 0 ? "blue"
                    : paused || done == 0 || queued > 0 ? "grey"
                    : current?.LastCheckedAt is not { } lc || utcNow - lc > TimeSpan.FromMinutes(control.CurrentWeekMinutes * 2 + 5) ? "amber"
                    : "green";
                return new SyncCell(kind, on, done, total, failed, running, queued, mine.Max(s => s.LastCheckedAt), mine.Max(s => s.LastChangedAt), lastError, color);
            }).ToList();
            var mineProblems = problems.Where(x => x.ProjectId == h.ProjectId || x.Hospital == h.HospitalSlug).Select(x => x.Message).ToList();
            if (p is null) mineProblems.Insert(0, $"ProjectId {h.ProjectId} not found in STP_Project");
            return new SyncHospitalView(h.ProjectId, h.HospitalSlug, p?.Name ?? kpiName?.Invoke(h.HospitalSlug), p?.SetupId, p is not null, p?.SeenAt,
                h.Enabled, h.Mode, hMode, h.PausedUntil, h.Reason, h.ModeChangedBy, h.ApplyToDashboards, h.BackfillFrom, cells, mineProblems);
        }).ToList();

        var counts = new SyncCounts(open.Where(o => o.Status == JobStatuses.Running).Sum(o => o.N), open.Where(o => o.Status == JobStatuses.Queued).Sum(o => o.N),
            recent.Where(r => r.Key == JobStatuses.Failed).Sum(r => r.N), recent.Where(r => r.Key == JobStatuses.Done).Sum(r => r.N), exceptions);
        return new SyncOverview(utcNow, worker, new SyncModeView(control.Mode, effective, control.PausedUntil, control.Reason, control.ModeChangedBy, control.ModeChangedAt),
            control, sources.OrderBy(s => Array.IndexOf(SyncSources.All, s.Kind)).ToList(), counts, views);
    }

    public static async Task<SyncJobsPage> JobsAsync(SyncDbContext db, string? status, string? hospital, string? source, int take, int skip, CancellationToken ct)
    {
        var q = db.Jobs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(j => j.Status == status);
        if (!string.IsNullOrWhiteSpace(hospital)) q = q.Where(j => j.HospitalSlug == hospital);
        if (!string.IsNullOrWhiteSpace(source)) q = q.Where(j => j.Source == source);
        var total = await q.CountAsync(ct);
        q = status == JobStatuses.Queued ? q.OrderBy(j => j.Priority).ThenByDescending(j => j.WeekStart).ThenBy(j => j.Id)
            : status == JobStatuses.Running ? q.OrderBy(j => j.StartedAt)
            : q.OrderByDescending(j => j.FinishedAt ?? j.StartedAt ?? j.QueuedAt).ThenByDescending(j => j.Id);
        var jobs = await q.Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);
        var byTrigger = await db.Jobs.AsNoTracking().Where(j => j.Status == JobStatuses.Queued).GroupBy(j => j.Trigger)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return new SyncJobsPage(total, jobs.Select(View).ToList(), byTrigger);
    }

    public static SyncJobView View(SyncJob j) => new(j.Id, j.HospitalSlug, j.ProjectId, j.Source, j.WeekStart, j.Trigger, j.Status, j.QueuedAt, j.StartedAt,
        j.FinishedAt, j.RowCount, j.Changed, j.Error, j.DurationMs, j.RequestId);

    /// <summary>A hospital's weeks, newest first: each report's state, for the drill-down.</summary>
    public static async Task<List<SyncWeekRow>> WeeksAsync(SyncDbContext db, string hospital, string? source, int weeks, DateTime utcNow, CancellationToken ct)
    {
        var cw = SyncWeeks.Sunday(utcNow.ToLocalTime());
        var from = cw.AddDays(-7 * Math.Clamp(weeks, 1, 156));
        var states = await db.States.AsNoTracking().Where(s => s.HospitalSlug == hospital && s.WeekStart >= from && (source == null || s.Source == source)).ToListAsync(ct);
        var open = await db.Jobs.AsNoTracking().Where(j => j.HospitalSlug == hospital && j.WeekStart >= from
            && (j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running)).Select(j => new { j.Source, j.WeekStart, j.Status }).ToListAsync(ct);
        var kinds = source is null ? SyncSources.All : [source];
        var rows = new List<SyncWeekRow>();
        for (var w = cw; w >= from; w = w.AddDays(-7))
            rows.Add(new SyncWeekRow(w, SyncWeeks.Title(w), kinds.Select(k =>
            {
                var s = states.FirstOrDefault(x => x.Source == k && x.WeekStart == w);
                var job = open.Where(x => x.Source == k && x.WeekStart == w).Select(x => x.Status).OrderByDescending(x => x == JobStatuses.Running).FirstOrDefault();
                return new SyncWeekCell(k, s?.Status, s?.RowCount ?? 0, s?.LastCheckedAt, s?.LastChangedAt, s?.Error, s?.Attempts ?? 0, s?.NextRetryAt, job);
            }).ToList()));
        return rows;
    }

    /// <summary>The (hospital, report, week)s whose last pull failed, newest failure first.</summary>
    public static Task<List<SyncState>> FailingAsync(SyncDbContext db, string? hospital, int take, CancellationToken ct) =>
        db.States.AsNoTracking().Where(s => s.Status == "Failed" && (hospital == null || s.HospitalSlug == hospital))
            .OrderByDescending(s => s.LastCheckedAt).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);

    public static Task<List<SyncControlLog>> ControlLogAsync(SyncDbContext db, string? scope, int take, CancellationToken ct) =>
        db.ControlLog.AsNoTracking().Where(l => scope == null || l.Scope == scope).OrderByDescending(l => l.Id).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);

    public static Task<List<SyncRunRequest>> RequestsAsync(SyncDbContext db, int take, CancellationToken ct) =>
        db.RunRequests.AsNoTracking().OrderByDescending(r => r.Id).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
}
