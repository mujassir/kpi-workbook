namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The weekly KPIs of the ORT001 DDS KPI specification v1.1, the same for every hospital. Breakdowns and exception
/// lists (B2–B7) are tables of the result, not KPIs; B8 is a KPI. Surgical volume and the intra-op KPIs (C) come from
/// the SSI report of the reporting week.
/// </summary>
public static class KpiCatalog
{
    /// <param name="Group">A headline · B data quality · C intra-op · D supporting.</param>
    /// <param name="Unit">% · days · min · hours · count.</param>
    /// <param name="Better">higher · lower · none (no direction: a volume or a duration).</param>
    /// <param name="Agg">How hospitals add up to the group: rate (Σ numerators ÷ Σ denominators) · mean (Σ values ÷ Σ n) · median (of every value) · count (Σ).</param>
    /// <param name="Custom">A KPI created in the KPI Engine (not built in): always calculated by its published formula.</param>
    /// <param name="CustomRolling">A created KPI's own 4-week rolling setting (built-in KPIs use <see cref="Rolling"/>).</param>
    public sealed record Def(string Code, string Group, string Name, string Unit, string Better, string Agg, string Method, string Source,
        bool Custom = false, bool CustomRolling = false);

    /// <summary>Whether the KPI shows a 4-week rolling value.</summary>
    public static bool IsRolling(Def d) => d.Custom ? d.CustomRolling : Rolling.Contains(d.Code);

    /// <summary>Whether the code is one of the built-in KPIs.</summary>
    public static bool IsBuiltIn(string code) => All.Any(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The built-in KPIs, then the ones created in the KPI Engine.</summary>
    public static IReadOnlyList<Def> With(IReadOnlyList<Def>? custom) => custom is { Count: > 0 } ? [.. All, .. custom] : All;

    public const string Adm = "Consolidated Admission Requests", Appr = "Approval Desk report", Canc = "Same-day cancellation form", Ssi = "SSI Report";
    /// <summary>The intra-op source: the SSI report of the week; the admissions file only for weeks with no SSI report.</summary>
    private const string SsiOr = Ssi + " (admissions file when the week has no SSI report)";

    public static readonly Def[] All =
    [
        new("A2", "A", "Insurance rejection rate", "%", "lower", "rate",
            "DisApproved ÷ (Approved + Partial approved + DisApproved); approvals dated in the week, INPATIENT / INTERBRANCH REFERRAL / INWARD REFERRAL PROCEDURE, clinics in list B; one row per ApprovalNo; rejections of a request already approved on another request left out", Appr),
        new("A3", "A", "Admission request → anaesthesia clearance", "days", "lower", "mean",
            "Mean of (anaesthesia clearance − admission request) in days; OPD requests of the week, list A, one row per request; blanks and negatives left out", Adm),
        new("A4", "A", "Anaesthesia clearance → OR reservation", "days", "lower", "mean",
            "Mean of (OR reservation start − anaesthesia clearance) in days; same requests as A3; blanks and negatives left out", Adm),
        new("A5", "A", "OPD admission request → OR reservation", "%", "higher", "rate",
            "OPD requests with an OR reservation ÷ OPD requests (requests of the week, list A, one row per request)", Adm),
        new("A6", "A", "Same-day cancellation rate", "%", "lower", "rate",
            "Same-day cancellations in the week ÷ (cases performed in the week + same-day cancellations); cases performed counted from the SSI report unless typed on the week", Canc + " + " + Ssi),
        new("A7", "A", "Rescheduling rate of cancelled cases", "%", "higher", "rate",
            "Same-day cancellations marked Rescheduled = Yes ÷ same-day cancellations in the week", Canc),
        new("A8", "A", "ER surgical conversion rate", "%", "higher", "rate",
            "ER requests of the week (list A, one row per request) that reached surgery within 14 days ÷ ER requests", Adm),
        new("A9", "A", "Percentage of elective cases", "%", "none", "rate",
            "Performed cases of the week originating from OPD ÷ performed cases with a known origin (OPD or ER) × 100. Origin = Admitted From ER of the case's admission request, matched by OTReservationID or AdmissionNo; cases with no match are listed in the data checks", Ssi + " + " + Adm),
        new("B8", "B", "Lead-time data coverage", "%", "higher", "rate",
            "OPD requests with a measurable request → clearance lead time (A3 n) ÷ OPD requests (A5 denominator)", Adm),
        new("C1", "C", "Surgical volume", "count", "none", "count",
            "Cases performed in the week: unique cases (OTReservationID, else AdmissionNo) by Surgery Date, Deleted rows left out; all OR rooms", SsiOr),
        new("C2", "C", "Room time (room in → room out)", "min", "none", "mean",
            "Mean of (Room out − Room in) per case, in minutes; ≤ 0 or > 720 left out", SsiOr),
        new("C3", "C", "Operation duration", "min", "none", "mean",
            "Mean of (Operation end − Operation start) per case, in minutes; ≤ 0 or > 720 left out", SsiOr),
        new("C4", "C", "Preparation time (room in → operation start)", "min", "lower", "median",
            "Median of (Operation start − Room in), in minutes; < 0 or > 120 left out", SsiOr),
        new("C5", "C", "Exit time (operation end → room out)", "min", "lower", "median",
            "Median of (Room out − Operation end), in minutes; < 0 or > 120 left out", SsiOr),
        new("C6", "C", "Turnover time", "min", "lower", "mean",
            "Mean gap between one case's room out and the next case's room in, same room and day; negative gaps and gaps > 180 min left out", SsiOr),
        new("C7", "C", "First-case on-time start", "%", "higher", "rate",
            "First cases of each room-day (earliest reservation) entering the room ≤ 15 min after the reserved start ÷ first cases; reserved start from the case's OR reservation in the admissions file", SsiOr + " + " + Adm),
        new("C8", "C", "First-case start delay", "min", "lower", "median",
            "Median of (first case room in − its reserved start), in minutes; negative = early", SsiOr + " + " + Adm),
        new("C9", "C", "Follow-on case on-time start", "%", "higher", "rate",
            "Non-first cases entering the room ≤ 15 min after the reserved start ÷ non-first cases with a reservation", SsiOr + " + " + Adm),
        new("C10", "C", "Late room entry rate", "%", "lower", "rate",
            "Cases entering the room > 15 min after the reserved start ÷ cases with a reservation", SsiOr + " + " + Adm),
        new("C11", "C", "Booked-duration accuracy", "%", "higher", "rate",
            "Cases whose room time is within ±15% of the reserved duration ÷ cases with a reserved duration", SsiOr + " + " + Adm),
        new("C12", "C", "Out-of-hours cases", "%", "lower", "rate",
            "Not measured: needs the OR session times, which the hospital settings do not hold (they hold the weekly capacity hours)", SsiOr),
        new("C13", "C", "OR utilisation", "%", "higher", "rate",
            "Room minutes (room in → room out, cases with an OR room) ÷ the hospital's weekly capacity hours × 60 (set per hospital)", SsiOr + " + OR capacity (Settings)"),
        new("C14", "C", "Anaesthesia duration", "min", "none", "mean",
            "Mean of (Anaesthesia end − Anaesthesia start) per case from the SSI report, in minutes; ≤ 0 or > 720 left out. N/A when the SSI report has no anaesthesia times (entered on the week only for weeks with no SSI report)", Ssi),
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

    /// <summary>KPIs shown with a 4-week rolling value (the specification's frequency column).</summary>
    public static readonly string[] Rolling = ["A6", "A7", "A8", "D6"];

    /// <summary>
    /// The category of a rejection (B4) or a cancellation (B7) that no category fits. Built in: the categories themselves are
    /// set in Settings, and the split always adds up to A2 (rejections) or A6 (cancellations).
    /// </summary>
    public const string Unclassified = "Unclassified";
    public const string RejectionKind = "rejection", CancellationKind = "cancellation";
    /// <summary>Approval types in scope for A2 / D2 / D3.</summary>
    public static readonly string[] ApprovalTypes = ["INPATIENT", "INTERBRANCH REFERRAL", "INWARD REFERRAL PROCEDURE"];
}

// ── Results ───────────────────────────────────────────────────────────────────

public sealed record KpiHospitalRef(Guid Id, string Slug, string Name);

/// <param name="Imported">The week holds only KPI values imported from a compiled WDS workbook (no files); ImportedFrom names the workbook.</param>
public sealed record KpiWeekSummary(Guid Id, KpiHospitalRef Hospital, string Title, string WeekStart, string WeekEnd, bool WeekStartFixed, int? ElectiveCasesPerformed,
    string? AdmissionFile, int AdmissionRows, string? ApprovalFile, int ApprovalRows, string? CancellationFile, int CancellationRows,
    string? SsiFile, int SsiRows, bool Imported, string? ImportedFrom,
    string CreatedBy, DateTime CreatedAt, string UpdatedBy, DateTime UpdatedAt, Dictionary<string, double?> Kpis, string Status,
    string Origin = "upload", DateTime? SyncedAt = null);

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
/// <param name="Category">From the cancellation reason mapping (Settings): the reason chosen on the form, or the first rule whose phrase the reason or
/// the specify-reason text contains; Unclassified when none fits. Only for rows counted in the week.</param>
/// <param name="Rule">Where the category came from: "form" (the reason is a category), or the matched phrase.</param>
public sealed record KpiCancellationCase(int RowNo, string? Date, string? PatientId, string? PatientName, string? Surgeon, string? Procedure,
    string? Reason, string? SpecifyReason, string? Rescheduled, bool Counted, string? Problem, string? Category, string? Rule);
public sealed record KpiCheck(string Check, string Result, string Status, string Hint);

public sealed record KpiOpd(int Requests, int Reserved, List<KpiClinicRequests> Clinics,
    List<KpiDoctorCount> Doctors, List<KpiLeadCase> RequestToClearAbove, List<KpiLeadCase> ClearToReservationAbove,
    double? ClearTarget, double? ReservationTarget);
public sealed record KpiEr(int Requests, int ReachedSurgery, List<KpiClinicRequests> Clinics);
public sealed record KpiInsurance(List<KpiStatusCount> Statuses, int Decided, List<KpiApprovalGroup> ByClinic, List<KpiApprovalGroup> ByDoctor,
    List<KpiReasonCount> Reasons, int Rejections, int DuplicatesRemoved, bool ReasonsFromReport, List<KpiRejection> RejectionList);
/// <param name="CasesSource">Where the cases performed came from: typed · ssi · admissions.</param>
public sealed record KpiBooking(int Cancellations, int CasesPerformed, bool CasesTyped, string CasesSource, int Rescheduled, int NoShows,
    double? Rate, double? RescheduledRate, double? RateNotRescheduled, double? RateRescheduled, List<KpiReasonCount> Reasons, List<KpiCancellationCase> Cases);

/// <summary>One OR room's week.</summary>
public sealed record KpiRoom(string Room, int Cases, int RoomMinutes, int FirstCases, int FirstOnTime, double? MeanTurnover);
/// <param name="Clinic">The list A clinic (admissions file), or the SSI report's specialty.</param>
public sealed record KpiClinicCases(string Clinic, int Cases, double? MeanRoomMinutes, double? MeanOperationMinutes);
/// <summary>A9 by clinic or specialty: performed cases by origin.</summary>
public sealed record KpiOriginCount(string Clinic, int Cases, int Opd, int Er, int Unknown, double? Elective);
/// <param name="Source">ssi (the SSI report covers the week) · admissions (no SSI report: the cases come from the admissions files) · none.</param>
/// <param name="Matched">Cases matched to an admission request (OTReservationID or AdmissionNo): the origin and the OR reservation come from it.</param>
public sealed record KpiIntraOp(string Source, int Cases, int CasesWithTimes, List<KpiRoom> Rooms, List<KpiClinicCases> Clinics,
    double? Overrun, double? EarlyFinish, int? StaffedMinutes, bool SessionsSet, int Matched, int Opd, int Er, int OriginUnknown, List<KpiOriginCount> Origins);

/// <summary>What the files do not hold, entered on the week: the anaesthesia duration, used only when the week has no SSI report.</summary>
public sealed record KpiWeekEntries(double? AnaesthesiaMinutes, int? AnaesthesiaCases);

/// <param name="RejectionCategories">The rejection categories of the settings, then Unclassified.</param>
/// <param name="CancellationCategories">The cancellation categories of the settings, then Unclassified.</param>
public sealed record KpiWeekResult(KpiWeekSummary Week, List<KpiValue> Kpis, KpiOpd Opd, KpiEr Er, KpiInsurance Insurance, KpiBooking Booking,
    KpiIntraOp IntraOp, KpiWeekEntries Entries, List<string> ClinicsA, List<KpiCheck> Checks, List<string> RejectionCategories, List<string> CancellationCategories);

// ── Comparison, trends and the group ─────────────────────────────────────────

/// <param name="Change">This week − previous week (percentage points for %, as a fraction).</param>
/// <param name="Direction">better · worse · same · null (no previous week, or no direction).</param>
/// <param name="Trend">The last 8 weeks of the hospital, oldest first, this week last.</param>
public sealed record KpiCompare(string Code, double? Value, double? Previous, double? Change, string? Direction, double? Rolling4, List<double?> Trend);
public sealed record KpiWeekComparison(Guid WeekId, KpiWeekRef? Previous, List<KpiCompare> Kpis);

public sealed record KpiTrendWeek(Guid Id, string Title, string WeekStart, Dictionary<string, double?> Values);
public sealed record KpiTrendSeries(string Code, string Group, string Name, string Unit, string Better, double? Baseline, double? Target);
public sealed record KpiTrends(KpiHospitalRef? Hospital, List<KpiTrendSeries> Kpis, List<KpiTrendWeek> Weeks);

/// <summary>One hospital (or the group) for one KPI. Baseline and Target are the ones that apply to it: the hospital's own, else the group's.</summary>
public sealed record KpiGroupCell(Guid? WeekId, double? Value, double? Previous, double? Change, string? Direction, string Status, int? Basis,
    double? Baseline = null, double? Target = null);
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
/// <param name="NoShow">Cancellations: this category is the patient no-show of D6.</param>
public sealed record KpiCategoryDto(string Name, bool NoShow = false);
/// <summary>How much each setting holds, group-wide. Targets and Overrides count the KPIs with a baseline or a target.</summary>
public sealed record KpiSettingsCounts(int ClinicsA, int ClinicsB, int Targets, int Overrides, int RejectionRules, int Surgeons, int CancellationRules);

/// <param name="RejectionCategories">The categories a rejection rule can give (Unclassified is built in and not listed).</param>
/// <param name="CancellationCategories">The categories a cancellation can get, in order; one may be the no-show (Unclassified built in).</param>
public sealed record KpiSettings(string? Hospital, List<string> ClinicsA, List<string> ClinicsB, List<KpiTargetDto> Targets, List<KpiSurgeonDto> Surgeons,
    List<KpiRuleDto> RejectionRules, List<string> RejectionCategories, List<KpiCategoryDto> CancellationCategories, List<KpiRuleDto> CancellationRules);
public sealed record KpiHospitalDto(Guid Id, string Slug, string Name, double? CapacityHours, int Weeks);

/// <summary>
/// One file dropped on New week: its detected kind (admissions, approvals, cancellations, ssi; null = not recognised) and rows.
/// Dates: for the cancellation form, how its dates read with the chosen format (DD/MM or MM/DD).
/// </summary>
public sealed record KpiInspectFile(int Index, string FileName, string? Kind, int Rows, string? Note, KpiDateCheck? Dates = null);
/// <summary>
/// How the cancellation form's dates read with one format. Ambiguous: text dates whose day and month are both ≤ 12 (read with the format).
/// OtherFormat: text dates that do not fit the format but fit the other one (left unread, flagged). Unreadable: neither.
/// </summary>
/// <param name="Format">dmy or mdy.</param>
/// <param name="Suggest">mdy or dmy when the dates suggest the other format; null otherwise.</param>
public sealed record KpiDateCheck(string Format, int Rows, int Read, string? First, string? Last, int InWeek, int Ambiguous, int OtherFormat, int Unreadable, string? Suggest);
public sealed record KpiWeekRef(Guid Id, string Title);
/// <summary>What the dropped files hold: each file, the reporting week, a suggested title, the week already on those dates, the required kinds not found.</summary>
public sealed record KpiInspect(List<KpiInspectFile> Files, string? WeekStart, string? WeekEnd, string? SuggestedTitle, KpiWeekRef? Existing, List<string> Missing);
