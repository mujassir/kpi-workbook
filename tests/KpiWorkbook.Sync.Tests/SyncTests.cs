using KpiWorkbook.Sync;
using KpiWorkbook.SyncData;

namespace KpiWorkbook.Sync.Tests;

using Key = (string Hospital, string Source, DateTime Week);

public sealed class PlannerTests
{
    // Wednesday 16 Dec 2026, 10:00 (server time = UTC here).
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0);
    private static readonly DateTime ThisWeek = new(2026, 12, 13);

    private static SyncHospitalControl Hospital(string slug = "al-rayan", string mode = SyncModes.Running) =>
        new() { ProjectId = "1", HospitalSlug = slug, Enabled = true, Mode = mode };

    private static SyncControl Control(Action<SyncControl>? set = null)
    {
        var c = new SyncControl { RecentWeeks = 4, BackfillWeeks = 52, BackfillFromHour = null, BackfillToHour = null, CurrentWeekMinutes = 30, RecentWeeksAtMinute = 120 };
        set?.Invoke(c);
        return c;
    }

    private static PlanResult Plan(SyncControl c, SyncHospitalControl[] hospitals, Dictionary<Key, SyncState>? states = null, HashSet<Key>? open = null,
        bool available = true, DateTime? now = null, Func<string, bool>? configured = null) =>
        SyncPlanner.Plan(new PlanInput(now ?? Now, now ?? Now, c, hospitals.Select(h => new PlanHospital(h, available)).ToList(), [],
            states ?? [], open ?? [], configured ?? (_ => true)));

    private static SyncState Done(string slug, string source, DateTime week, DateTime checkedAt) =>
        new() { HospitalSlug = slug, Source = source, WeekStart = week, Status = JobStatuses.Done, LastCheckedAt = checkedAt };

    [Fact]
    public void First_start_queues_the_current_week_the_recent_weeks_and_the_backfill()
    {
        var r = Plan(Control(), [Hospital()]);
        Assert.Equal(4 * 53, r.ToQueue.Count);
        Assert.Equal(4 * 53, r.BackfillTotal);
        Assert.Equal(0, r.BackfillDone);
        var adm = r.ToQueue.Where(j => j.Source == SyncSources.Admissions).OrderByDescending(j => j.WeekStart).ToList();
        Assert.Equal(ThisWeek, adm[0].WeekStart);
        Assert.Equal(JobTriggers.Rolling, adm[0].Trigger);
        Assert.All(adm.Skip(1).Take(4), j => Assert.Equal(JobTriggers.Recent, j.Trigger));
        Assert.All(adm.Skip(5), j => Assert.Equal(JobTriggers.Backfill, j.Trigger));
        Assert.Equal(ThisWeek.AddDays(-7 * 52), adm[^1].WeekStart);
        Assert.All(r.ToQueue, j => Assert.Equal(DayOfWeek.Sunday, j.WeekStart.DayOfWeek));
    }

    [Fact]
    public void Backfill_waits_for_its_window_and_stops_at_backfill_from()
    {
        var closed = Plan(Control(c => { c.BackfillFromHour = 22; c.BackfillToHour = 6; }), [Hospital()]);
        Assert.False(closed.WindowOpen);
        Assert.DoesNotContain(closed.ToQueue, j => j.Trigger == JobTriggers.Backfill);

        var h = Hospital();
        h.BackfillFrom = ThisWeek.AddDays(-7 * 10 + 3); // a Wednesday: its Sunday counts
        var r = Plan(Control(), [h]);
        Assert.Equal(ThisWeek.AddDays(-70), r.ToQueue.Min(j => j.WeekStart));
    }

    [Fact]
    public void Settled_weeks_are_not_pulled_again_and_the_current_week_follows_its_interval()
    {
        var states = new Dictionary<Key, SyncState>();
        foreach (var s in SyncSources.All)
            for (var w = 0; w <= 52; w++)
                states[("al-rayan", s, ThisWeek.AddDays(-7 * w))] = Done("al-rayan", s, ThisWeek.AddDays(-7 * w), Now.AddMinutes(-10));
        var r = Plan(Control(), [Hospital()], states);
        Assert.Empty(r.ToQueue);
        Assert.Equal(r.BackfillTotal, r.BackfillDone);
        Assert.Equal(Now.AddMinutes(20), r.NextCurrentWeekRun);

        // 31 minutes later the current week is due again; the recent weeks wait for 02:00 tomorrow.
        r = Plan(Control(), [Hospital()], states, now: Now.AddMinutes(21));
        Assert.Equal(4, r.ToQueue.Count);
        Assert.All(r.ToQueue, j => Assert.Equal((ThisWeek, JobTriggers.Rolling), (j.WeekStart, j.Trigger)));

        // After 02:00 the next day the recent weeks are due.
        r = Plan(Control(), [Hospital()], states, now: new DateTime(2026, 12, 17, 2, 5, 0));
        Assert.Equal(4 * 4, r.ToQueue.Count(j => j.Trigger == JobTriggers.Recent));
        Assert.DoesNotContain(r.ToQueue, j => j.Trigger == JobTriggers.Backfill);
    }

    [Fact]
    public void Failed_weeks_wait_for_their_retry_and_open_jobs_are_not_queued_twice()
    {
        var week = ThisWeek.AddDays(-7 * 20);
        var states = new Dictionary<Key, SyncState>
        {
            [("al-rayan", SyncSources.Ssi, week)] = new() { Status = JobStatuses.Failed, NextRetryAt = Now.AddMinutes(5), Attempts = 3 },
        };
        var open = new HashSet<Key> { ("al-rayan", SyncSources.Admissions, ThisWeek) };
        var r = Plan(Control(), [Hospital()], states, open);
        Assert.DoesNotContain(r.ToQueue, j => j.Source == SyncSources.Ssi && j.WeekStart == week);
        Assert.DoesNotContain(r.ToQueue, j => j.Source == SyncSources.Admissions && j.WeekStart == ThisWeek);

        states[("al-rayan", SyncSources.Ssi, week)].NextRetryAt = Now.AddMinutes(-1);
        r = Plan(Control(), [Hospital()], states, open);
        Assert.Contains(r.ToQueue, j => j.Source == SyncSources.Ssi && j.WeekStart == week && j.Trigger == JobTriggers.Backfill);
    }

    [Fact]
    public void Paused_stopped_disabled_and_unavailable_hospitals_and_reports_queue_nothing()
    {
        Assert.Empty(Plan(Control(c => c.Mode = SyncModes.Paused), [Hospital()]).ToQueue);
        Assert.Empty(Plan(Control(c => c.Mode = SyncModes.Stopped), [Hospital()]).ToQueue);
        Assert.Empty(Plan(Control(), [Hospital(mode: SyncModes.Paused)]).ToQueue);
        Assert.Empty(Plan(Control(), [Hospital()], available: false).ToQueue);
        var off = Hospital();
        off.Enabled = false;
        Assert.Empty(Plan(Control(), [off]).ToQueue);

        // A pause whose "until" has passed is over.
        Assert.NotEmpty(Plan(Control(c => { c.Mode = SyncModes.Paused; c.PausedUntil = Now.AddMinutes(-1); }), [Hospital()]).ToQueue);

        // SSI turned off for the hospital, or a report with no procedure configured.
        var noSsi = Hospital();
        noSsi.SsiOn = false;
        Assert.DoesNotContain(Plan(Control(), [noSsi]).ToQueue, j => j.Source == SyncSources.Ssi);
        Assert.DoesNotContain(Plan(Control(), [Hospital()], configured: k => k != SyncSources.Cancellations).ToQueue, j => j.Source == SyncSources.Cancellations);
    }

    [Fact]
    public void Dispatch_runs_one_job_per_hospital_up_to_the_limit_in_priority_order()
    {
        var a = Hospital("a");
        var b = Hospital("b");
        var c = Hospital("c");
        var jobs = new List<SyncJob>
        {
            SyncPlanner.Job(a, SyncSources.Admissions, ThisWeek.AddDays(-70), JobTriggers.Backfill, Now),
            SyncPlanner.Job(a, SyncSources.Approvals, ThisWeek, JobTriggers.Rolling, Now),
            SyncPlanner.Job(b, SyncSources.Ssi, ThisWeek.AddDays(-7), JobTriggers.Request, Now),
            SyncPlanner.Job(b, SyncSources.Ssi, ThisWeek, JobTriggers.Rolling, Now),
            SyncPlanner.Job(c, SyncSources.Ssi, ThisWeek, JobTriggers.Rolling, Now),
        };
        var start = SyncPlanner.Dispatch(jobs, new HashSet<string>(), 2, _ => true);
        Assert.Equal(2, start.Count);
        Assert.Equal(("b", JobTriggers.Request), (start[0].HospitalSlug, start[0].Trigger));
        Assert.Equal(("a", JobTriggers.Rolling), (start[1].HospitalSlug, start[1].Trigger));

        // A hospital already running a job waits; a hospital whose breaker is open is skipped.
        start = SyncPlanner.Dispatch(jobs, new HashSet<string> { "b" }, 4, j => j.HospitalSlug != "c");
        Assert.Equal(["a"], start.Select(j => j.HospitalSlug));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 8)]
    [InlineData(7, 60)]
    [InlineData(40, 60)]
    public void Retries_back_off_to_the_cap(int attempts, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), SyncPlanner.RetryAfter(attempts, 60));
}

public sealed class CodecTests
{
    private static List<SyncResultSet> Sample() =>
    [
        new(["AdmissionRequestNo", "AdmissionRequestDate", "Clinic Name", "Admitted From ER", "Mixed"],
        [
            [SyncResultSets.Normalize(1001), SyncResultSets.Normalize(new DateTime(2026, 12, 13, 9, 30, 0)), "Surgery", SyncResultSets.Normalize(true), "text"],
            [SyncResultSets.Normalize(1002L), SyncResultSets.Normalize(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero)), null, false, SyncResultSets.Normalize(new DateTime(2026, 1, 2))],
            [SyncResultSets.Normalize(12.5m), SyncResultSets.Normalize(DBNull.Value), "Ortho", null, SyncResultSets.Normalize(3)],
        ]),
        new(["AdmissionRequestNo", "Category"], [["1001", "Medical necessity"]]),
    ];

    [Fact]
    public void Values_come_back_in_the_types_the_excel_reader_gives()
    {
        var back = SyncResultSets.Deserialize(SyncResultSets.Serialize(Sample()));
        Assert.Equal(2, back.Count);
        var r = back[0].Rows;
        Assert.Equal(1001d, r[0][0]);
        Assert.Equal(new DateTime(2026, 12, 13, 9, 30, 0), r[0][1]);
        Assert.Equal("Surgery", r[0][2]);
        Assert.Equal(true, r[0][3]);
        Assert.Equal(new DateTime(2026, 12, 14), r[1][1]);
        Assert.Null(r[1][2]);
        Assert.Equal(12.5d, r[2][0]);
        Assert.Null(r[2][1]);
        // A column of mixed types keeps each value's own type.
        Assert.Equal("text", r[0][4]);
        Assert.Equal(new DateTime(2026, 1, 2), r[1][4]);
        Assert.Equal(3d, r[2][4]);
        Assert.Equal(Sample()[0].Columns, back[0].Columns);
    }

    [Fact]
    public void The_hash_is_stable_and_follows_any_change()
    {
        var a = SyncResultSets.Hash(SyncResultSets.Serialize(Sample()));
        Assert.Equal(a, SyncResultSets.Hash(SyncResultSets.Serialize(Sample())));
        Assert.Equal(a, SyncResultSets.Hash(SyncResultSets.Serialize(SyncResultSets.Deserialize(SyncResultSets.Serialize(Sample())))));
        var changed = Sample();
        changed[0].Rows[2][2] = "Orthopaedics";
        Assert.NotEqual(a, SyncResultSets.Hash(SyncResultSets.Serialize(changed)));

        var week = SyncResultSets.WeekHash([("ssi", "1"), ("admissions", "2")]);
        Assert.Equal(week, SyncResultSets.WeekHash([("admissions", "2"), ("ssi", "1")]));
        Assert.NotEqual(week, SyncResultSets.WeekHash([("admissions", "2")]));
        Assert.Equal(3, SyncResultSets.RowCount(Sample()));
    }
}

public sealed class ContractTests
{
    private static SyncResultSet Set(string[] cols, int rows = 1) => new(cols, Enumerable.Range(0, rows).Select(_ => new object?[cols.Length]).ToList());

    [Fact]
    public void Admissions_and_approvals_need_the_columns_the_parsers_read()
    {
        Assert.Null(SyncContract.Check(SyncSources.Admissions, [Set(["AdmissionRequestNo", "AdmissionRequestDate", "clinic name", "Admitted From ER", "PatientName"])]));
        var e = SyncContract.Check(SyncSources.Admissions, [Set(["AdmissionRequestNo", "AdmissionRequestDate", "Clinic Name"])]);
        Assert.Contains("Admitted From ER", e);
        Assert.NotNull(SyncContract.Check(SyncSources.Admissions, []));

        Assert.Null(SyncContract.Check(SyncSources.Approvals, [Set(["ApprovalStatus", "ApprovalType", "Clinic Name"])]));
        Assert.Null(SyncContract.Check(SyncSources.Approvals, [Set(["ApprovalStatus", "ApprovalType", "Clinic Name"]), Set(["AdmissionRequestNo", "Category"])]));
        Assert.Contains("ApprovalType", SyncContract.Check(SyncSources.Approvals, [Set(["ApprovalStatus", "Clinic Name"])]));
        Assert.Contains("Category", SyncContract.Check(SyncSources.Approvals, [Set(["ApprovalStatus", "ApprovalType", "Clinic Name"]), Set(["AdmissionRequestNo"])]));
    }

    [Fact]
    public void Cancellations_take_either_layout_and_ssi_needs_thirty_columns_with_a_date_in_b()
    {
        Assert.Null(SyncContract.Check(SyncSources.Cancellations, [Set(["DATE", "FILE NUMBER", "Canceled Reason", "SURGEON"])]));
        Assert.Null(SyncContract.Check(SyncSources.Cancellations, [Set(["DATE", "B", "C", "D", "E", "F", "G", "H", "I"])]));
        Assert.NotNull(SyncContract.Check(SyncSources.Cancellations, [Set(["When", "Who"])]));

        var cols = Enumerable.Range(1, 30).Select(i => $"C{i}").ToArray();
        var row = new object?[30];
        row[0] = 1d; row[1] = new DateTime(2026, 12, 13);
        Assert.Null(SyncContract.Check(SyncSources.Ssi, [new SyncResultSet(cols, [row])]));
        row[1] = "13/12/2026";
        Assert.NotNull(SyncContract.Check(SyncSources.Ssi, [new SyncResultSet(cols, [row])]));
        Assert.Contains("30", SyncContract.Check(SyncSources.Ssi, [Set(cols[..12])]));
        Assert.False(SyncContract.HasHeader(SyncSources.Ssi));
    }
}

public sealed class SecretsAndRulesTests
{
    [Fact]
    public void Connection_strings_and_their_parts_are_masked()
    {
        const string cs = "Server=his-db01\\SQL2019,1433;Database=Hosp_Rayan;User Id=kpi_reader;Password=S3cr3t!;Encrypt=True";
        var m = SyncSecrets.Mask($"Login failed: {cs}");
        Assert.DoesNotContain("S3cr3t!", m);
        Assert.DoesNotContain("kpi_reader", m);
        Assert.DoesNotContain("his-db01", m);
        Assert.Contains("Encrypt=True", m);

        var parts = SyncSecrets.Parts(cs).ToList();
        var m2 = SyncSecrets.Mask("A network-related error occurred while connecting to his-db01 (Hosp_Rayan) as kpi_reader", parts);
        Assert.DoesNotContain("his-db01", m2);
        Assert.DoesNotContain("Hosp_Rayan", m2);
        Assert.DoesNotContain("kpi_reader", m2);
    }

    [Fact]
    public void The_fingerprint_groups_the_same_error_whatever_its_numbers()
    {
        var a = SyncSecrets.Fingerprint("SqlException", "SourcePuller", "Timeout after 120 s on week 2026-12-13 for job 4411");
        var b = SyncSecrets.Fingerprint("SqlException", "SourcePuller", "Timeout after 90 s on week 2026-11-29 for job 17");
        var c = SyncSecrets.Fingerprint("SqlException", "SourcePuller", "Login failed for user 'x'");
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.NotEqual(a, SyncSecrets.Fingerprint("SqlException", "SyncWorker", "Timeout after 120 s on week 2026-12-13 for job 4411"));
    }

    [Fact]
    public void The_global_mode_wins_over_the_hospitals_and_pauses_end_on_their_own()
    {
        var now = new DateTime(2026, 12, 16, 10, 0, 0);
        var c = new SyncControl { Mode = SyncModes.Running };
        var h = new SyncHospitalControl { HospitalSlug = "a", Enabled = true, Mode = SyncModes.Running };
        Assert.True(SyncEffective.Pulls(c, h, null, SyncSources.Ssi, now));
        c.Mode = SyncModes.Paused;
        Assert.False(SyncEffective.Pulls(c, h, null, SyncSources.Ssi, now));
        c.PausedUntil = now.AddSeconds(-1);
        Assert.Equal(SyncModes.Running, SyncEffective.Mode(c, now));
        Assert.True(SyncEffective.Pulls(c, h, null, SyncSources.Ssi, now));
        Assert.False(SyncEffective.Pulls(c, h, new SyncSourceControl { Kind = SyncSources.Ssi, Enabled = false }, SyncSources.Ssi, now));
        h.Mode = SyncModes.Paused;
        h.PausedUntil = now.AddHours(1);
        Assert.False(SyncEffective.Pulls(c, h, null, SyncSources.Ssi, now));
        Assert.True(SyncEffective.Pulls(c, h, null, SyncSources.Ssi, now.AddHours(2)));
    }

    [Theory]
    [InlineData(22, 6, 23, true)]
    [InlineData(22, 6, 3, true)]
    [InlineData(22, 6, 6, false)]
    [InlineData(22, 6, 14, false)]
    [InlineData(1, 5, 2, true)]
    [InlineData(1, 5, 5, false)]
    public void The_backfill_window_may_wrap_midnight(int from, int to, int hour, bool open) =>
        Assert.Equal(open, SyncEffective.BackfillWindowOpen(new SyncControl { BackfillFromHour = from, BackfillToHour = to }, new DateTime(2026, 12, 16, hour, 0, 0)));

    [Fact]
    public void Weeks_run_sunday_to_saturday()
    {
        Assert.Equal(new DateTime(2026, 12, 13), SyncWeeks.Sunday(new DateTime(2026, 12, 19, 23, 0, 0)));
        Assert.Equal(new DateTime(2026, 12, 13), SyncWeeks.Sunday(new DateTime(2026, 12, 13)));
        Assert.Equal("Week 13-19 Dec 2026", SyncWeeks.Title(new DateTime(2026, 12, 13)));
        Assert.Equal(1, SyncLimits.MaxParallelHospitals.Min);
        Assert.NotNull(SyncLimits.MaxParallelHospitals.Check(9));
        Assert.Null(SyncLimits.MaxParallelHospitals.Check(8));
    }
}
