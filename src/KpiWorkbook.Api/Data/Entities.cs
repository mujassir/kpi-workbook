namespace KpiWorkbook.Api.Data;

// OR Performance Dashboard: the weekly OR KPIs of each hospital (ORT001 DDS KPI specification v1.0), from three
// source files: admission requests, the Approval Desk report and the same-day cancellation form. Each import is one
// week of one hospital (the master row) holding the rows of its three source files. The KPIs are calculated when a
// file, the week or the settings change, and the result is kept on the week (ResultJson).

/// <summary>A hospital of the group. Every week belongs to one; the KPI definitions, clinic lists and rules are shared.</summary>
public class Hospital
{
    public Guid Id { get; set; }
    /// <summary>Used in links, e.g. "al-suwaidi".</summary>
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    /// <summary>The OR rooms counted for utilisation (C13), as the admissions file writes OR Room, comma-separated. Blank = utilisation not calculated.</summary>
    public string? OrRooms { get; set; }
    /// <summary>Staffed session of each OR room, "HH:mm".</summary>
    public string? SessionStart { get; set; }
    public string? SessionEnd { get; set; }
    /// <summary>Days the ORs are staffed, 0 = Sunday … 6 = Saturday, comma-separated.</summary>
    public string? WorkingDays { get; set; }
}

/// <summary>One imported week: a title, the reporting week and the three source files.</summary>
public class KpiWeek
{
    public Guid Id { get; set; }
    public Guid HospitalId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>Sunday that starts the reporting week (Sunday–Saturday).</summary>
    public DateTime WeekStart { get; set; }
    /// <summary>True when the user chose the week; otherwise it follows the admission-request dates.</summary>
    public bool WeekStartFixed { get; set; }
    /// <summary>Cases performed in the week, typed by hand: overrides the count from the admissions file in the same-day cancellation rate.</summary>
    public int? ElectiveCasesPerformed { get; set; }
    /// <summary>What the three files do not hold, entered on the week (KpiWeekEntries as JSON): OPD consultations per clinic, anaesthesia minutes.</summary>
    public string? EntriesJson { get; set; }
    /// <summary>The calculation version the stored result was made with; older results are recalculated on start.</summary>
    public int CalcVersion { get; set; }
    public string? AdmissionFile { get; set; }
    public string? ApprovalFile { get; set; }
    public string? CancellationFile { get; set; }
    public int AdmissionRows { get; set; }
    public int ApprovalRows { get; set; }
    public int CancellationRows { get; set; }
    /// <summary>Status and the eight KPI values, for the weeks list and trends.</summary>
    public string? MetricsJson { get; set; }
    /// <summary>The whole calculated result (every dashboard), so a dashboard opens without recalculating.</summary>
    public string? ResultJson { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A row of the Consolidated Admission Requests export, as uploaded.</summary>
public class KpiAdmissionRow
{
    public Guid Id { get; set; }
    public Guid WeekId { get; set; }
    /// <summary>Row number in the file, below the header (1 = first data row).</summary>
    public int RowNo { get; set; }
    public string? PatientName { get; set; }
    public string? PatientId { get; set; }
    public string? ClinicName { get; set; }
    public string? RequesterDoctor { get; set; }
    public string? RequestNo { get; set; }
    /// <summary>AdmissionRequestDate as written in the file (kept when it cannot be read as a date).</summary>
    public string? RequestDateText { get; set; }
    public DateTime? RequestedAt { get; set; }
    public string? CompanyName { get; set; }
    public DateTime? ApprovalRequestedAt { get; set; }
    public DateTime? AnaesthesiaClearedAt { get; set; }
    public DateTime? OrReservationAt { get; set; }
    /// <summary>"Admitted From ER": OPD or ER.</summary>
    public string? AdmittedFrom { get; set; }
    public string? OrRoom { get; set; }
    /// <summary>Operation Start Time as written; non-blank means the surgery was done.</summary>
    public string? OperationStart { get; set; }
    /// <summary>Every column of the row, header → value.</summary>
    public string? RowJson { get; set; }
}

/// <summary>A row of the Approval Desk report (TMO, sheet "All"), as uploaded.</summary>
public class KpiApprovalRow
{
    public Guid Id { get; set; }
    public Guid WeekId { get; set; }
    public int RowNo { get; set; }
    public string? ApprovalNo { get; set; }
    public string? ApprovalStatus { get; set; }
    public string? ApprovalType { get; set; }
    public DateTime? ApprovalDate { get; set; }
    public string? PatientId { get; set; }
    /// <summary>Clinic Name as written, e.g. "3-OB-GYNE".</summary>
    public string? ClinicName { get; set; }
    /// <summary>Doctor Name as written, e.g. "459435-NAME".</summary>
    public string? DoctorName { get; set; }
    public string? CompanyName { get; set; }
    public string? LastRemark { get; set; }
    /// <summary>Rejection reason Category from the report's second sheet (by AdmissionRequestNo), when the report has it.</summary>
    public string? ReasonCategory { get; set; }
    public string? RowJson { get; set; }
}

/// <summary>A row of the hospital same-day cancellation form, with the reason and Rescheduled chosen.</summary>
public class KpiCancellationRow
{
    public Guid Id { get; set; }
    public Guid WeekId { get; set; }
    public int RowNo { get; set; }
    public string? DateText { get; set; }
    public DateTime? CancelledOn { get; set; }
    public string? PatientName { get; set; }
    public string? PatientId { get; set; }
    public string? Surgeon { get; set; }
    public string? ProcedureName { get; set; }
    public string? SpecifyReason { get; set; }
    public string? Reason { get; set; }
    public string? Rescheduled { get; set; }
}

/// <summary>
/// Maps an insurance rejection to a category: when the Approval Desk "Last Remark" contains <see cref="Phrase"/>
/// (case, extra spaces and invisible characters ignored), the rejection gets <see cref="Category"/>. Rules are tried
/// in <see cref="SortOrder"/>; the first match wins. This mapping is the only source of a rejection's category.
/// </summary>
public class KpiRejectionRule
{
    public Guid Id { get; set; }
    public string Phrase { get; set; } = "";
    public string Category { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>A surgical clinic in scope for the KPIs: list A names the admissions file's clinics, list B the Approval Desk's.</summary>
public class KpiClinic
{
    public Guid Id { get; set; }
    /// <summary>"A" (Consolidated Admission Requests names) or "B" (Approval Desk names).</summary>
    public string List { get; set; } = "A";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>A surgeon on the hospital's roster: shown in the doctor rankings, matched to the reports by ReportName.</summary>
public class KpiSurgeon
{
    public Guid Id { get; set; }
    public Guid? HospitalId { get; set; }
    public string DisplayName { get; set; } = "";
    /// <summary>The name as the HIS reports spell it (without the number prefix).</summary>
    public string? ReportName { get; set; }
    public string? EmployeeNo { get; set; }
    public string? Specialty { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Baseline and target of one KPI: for the group (HospitalId null), or a hospital's override of it.</summary>
public class KpiTarget
{
    public Guid Id { get; set; }
    public Guid? HospitalId { get; set; }
    public string Code { get; set; } = "";
    public double? Baseline { get; set; }
    public double? Target { get; set; }
}

/// <summary>One of the app's two users. Role "admin" or "office".</summary>
public class AppUser
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Role { get; set; } = "";
    /// <summary>The hospital the user sees, only it; null = the group (every hospital).</summary>
    public Guid? HospitalId { get; set; }
    /// <summary>Salted hash (ASP.NET Core password hasher); null until the first-start setup sets it.</summary>
    public string? PasswordHash { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? LastSignInAt { get; set; }
}
