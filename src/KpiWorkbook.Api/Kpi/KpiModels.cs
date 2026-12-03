namespace KpiWorkbook.Api.Kpi;

/// <summary>The eight weekly KPIs, as numbered in the WDS workbook's Trends tab.</summary>
public static class KpiCatalog
{
    public sealed record Def(string Code, string Name, string Unit, string Better, string Method, string Source);

    public static readonly Def[] All =
    [
        new("K1", "Admission request → OR conversion (OPD)", "%", "higher",
            "OPD admission requests with an Operation Start Time ÷ OPD admission requests (unique requests, latest request per patient, surgical clinics)", "Admission requests"),
        new("K2", "Insurance rejection rate", "%", "lower",
            "DisApproved ÷ (Approved + Partial approved + DisApproved), INPATIENT approvals in the surgical clinics; In Progress and Cancelled excluded", "Approval Desk"),
        new("K3", "Admission request → anaesthesia clearance", "days", "lower",
            "Median of (anaesthesia clearance − admission request), OPD requests, days; negative values excluded", "Admission requests"),
        new("K4", "Anaesthesia clearance → OR reservation", "days", "lower",
            "Median of (OR reservation start − anaesthesia clearance), OPD requests, days; positive values only", "Admission requests"),
        new("K5", "OPD admission request → OR reservation", "%", "higher",
            "OPD admission requests with an OR reservation ÷ OPD admission requests (latest request per patient)", "Admission requests"),
        new("K6", "Same-day cancellation rate (elective)", "%", "lower",
            "Same-day cancellations ÷ (elective cases performed + same-day cancellations)", "Cancellations"),
        new("K7", "Rescheduling rate of cancelled cases", "%", "higher",
            "Cancellations with Rescheduled = Yes ÷ all same-day cancellations", "Cancellations"),
        new("K8", "Surgical ER conversion rate", "%", "higher",
            "ER admission requests with an Operation Start Time ÷ ER admission requests (unique requests, latest request per patient, surgical clinics)", "Admission requests"),
    ];

    public static readonly string[] RejectionCategories = ["Policy", "Technical", "Need Medical Justification", "Wrong Code", "Others"];
    public static readonly string[] CancellationReasons = ["Patient no-show / not admitted", "Cancelled by doctor", "Patient condition", "Financial issue", "Others"];
}

// ── Results ───────────────────────────────────────────────────────────────────

public sealed record KpiWeekSummary(Guid Id, string Title, string WeekStart, string WeekEnd, bool WeekStartFixed, int? ElectiveCasesPerformed,
    string? AdmissionFile, int AdmissionRows, string? ApprovalFile, int ApprovalRows, string? CancellationFile, int CancellationRows,
    string CreatedBy, DateTime CreatedAt, string UpdatedBy, DateTime UpdatedAt, Dictionary<string, double?> Kpis, string Status);

public sealed record KpiValue(string Code, string Name, string Unit, string Better, string Method, string Source,
    double? Value, int? Numerator, int? Denominator, int? Basis, double? Baseline, double? Target,
    /// <summary>on · off · none (no target) · nodata.</summary>
    string Status, double? Gap);

public sealed record KpiClinicConversion(string Clinic, int Requests, int OrDone, double? Rate);
public sealed record KpiDoctorCount(int Rank, string Doctor, int Requests);
public sealed record KpiLeadCase(int Rank, string? PatientId, string? PatientName, string? Doctor, string? Clinic, string? RequestNo, double Days);
public sealed record KpiStatusCount(string Status, int Count, double? Share);
public sealed record KpiApprovalGroup(string Name, int Approved, int Partial, int DisApproved, int InProgress, int Cancelled, double? Rate);
public sealed record KpiReasonCount(string Reason, int Count, double? Share);
/// <param name="Category">From the rejection reason mapping (Settings); null when no rule matches the remark.</param>
/// <param name="Rule">The phrase of the rule that matched.</param>
public sealed record KpiRejection(int No, string ApprovalNo, string? ApprovalDate, string? Clinic, string? Doctor, string? Company, string? Remark,
    string? Category, string? Rule);
public sealed record KpiCancellationCase(int RowNo, string? Date, string? PatientId, string? PatientName, string? Surgeon, string? Procedure,
    string? Reason, string? SpecifyReason, string? Rescheduled, bool Counted, string? Problem);
public sealed record KpiCheck(string Check, string Result, string Status, string Hint);

public sealed record KpiOpd(int Requests, int OrDone, List<KpiClinicConversion> Clinics, List<KpiClinicConversion> ConversionChart,
    List<KpiDoctorCount> TopDoctors, List<KpiDoctorCount> BottomDoctors,
    List<KpiLeadCase> RequestToClearAbove, List<KpiLeadCase> ClearToReservationAbove);
public sealed record KpiEr(int Requests, int OrDone, List<KpiClinicConversion> Clinics);
public sealed record KpiInsurance(List<KpiStatusCount> Statuses, int Decided, List<KpiApprovalGroup> ByClinic, List<KpiApprovalGroup> ClinicChart,
    List<KpiApprovalGroup> DoctorChart, List<KpiReasonCount> Reasons, int Rejections, int Uncategorised, List<KpiRejection> RejectionList);
public sealed record KpiBooking(int Cancellations, int? ElectiveCasesPerformed, int Rescheduled, double? Rate, double? RescheduledRate,
    double? RateNotRescheduled, double? RateRescheduled, List<KpiReasonCount> Reasons, List<KpiCancellationCase> Cases);

public sealed record KpiWeekResult(KpiWeekSummary Week, List<KpiValue> Kpis, KpiOpd Opd, KpiEr Er, KpiInsurance Insurance, KpiBooking Booking,
    List<KpiCheck> Checks, string[] RejectionCategories, string[] CancellationReasons);

public sealed record KpiTrendWeek(Guid Id, string Title, string WeekStart, Dictionary<string, double?> Values);
public sealed record KpiTrendSeries(string Code, string Name, string Unit, string Better, double? Baseline, double? Target);
public sealed record KpiTrends(List<KpiTrendSeries> Kpis, List<KpiTrendWeek> Weeks);

public sealed record KpiSurgeonDto(Guid Id, string DisplayName, string? ReportName, string? EmployeeNo, string? Specialty);
public sealed record KpiTargetDto(string Code, string Name, string Unit, string Better, double? Baseline, double? Target);
public sealed record KpiRuleDto(string Phrase, string Category);
public sealed record KpiSettings(List<string> Clinics, List<KpiTargetDto> Targets, List<KpiSurgeonDto> Surgeons, List<KpiRuleDto> RejectionRules);

/// <summary>One file dropped on New week: its detected kind (admissions, approvals, cancellations; null = not recognised) and rows.</summary>
public sealed record KpiInspectFile(int Index, string FileName, string? Kind, int Rows, string? Note);
public sealed record KpiWeekRef(Guid Id, string Title);
/// <summary>What the dropped files hold: each file, the reporting week, a suggested title, the week already on those dates, the required kinds not found.</summary>
public sealed record KpiInspect(List<KpiInspectFile> Files, string? WeekStart, string? WeekEnd, string? SuggestedTitle, KpiWeekRef? Existing, List<string> Missing);
