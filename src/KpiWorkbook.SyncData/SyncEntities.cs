namespace KpiWorkbook.SyncData;

// The HIS sync's tables, schema "sync". The sync service pulls each hospital's four report procedures week by week and
// keeps the latest result of each (Snapshot), with the state of every (hospital, report, week) and a row per pull (SyncJob).
// The KPI app turns snapshots into weeks, and the group admin's page there writes the settings (Control, HospitalControl,
// SourceControl, with ControlLog) and one-off requests (RunRequest). The two services never call each other: these tables
// are the whole interface. Hospitals are keyed by the KPI hospital's slug; HospitalControl maps HIS ProjectId → slug.

/// <summary>The four reports, by the KPI app's file kinds.</summary>
public static class SyncSources
{
    public const string Admissions = "admissions", Approvals = "approvals", Cancellations = "cancellations", Ssi = "ssi";
    public static readonly string[] All = [Admissions, Approvals, Cancellations, Ssi];

    public static string Label(string kind) => kind switch
    {
        Admissions => "Consolidated Admission Requests",
        Approvals => "Approval Desk",
        Cancellations => "Same-day cancellations",
        Ssi => "SSI report",
        _ => kind,
    };
}

public static class SyncModes
{
    public const string Running = "Running", Paused = "Paused", Stopped = "Stopped";
}

public static class JobStatuses
{
    public const string Queued = "Queued", Running = "Running", Done = "Done", Failed = "Failed", Cancelled = "Cancelled";
}

public static class JobTriggers
{
    public const string Request = "request", Rolling = "rolling", Recent = "recent", Backfill = "backfill";

    /// <summary>Lower runs first.</summary>
    public static int Priority(string trigger) => trigger switch { Request => 0, Rolling => 1, Recent => 2, _ => 3 };
}

public static class RequestKinds
{
    public const string Run = "run", Backfill = "backfill", RetryFailed = "retry-failed", RefreshHospitals = "refresh-hospitals", CancelRunning = "cancel-running";
    public static readonly string[] All = [Run, Backfill, RetryFailed, RefreshHospitals, CancelRunning];
}

/// <summary>
/// The whole sync's settings: row 1. Row 0 holds the defaults from the sync service's appsettings, written on each of
/// its starts: row 1 starts as a copy, and "Reset to defaults" copies row 0 again.
/// </summary>
public class SyncControl
{
    public int Id { get; set; } = 1;
    /// <summary>Running, Paused (no new jobs; running ones finish) or Stopped (running jobs cancelled, queue cleared).</summary>
    public string Mode { get; set; } = SyncModes.Running;
    /// <summary>A pause or stop that ends on its own at this time (UTC).</summary>
    public DateTime? PausedUntil { get; set; }
    public string? Reason { get; set; }
    public string? ModeChangedBy { get; set; }
    public DateTime? ModeChangedAt { get; set; }
    /// <summary>Off: the sync keeps pulling, but the KPI app does not change weeks until it is on again.</summary>
    public bool ApplyToDashboards { get; set; } = true;
    /// <summary>How often the current week is pulled again, in minutes.</summary>
    public int CurrentWeekMinutes { get; set; } = 30;
    /// <summary>How many closed weeks are pulled again each night.</summary>
    public int RecentWeeks { get; set; } = 4;
    /// <summary>When the recent weeks are pulled, minutes after midnight (server local time).</summary>
    public int RecentWeeksAtMinute { get; set; } = 120;
    /// <summary>How many weeks back the backfill goes.</summary>
    public int BackfillWeeks { get; set; } = 52;
    /// <summary>The hours the backfill may run (server local time, from ≤ hour &lt; to, may wrap midnight); both null = any time.</summary>
    public int? BackfillFromHour { get; set; } = 22;
    public int? BackfillToHour { get; set; } = 6;
    public int MaxParallelHospitals { get; set; } = 4;
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>A hospital to sync: the HIS project (STP_Project) and the KPI hospital it feeds, with its own settings.</summary>
public class SyncHospitalControl
{
    /// <summary>STP_Project's ProjectId, as text.</summary>
    public string ProjectId { get; set; } = "";
    /// <summary>The KPI hospital's slug.</summary>
    public string HospitalSlug { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>Running or Paused. New hospitals start Paused.</summary>
    public string Mode { get; set; } = SyncModes.Paused;
    public DateTime? PausedUntil { get; set; }
    public string? Reason { get; set; }
    public string? ModeChangedBy { get; set; }
    public DateTime? ModeChangedAt { get; set; }
    public bool AdmissionsOn { get; set; } = true;
    public bool ApprovalsOn { get; set; } = true;
    public bool CancellationsOn { get; set; } = true;
    public bool SsiOn { get; set; } = true;
    public bool ApplyToDashboards { get; set; } = true;
    /// <summary>The first week this hospital is backfilled from (a Sunday), when later than the global backfill.</summary>
    public DateTime? BackfillFrom { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public bool SourceOn(string kind) => kind switch
    {
        SyncSources.Admissions => AdmissionsOn,
        SyncSources.Approvals => ApprovalsOn,
        SyncSources.Cancellations => CancellationsOn,
        SyncSources.Ssi => SsiOn,
        _ => false,
    };
}

/// <summary>A report's settings for every hospital.</summary>
public class SyncSourceControl
{
    public string Kind { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int CommandTimeoutSec { get; set; } = 120;
    /// <summary>The timeout from the sync service's appsettings, for "Reset to defaults".</summary>
    public int DefaultCommandTimeoutSec { get; set; } = 120;
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Who changed which sync setting, from what to what.</summary>
public class SyncControlLog
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string UserName { get; set; } = "";
    /// <summary>"global", "hospital:{projectId}" or "source:{kind}".</summary>
    public string Scope { get; set; } = "";
    public string Setting { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
}

/// <summary>A one-off action asked for in the KPI app; the worker does it on its next tick and sets DoneAt and Result.</summary>
public class SyncRunRequest
{
    public long Id { get; set; }
    /// <summary>run, backfill, retry-failed, refresh-hospitals or cancel-running.</summary>
    public string Kind { get; set; } = "";
    public string? HospitalSlug { get; set; }
    public string? Source { get; set; }
    /// <summary>The first and last week (Sundays) for run; null = the current week.</summary>
    public DateTime? FromWeek { get; set; }
    public DateTime? ToWeek { get; set; }
    public string RequestedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public string? Result { get; set; }
}

/// <summary>What the worker is doing: one row (Id 1), written every tick.</summary>
public class SyncWorkerStatus
{
    public int Id { get; set; } = 1;
    /// <summary>The mode in effect (Running, Paused, Stopped), after a pause that has ended.</summary>
    public string State { get; set; } = SyncModes.Running;
    public DateTime StartedAt { get; set; }
    /// <summary>The heartbeat: older than 2 minutes = offline.</summary>
    public DateTime LastTickAt { get; set; }
    public string? Machine { get; set; }
    public string? AppVersion { get; set; }
    public int BackfillDone { get; set; }
    public int BackfillTotal { get; set; }
    public bool BackfillWindowOpen { get; set; }
    public DateTime? LastDirectoryRefreshAt { get; set; }
    public string? DirectoryError { get; set; }
    public DateTime? NextCurrentWeekRun { get; set; }
    public DateTime? NextRecentWeeksRun { get; set; }
    /// <summary>Hospital problems as JSON: [{ hospital, projectId, message, until }].</summary>
    public string? ProblemsJson { get; set; }
    /// <summary>Log entries the exception log could not store (its database was unreachable) since the start.</summary>
    public int DroppedLogEntries { get; set; }
}

/// <summary>A project of STP_Project, without its connection string: the KPI app's list to pick hospitals from.</summary>
public class SyncHisProject
{
    public string ProjectId { get; set; } = "";
    public string? SetupId { get; set; }
    public string? Name { get; set; }
    /// <summary>The last directory refresh that found it.</summary>
    public DateTime SeenAt { get; set; }
}

/// <summary>Where one (hospital, report, week) stands.</summary>
public class SyncState
{
    public long Id { get; set; }
    public string HospitalSlug { get; set; } = "";
    public string Source { get; set; } = "";
    /// <summary>Sunday of the week.</summary>
    public DateTime WeekStart { get; set; }
    /// <summary>Done (pulled at least once) or Failed (the last pull failed).</summary>
    public string Status { get; set; } = "";
    public string? Hash { get; set; }
    public int RowCount { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? LastChangedAt { get; set; }
    /// <summary>Failed pulls in a row.</summary>
    public int Attempts { get; set; }
    public DateTime? NextRetryAt { get; set; }
    public string? Error { get; set; }
    public long? LastJobId { get; set; }
}

/// <summary>The latest result of one (hospital, report, week): the procedure's result sets, as the Excel export's sheets.</summary>
public class SyncSnapshot
{
    public string HospitalSlug { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTime WeekStart { get; set; }
    /// <summary>The result sets (see <see cref="SyncResultSets"/>).</summary>
    public string ResultSetsJson { get; set; } = "";
    public string Hash { get; set; } = "";
    public int RowCount { get; set; }
    public DateTime PulledAt { get; set; }
}

/// <summary>One pull of one (hospital, report, week).</summary>
public class SyncJob
{
    public long Id { get; set; }
    public string HospitalSlug { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTime WeekStart { get; set; }
    /// <summary>request, rolling, recent or backfill.</summary>
    public string Trigger { get; set; } = "";
    public int Priority { get; set; }
    public string Status { get; set; } = JobStatuses.Queued;
    public DateTime QueuedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int? RowCount { get; set; }
    public bool? Changed { get; set; }
    public string? Error { get; set; }
    public int? DurationMs { get; set; }
    public long? RequestId { get; set; }
}

/// <summary>A warning or exception of the sync service (the exception log).</summary>
public class SyncErrorLog
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string Level { get; set; } = "";
    public string Component { get; set; } = "";
    public string? HospitalSlug { get; set; }
    public string? Source { get; set; }
    public DateTime? WeekStart { get; set; }
    public long? JobId { get; set; }
    public string? ExceptionType { get; set; }
    public string Message { get; set; } = "";
    public string? StackTrace { get; set; }
    public string? Inner { get; set; }
    public int? SqlErrorNumber { get; set; }
    public string Fingerprint { get; set; } = "";
    public string? MachineName { get; set; }
}
