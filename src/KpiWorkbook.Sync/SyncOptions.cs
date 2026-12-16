using KpiWorkbook.SyncData;

namespace KpiWorkbook.Sync;

/// <summary>
/// The sync service's appsettings. The hospitals to sync are not here: the group admin picks them in the KPI app
/// (sync.HospitalControl). Defaults are only the first values of the settings the group admin changes there.
/// </summary>
public sealed class SyncOptions
{
    public GroupDbOptions GroupDb { get; set; } = new();
    /// <summary>The report procedures, by kind: admissions, approvals, cancellations, ssi.</summary>
    public Dictionary<string, SourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DefaultsOptions Defaults { get; set; } = new();
    public WorkerOptions Worker { get; set; } = new();
    public UiOptions Ui { get; set; } = new();
}

public sealed class GroupDbOptions
{
    /// <summary>The HIS group database (from env or secrets, never in git).</summary>
    public string ConnectionString { get; set; } = "";
    /// <summary>The table of hospital projects and their connection strings.</summary>
    public string ProjectTable { get; set; } = "STP_Project";
    public ProjectColumns Columns { get; set; } = new();
    /// <summary>Added to every hospital connection string from STP_Project, e.g. "ApplicationIntent=ReadOnly;TrustServerCertificate=True".</summary>
    public string? HospitalConnectionAppend { get; set; } = "ApplicationIntent=ReadOnly";
    public int RefreshMinutes { get; set; } = 60;
}

/// <summary>STP_Project's column names (blank = the table has none).</summary>
public sealed class ProjectColumns
{
    public string ProjectId { get; set; } = "ProjectId";
    public string? SetupId { get; set; } = "SetupId";
    public string? Name { get; set; } = "ProjectName";
    public string ConnectionString { get; set; } = "ConnectionString";
}

public sealed class SourceOptions
{
    /// <summary>The stored procedure, e.g. "dbo.rpt_ConsolidatedAdmissionRequests".</summary>
    public string Procedure { get; set; } = "";
    /// <summary>
    /// Parameter name → value. Values: {From} (the week's Sunday), {To} (its Saturday), {ToExclusive} (the next Sunday),
    /// {ProjectId}, {SetupId}, or a literal.
    /// </summary>
    public Dictionary<string, string> Parameters { get; set; } = new() { ["@FromDate"] = "{From}", ["@ToDate"] = "{To}" };
    public int CommandTimeoutSec { get; set; } = 120;
}

public sealed class DefaultsOptions
{
    public int CurrentWeekMinutes { get; set; } = 30;
    public int RecentWeeks { get; set; } = 4;
    /// <summary>"HH:mm", server local time.</summary>
    public string RecentWeeksAt { get; set; } = "02:00";
    public int BackfillWeeks { get; set; } = 52;
    /// <summary>"22-6" (from 22:00 to 06:00) or "any".</summary>
    public string BackfillWindow { get; set; } = "22-6";
    public int MaxParallelHospitals { get; set; } = 4;

    public SyncControl ToControl()
    {
        var c = new SyncControl
        {
            CurrentWeekMinutes = CurrentWeekMinutes, RecentWeeks = RecentWeeks, BackfillWeeks = BackfillWeeks, MaxParallelHospitals = MaxParallelHospitals,
            RecentWeeksAtMinute = TimeOnly.TryParse(RecentWeeksAt, out var t) ? t.Hour * 60 + t.Minute : 120,
        };
        var parts = BackfillWindow.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length == 2 && int.TryParse(parts[0], out var f) && int.TryParse(parts[1], out var to) && f is >= 0 and <= 23 && to is >= 0 and <= 23)
            (c.BackfillFromHour, c.BackfillToHour) = (f, to);
        else (c.BackfillFromHour, c.BackfillToHour) = (null, null);
        return c;
    }
}

public sealed class WorkerOptions
{
    public int TickSeconds { get; set; } = 15;
    /// <summary>Finished jobs and requests are kept this many days.</summary>
    public int JobRetentionDays { get; set; } = 30;
    /// <summary>How long a hospital whose database cannot be reached is left alone before trying again.</summary>
    public int BreakerMinutes { get; set; } = 5;
    /// <summary>The longest wait before retrying a failed week, in minutes (the wait doubles with each failure).</summary>
    public int MaxRetryMinutes { get; set; } = 60;
}

public sealed class UiOptions
{
    /// <summary>When set, the status pages ask for it (HTTP Basic, any user name). Blank: rely on the network or IIS Windows auth.</summary>
    public string? Password { get; set; }
}
