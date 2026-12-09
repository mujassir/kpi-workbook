namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The weekly KPIs of the ORT001 DDS KPI specification v1.0, the same for every hospital. Breakdowns and exception
/// lists (B1–B7) are tables of the result, not KPIs; B8 is a KPI.
/// </summary>
public static class KpiCatalog
{
    /// <param name="Group">A headline · B data quality · C intra-op · D supporting.</param>
    /// <param name="Unit">% · days · min · hours · count.</param>
    /// <param name="Better">higher · lower · none (no direction: a volume or a duration).</param>
    /// <param name="Agg">How hospitals add up to the group: rate (Σ numerators ÷ Σ denominators) · mean (Σ values ÷ Σ n) · median (of every value) · count (Σ).</param>
    public sealed record Def(string Code, string Group, string Name, string Unit, string Better, string Agg, string Method, string Source);

    public const string Adm = "Consolidated Admission Requests", Appr = "Approval Desk report", Canc = "Same-day cancellation form";

    public static readonly Def[] All =
    [
        new("A1", "A", "Surgical clinic conversion rate", "%", "higher", "rate",
            "Surgeries in the week for OPD patients of the surgical clinics (list A) ÷ OPD consultations of those clinics (entered on the week)", Adm + " + OPD consultations (entered)"),
        new("A2", "A", "Insurance rejection rate", "%", "lower", "rate",
            "DisApproved ÷ (Approved + Partial approved + DisApproved); approvals dated in the week, INPATIENT / INTERBRANCH REFERRAL / INWARD REFERRAL PROCEDURE, clinics in list B; one row per ApprovalNo; rejections of a request already approved on another request left out", Appr),
        new("A3", "A", "Admission request → anaesthesia clearance", "days", "lower", "mean",
            "Mean of (anaesthesia clearance − admission request) in days; OPD requests of the week, list A, one row per request; blanks and negatives left out", Adm),
        new("A4", "A", "Anaesthesia clearance → OR reservation", "days", "lower", "mean",
            "Mean of (OR reservation start − anaesthesia clearance) in days; same requests as A3; blanks and negatives left out", Adm),
        new("A5", "A", "OPD admission request → OR reservation", "%", "higher", "rate",
            "OPD requests with an OR reservation ÷ OPD requests (requests of the week, list A, one row per request)", Adm),
        new("A6", "A", "Same-day cancellation rate", "%", "lower", "rate",
            "Same-day cancellations in the week ÷ (cases performed in the week + same-day cancellations); cases performed counted from the admissions file unless typed on the week", Canc + " + " + Adm),
        new("A7", "A", "Rescheduling rate of cancelled cases", "%", "higher", "rate",
            "Same-day cancellations marked Rescheduled = Yes ÷ same-day cancellations in the week", Canc),
        new("A8", "A", "ER surgical conversion rate", "%", "higher", "rate",
            "ER requests of the week (list A, one row per request) that reached surgery within 14 days ÷ ER requests", Adm),
        new("B8", "B", "Lead-time data coverage", "%", "higher", "rate",
            "OPD requests with a measurable request → clearance lead time (A3 n) ÷ OPD requests (A5 denominator)", Adm),
        new("C1", "C", "Surgical volume", "count", "none", "count",
            "Cases performed in the week: one per OTReservationID with a Procedure ID, surgical clinics (list A)", Adm),
        new("C2", "C", "Room time (room in → room out)", "min", "none", "mean",
            "Mean of (Room Time End − Room Time Start) per case, in minutes; ≤ 0 or > 720 left out", Adm),
        new("C3", "C", "Operation duration", "min", "none", "mean",
            "Mean of (Operation End − Operation Start) per case, in minutes; ≤ 0 or > 720 left out", Adm),
        new("C4", "C", "Preparation time (room in → operation start)", "min", "lower", "median",
            "Median of (Operation Start − Room Time Start), in minutes; < 0 or > 120 left out", Adm),
        new("C5", "C", "Exit time (operation end → room out)", "min", "lower", "median",
            "Median of (Room Time End − Operation End), in minutes; < 0 or > 120 left out", Adm),
        new("C6", "C", "Turnover time", "min", "lower", "mean",
            "Mean gap between one case's room out and the next case's room in, same room and day; negative gaps and gaps > 180 min left out", Adm),
        new("C7", "C", "First-case on-time start", "%", "higher", "rate",
            "First cases of each room-day (earliest reservation) entering the room ≤ 15 min after the reserved start ÷ first cases", Adm),
        new("C8", "C", "First-case start delay", "min", "lower", "median",
            "Median of (first case room in − its reserved start), in minutes; negative = early", Adm),
        new("C9", "C", "Follow-on case on-time start", "%", "higher", "rate",
            "Non-first cases entering the room ≤ 15 min after the reserved start ÷ non-first cases with a reservation", Adm),
        new("C10", "C", "Late room entry rate", "%", "lower", "rate",
            "Cases entering the room > 15 min after the reserved start ÷ cases with a reservation", Adm),
        new("C11", "C", "Booked-duration accuracy", "%", "higher", "rate",
            "Cases whose room time is within ±15% of the reserved duration ÷ cases with a reserved duration", Adm),
        new("C13", "C", "OR utilisation", "%", "higher", "rate",
            "Room minutes inside the staffed session ÷ staffed minutes (OR rooms × session × working days; set per hospital)", Adm + " + OR sessions (Settings)"),
        new("C14", "C", "Anaesthesia duration", "min", "none", "mean",
            "Average anaesthesia start → end, in minutes, entered on the week (not in the three files)", "Entered on the week"),
        new("D1", "D", "Admission requests", "count", "none", "count",
            "Unique admission requests of the week, surgical clinics (list A), OPD and ER", Adm),
        new("D2", "D", "Insurance approval rate", "%", "higher", "rate",
            "(Approved + Partial approved) ÷ decided approvals; same approvals as A2 (= 1 − A2)", Appr),
        new("D3", "D", "Insurance pending rate", "%", "lower", "rate",
            "Approvals In Progress ÷ all approvals in scope (as A2, every status)", Appr),
        new("D4", "D", "Admission request → insurance submission", "hours", "lower", "median",
            "Median of (Approval Request Date − AdmissionRequestDate) in hours; requests of the week, list A; negatives left out", Adm),
        new("D5", "D", "Pending case rate (cleared, not booked)", "%", "lower", "rate",
            "Requests of the last 30 days with Anaesthesia Result = Confirm OR Booking and no OR reservation and no Procedure ID ÷ requests with Confirm OR Booking", Adm),
        new("D6", "D", "No-show rate", "%", "lower", "rate",
            "Same-day cancellations with reason Patient no-show ÷ (cases performed + same-day cancellations)", Canc),
    ];

    public static readonly Dictionary<string, string> GroupNames = new()
    {
        ["A"] = "Headline KPIs", ["B"] = "Data quality", ["C"] = "Intra-op KPIs", ["D"] = "Supporting KPIs",
    };

    /// <summary>KPIs shown with a 4-week rolling value (the specification's frequency column).</summary>
    public static readonly string[] Rolling = ["A6", "A7", "A8", "D6"];

    /// <summary>Rejection categories of the specification (B4). Unclassified = no category found: the split always adds up to A2.</summary>
    public static readonly string[] RejectionCategories = ["Policy", "Medical", "Technical", "Unclassified"];
    /// <summary>The reasons of the hospital cancellation form.</summary>
    public static readonly string[] CancellationReasons = ["Patient no-show / not admitted", "Cancelled by doctor", "Patient condition", "Financial issue", "Others"];
    public const string NoShowReason = "Patient no-show / not admitted";
    /// <summary>Approval types in scope for A2 / D2 / D3.</summary>
    public static readonly string[] ApprovalTypes = ["INPATIENT", "INTERBRANCH REFERRAL", "INWARD REFERRAL PROCEDURE"];
}

// ── Results ───────────────────────────────────────────────────────────────────

public sealed record KpiHospitalRef(Guid Id, string Slug, string Name);

public sealed record KpiWeekSummary(Guid Id, KpiHospitalRef Hospital, string Title, string WeekStart, string WeekEnd, bool WeekStartFixed, int? ElectiveCasesPerformed,
    string? AdmissionFile, int AdmissionRows, string? ApprovalFile, int ApprovalRows, string? CancellationFile, int CancellationRows,
    string CreatedBy, DateTime CreatedAt, string UpdatedBy, DateTime UpdatedAt, Dictionary<string, double?> Kpis, string Status);

/// <summary>
/// What a KPI adds up from, so hospitals can be combined into the group and weeks into a rolling value.
/// Rate: Num ÷ Den. Mean: Sum ÷ N. Median: of Samples. Count: Sum.
/// </summary>
public sealed record KpiAgg(string Kind, double Num = 0, double Den = 0, double Sum = 0, int N = 0, double[]? Samples = null)
{
    public double? Value => Kind switch
    {
        "rate" => Den > 0 ? Num / Den : null,
        "mean" => N > 0 ? Sum / N : null,
        "median" => Samples is { Length: > 0 } s ? KpiMath.Median(s) : null,
        _ => Sum,
    };

    public static KpiAgg Combine(string kind, IEnumerable<KpiAgg?> parts)
    {
        var list = parts.Where(p => p is not null).Select(p => p!).ToList();
        return new KpiAgg(kind, list.Sum(p => p.Num), list.Sum(p => p.Den), list.Sum(p => p.Sum), list.Sum(p => p.N),
            kind == "median" ? list.SelectMany(p => p.Samples ?? []).ToArray() : null);
    }
}

public static class KpiMath
{
    public static double? Median(IReadOnlyCollection<double> xs)
    {
        if (xs.Count == 0) return null;
        var s = xs.Order().ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }
}

/// <param name="Detail">More of the figure, e.g. "median 0.80 days · 35% over 1 day".</param>
/// <param name="Status">on · off · none (no target or no direction) · nodata.</param>
public sealed record KpiValue(string Code, string Group, string Name, string Unit, string Better, string Method, string Source,
    double? Value, int? Numerator, int? Denominator, int? Basis, string? Detail, double? Baseline, double? Target,
    string Status, double? Gap, KpiAgg Agg);

/// <summary>B1: surgeries of OPD patients ÷ OPD consultations, per clinic.</summary>
public sealed record KpiClinicConversion(string Clinic, int Surgeries, int? Consultations, double? Rate);
/// <summary>Requests of a clinic and how many reached the step (an OR reservation, or surgery for ER).</summary>
public sealed record KpiClinicRequests(string Clinic, int Requests, int Reached, double? Rate);
public sealed record KpiDoctorCount(int Rank, string Doctor, string? Clinic, int Requests);
/// <param name="PatientId">Masked: only the last 3 digits shown.</param>
public sealed record KpiLeadCase(int Rank, string? PatientId, string? Doctor, string? Clinic, string? RequestNo, double Days);
public sealed record KpiStatusCount(string Status, int Count, double? Share);
public sealed record KpiApprovalGroup(string Name, int Approved, int Partial, int DisApproved, int InProgress, int Cancelled, double? Rate);
public sealed record KpiReasonCount(string Reason, int Count, double? Share);
/// <param name="Category">From the report's rejection reasons sheet, or the rejection reason mapping (Settings); Unclassified when neither gives one.</param>
/// <param name="Rule">Where the category came from: the matched phrase, or "report".</param>
public sealed record KpiRejection(int No, string ApprovalNo, string? ApprovalDate, string? Clinic, string? Doctor, string? Company, string? Remark,
    string Category, string? Rule);
public sealed record KpiCancellationCase(int RowNo, string? Date, string? PatientId, string? PatientName, string? Surgeon, string? Procedure,
    string? Reason, string? SpecifyReason, string? Rescheduled, bool Counted, string? Problem);
public sealed record KpiCheck(string Check, string Result, string Status, string Hint);

public sealed record KpiOpd(int Requests, int Reserved, List<KpiClinicConversion> Conversion, List<KpiClinicRequests> Clinics,
    List<KpiDoctorCount> Doctors, List<KpiLeadCase> RequestToClearAbove, List<KpiLeadCase> ClearToReservationAbove,
    double? ClearTarget, double? ReservationTarget);
public sealed record KpiEr(int Requests, int ReachedSurgery, List<KpiClinicRequests> Clinics);
public sealed record KpiInsurance(List<KpiStatusCount> Statuses, int Decided, List<KpiApprovalGroup> ByClinic, List<KpiApprovalGroup> ByDoctor,
    List<KpiReasonCount> Reasons, int Rejections, int DuplicatesRemoved, bool ReasonsFromReport, List<KpiRejection> RejectionList);
public sealed record KpiBooking(int Cancellations, int CasesPerformed, bool CasesTyped, int Rescheduled, int NoShows,
    double? Rate, double? RescheduledRate, double? RateNotRescheduled, double? RateRescheduled, List<KpiReasonCount> Reasons, List<KpiCancellationCase> Cases);

/// <summary>One OR room's week.</summary>
public sealed record KpiRoom(string Room, int Cases, int RoomMinutes, double? Utilisation, int FirstCases, int FirstOnTime, double? MeanTurnover);
public sealed record KpiClinicCases(string Clinic, int Cases, double? MeanRoomMinutes, double? MeanOperationMinutes);
public sealed record KpiIntraOp(int Cases, int CasesWithTimes, List<KpiRoom> Rooms, List<KpiClinicCases> Clinics,
    double? Overrun, double? EarlyFinish, int? StaffedMinutes, bool SessionsSet);

/// <summary>What the three files do not hold, entered on the week.</summary>
public sealed record KpiWeekEntries(Dictionary<string, int>? OpdConsultations, double? AnaesthesiaMinutes, int? AnaesthesiaCases);

public sealed record KpiWeekResult(KpiWeekSummary Week, List<KpiValue> Kpis, KpiOpd Opd, KpiEr Er, KpiInsurance Insurance, KpiBooking Booking,
    KpiIntraOp IntraOp, KpiWeekEntries Entries, List<string> ClinicsA, List<KpiCheck> Checks, string[] RejectionCategories, string[] CancellationReasons);

// ── Comparison, trends and the group ─────────────────────────────────────────

/// <param name="Change">This week − previous week (percentage points for %, as a fraction).</param>
/// <param name="Direction">better · worse · same · null (no previous week, or no direction).</param>
/// <param name="Trend">The last 8 weeks of the hospital, oldest first, this week last.</param>
public sealed record KpiCompare(string Code, double? Value, double? Previous, double? Change, string? Direction, double? Rolling4, List<double?> Trend);
public sealed record KpiWeekComparison(Guid WeekId, KpiWeekRef? Previous, List<KpiCompare> Kpis);

public sealed record KpiTrendWeek(Guid Id, string Title, string WeekStart, Dictionary<string, double?> Values);
public sealed record KpiTrendSeries(string Code, string Group, string Name, string Unit, string Better, double? Baseline, double? Target);
public sealed record KpiTrends(KpiHospitalRef? Hospital, List<KpiTrendSeries> Kpis, List<KpiTrendWeek> Weeks);

public sealed record KpiGroupCell(Guid? WeekId, double? Value, double? Previous, double? Change, string? Direction, string Status, int? Basis);
public sealed record KpiGroupRow(string Code, string Group, string Name, string Unit, string Better, double? Target,
    Dictionary<string, KpiGroupCell> Hospitals, KpiGroupCell Total, string? Best, string? Worst, string Method, string Source);
public sealed record KpiGroupHospital(string Slug, string Name, Guid? WeekId, string? WeekTitle, string? Status);
public sealed record KpiGroup(string? WeekStart, string? WeekEnd, List<string> WeekStarts, List<KpiGroupHospital> Hospitals, List<KpiGroupRow> Kpis);

// ── Settings ─────────────────────────────────────────────────────────────────

public sealed record KpiSurgeonDto(Guid Id, string DisplayName, string? ReportName, string? EmployeeNo, string? Specialty);
/// <param name="Baseline">For the group: its baseline. For a hospital: its override (null = the group's applies).</param>
/// <param name="GroupBaseline">The group's value, shown beside a hospital's override.</param>
public sealed record KpiTargetDto(string Code, string Group, string Name, string Unit, string Better, double? Baseline, double? Target,
    double? GroupBaseline = null, double? GroupTarget = null);
public sealed record KpiRuleDto(string Phrase, string Category);
/// <summary>How much each setting holds, group-wide. Targets and Overrides count the KPIs with a baseline or a target.</summary>
public sealed record KpiSettingsCounts(int ClinicsA, int ClinicsB, int Targets, int Overrides, int RejectionRules, int Surgeons);

public sealed record KpiSettings(string? Hospital, List<string> ClinicsA, List<string> ClinicsB, List<KpiTargetDto> Targets, List<KpiSurgeonDto> Surgeons,
    List<KpiRuleDto> RejectionRules);
public sealed record KpiHospitalDto(Guid Id, string Slug, string Name, List<string> OrRooms, string? SessionStart, string? SessionEnd, List<int> WorkingDays, int Weeks);

/// <summary>One file dropped on New week: its detected kind (admissions, approvals, cancellations; null = not recognised) and rows.</summary>
public sealed record KpiInspectFile(int Index, string FileName, string? Kind, int Rows, string? Note);
public sealed record KpiWeekRef(Guid Id, string Title);
/// <summary>What the dropped files hold: each file, the reporting week, a suggested title, the week already on those dates, the required kinds not found.</summary>
public sealed record KpiInspect(List<KpiInspectFile> Files, string? WeekStart, string? WeekEnd, string? SuggestedTitle, KpiWeekRef? Existing, List<string> Missing);
