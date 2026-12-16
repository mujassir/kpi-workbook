using KpiWorkbook.SyncData;

namespace KpiWorkbook.Sync;

/// <summary>A hospital the planner may pull: its settings, and whether its database can be used now (known in STP_Project, not failing).</summary>
public sealed record PlanHospital(SyncHospitalControl Control, bool Available);

public sealed record PlanInput(
    DateTime UtcNow,
    DateTime LocalNow,
    SyncControl Control,
    IReadOnlyList<PlanHospital> Hospitals,
    IReadOnlyList<SyncSourceControl> Sources,
    IReadOnlyDictionary<(string Hospital, string Source, DateTime Week), SyncState> States,
    IReadOnlySet<(string Hospital, string Source, DateTime Week)> Open,
    Func<string, bool> SourceConfigured);

public sealed record PlanResult(List<SyncJob> ToQueue, int BackfillDone, int BackfillTotal, bool WindowOpen, DateTime? NextCurrentWeekRun, DateTime NextRecentWeeksRun);

/// <summary>
/// What to pull now, from the settings and where each (hospital, report, week) stands. No I/O, so it is tested alone.
/// <list type="bullet">
/// <item><b>Rolling</b>: the current week, every CurrentWeekMinutes.</item>
/// <item><b>Recent</b>: the last RecentWeeks closed weeks, once a day after RecentWeeksAt; a recent week never pulled is pulled at once.</item>
/// <item><b>Backfill</b>: older weeks back to BackfillWeeks (or the hospital's BackfillFrom) that were never pulled, newest first, in the backfill window.
/// Once pulled, a week is settled: it is pulled again only on request.</item>
/// <item>A week whose last pull failed waits for its NextRetryAt.</item>
/// </list>
/// </summary>
public static class SyncPlanner
{
    public static PlanResult Plan(PlanInput i)
    {
        var c = i.Control;
        var cw = SyncWeeks.Sunday(i.LocalNow);
        var window = SyncEffective.BackfillWindowOpen(c, i.LocalNow);
        // The latest daily run time of the recent weeks, as a UTC instant.
        var todayRun = i.LocalNow.Date.AddMinutes(c.RecentWeeksAtMinute);
        var lastRunLocal = i.LocalNow >= todayRun ? todayRun : todayRun.AddDays(-1);
        var lastRecentRun = i.UtcNow - (i.LocalNow - lastRunLocal);
        var nextRecentRun = lastRecentRun.AddDays(1);
        var queue = new List<SyncJob>();
        int done = 0, total = 0;
        DateTime? nextCurrent = null;

        foreach (var h in i.Hospitals)
        foreach (var kind in SyncSources.All)
        {
            var hc = h.Control;
            var sc = i.Sources.FirstOrDefault(s => s.Kind == kind);
            if (!SyncEffective.Pulls(c, hc, sc, kind, i.UtcNow) || !i.SourceConfigured(kind)) continue;
            var from = cw.AddDays(-7 * c.BackfillWeeks);
            if (hc.BackfillFrom is { } bf && SyncWeeks.Sunday(bf) > from) from = SyncWeeks.Sunday(bf);

            for (var w = cw; w >= from; w = w.AddDays(-7))
            {
                var key = (hc.HospitalSlug, kind, w);
                i.States.TryGetValue(key, out var st);
                total++;
                if (st?.Status == "Done") done++;
                if (w == cw && st?.LastCheckedAt is { } lc)
                {
                    var next = lc.AddMinutes(c.CurrentWeekMinutes);
                    if (nextCurrent is null || next < nextCurrent) nextCurrent = next;
                }
                if (!h.Available || i.Open.Contains(key)) continue;
                if (st is { Status: "Failed", NextRetryAt: { } retry } && retry > i.UtcNow) continue;

                var weeksBack = (int)((cw - w).TotalDays / 7);
                string? trigger = null;
                if (weeksBack == 0)
                {
                    if (st?.LastCheckedAt is not { } checkedAt || checkedAt <= i.UtcNow.AddMinutes(-c.CurrentWeekMinutes) || st.Status == "Failed")
                        trigger = JobTriggers.Rolling;
                }
                else if (weeksBack <= c.RecentWeeks)
                {
                    if (st?.LastCheckedAt is not { } checkedAt || checkedAt < lastRecentRun || st.Status == "Failed")
                        trigger = JobTriggers.Recent;
                }
                else if (window && (st is null || st.Status == "Failed"))
                    trigger = JobTriggers.Backfill;

                if (trigger is not null) queue.Add(Job(hc, kind, w, trigger, i.UtcNow));
            }
        }
        return new PlanResult(queue, done, total, window, nextCurrent, nextRecentRun);
    }

    public static SyncJob Job(SyncHospitalControl h, string kind, DateTime week, string trigger, DateTime utcNow, long? requestId = null) => new()
    {
        HospitalSlug = h.HospitalSlug, ProjectId = h.ProjectId, Source = kind, WeekStart = week, Trigger = trigger,
        Priority = JobTriggers.Priority(trigger), Status = JobStatuses.Queued, QueuedAt = utcNow, RequestId = requestId,
    };

    /// <summary>
    /// The queued jobs to start now: in queue order (request, rolling, recent, backfill; newest week first), one at a time
    /// per hospital and at most MaxParallelHospitals hospitals at once.
    /// </summary>
    public static List<SyncJob> Dispatch(IEnumerable<SyncJob> queued, IReadOnlySet<string> busyHospitals, int maxParallel, Func<SyncJob, bool> canRun)
    {
        var busy = new HashSet<string>(busyHospitals, StringComparer.OrdinalIgnoreCase);
        var start = new List<SyncJob>();
        foreach (var j in queued.OrderBy(j => j.Priority).ThenByDescending(j => j.WeekStart).ThenBy(j => j.Id))
        {
            if (busy.Count >= maxParallel) break;
            if (busy.Contains(j.HospitalSlug) || !canRun(j)) continue;
            busy.Add(j.HospitalSlug);
            start.Add(j);
        }
        return start;
    }

    /// <summary>How long to wait after the n-th failure in a row: 1, 2, 4 … minutes, at most <paramref name="maxMinutes"/>.</summary>
    public static TimeSpan RetryAfter(int attempts, int maxMinutes) =>
        TimeSpan.FromMinutes(Math.Min(maxMinutes, Math.Pow(2, Math.Clamp(attempts - 1, 0, 16))));
}
