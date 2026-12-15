using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;

namespace KpiWorkbook.Api.Formula;

/// <summary>A field of a source's rows: its name, type, where it comes from, and how it is read.</summary>
public sealed record SourceField(string Name, string Type, string Origin, string Description, Func<object, object?> Get);

/// <summary>A source a dataset can start from: the rows the calculator reads, before any step.</summary>
public sealed record SourceDef(string Key, string Name, string Description, IReadOnlyList<SourceField> Fields);

/// <summary>
/// The five sources of the formulas, with every field of their rows. They are the same rows KpiCalculator reads:
/// the week's admissions file, every admissions file of the hospital (the pool), every SSI report of the hospital, the week's
/// Approval Desk report and the week's cancellation form. The data dictionary (KpiFields) is seeded from this list.
/// </summary>
public static class FormulaSources
{
    public const string Admissions = "admissions", AdmissionsPool = "admissions_pool", SsiPool = "ssi_pool", Approvals = "approvals", Cancellations = "cancellations";

    private static SourceField F<T>(string name, string type, string origin, string description, Func<T, object?> get) =>
        new(name, type, origin, description, o => FormulaValues.Normalize(get((T)o)));

    private static readonly SourceField[] AdmFields =
    [
        F<AdmRow>("RowNo", "number", "column", "Row number in the file, below the header (1 = first data row)", a => a.Row.RowNo),
        F<AdmRow>("RequestNo", "text", "column", "AdmissionRequestNo", a => a.Row.RequestNo),
        F<AdmRow>("RequestedAt", "date", "column", "AdmissionRequestDate (date and time)", a => a.Row.RequestedAt),
        F<AdmRow>("RequestDateText", "text", "column", "AdmissionRequestDate as written in the file", a => a.Row.RequestDateText),
        F<AdmRow>("PatientId", "text", "column", "Patient ID (masked in previews)", a => a.Row.PatientId),
        F<AdmRow>("PatientName", "text", "column", "Patient name (never shown in previews)", a => a.Row.PatientName),
        F<AdmRow>("ClinicName", "text", "column", "Clinic Name: compare with norm(ClinicName) in @ListA", a => a.Row.ClinicName),
        F<AdmRow>("RequesterDoctor", "text", "column", "Requester Doctor", a => a.Row.RequesterDoctor),
        F<AdmRow>("CompanyName", "text", "column", "Insurance company", a => a.Row.CompanyName),
        F<AdmRow>("ApprovalRequestedAt", "date", "column", "Approval Request Date (insurance submission)", a => a.Row.ApprovalRequestedAt),
        F<AdmRow>("AnaesthesiaClearedAt", "date", "column", "Anaesthesia clearance date", a => a.Row.AnaesthesiaClearedAt),
        F<AdmRow>("OrReservationAt", "date", "column", "OR Reservation Start Date&Time", a => a.Row.OrReservationAt),
        F<AdmRow>("AdmittedFrom", "text", "column", "Admitted From ER: OPD or ER", a => a.Row.AdmittedFrom),
        F<AdmRow>("OrRoom", "text", "column", "OR room", a => a.Row.OrRoom),
        F<AdmRow>("OperationStart", "text", "column", "Operation Start Time as stored on the row", a => a.Row.OperationStart),
        F<AdmRow>("SurgeryDate", "date", "rowjson", "Surgery Date", a => a.SurgeryDate),
        F<AdmRow>("ProcedureId", "text", "rowjson", "Procedure ID: not blank = the surgery was done", a => a.ProcedureId),
        F<AdmRow>("OtReservationId", "text", "rowjson", "OTReservationID", a => a.OtReservationId),
        F<AdmRow>("RoomTimeStart", "text", "rowjson", "Room Time Start (clock time as written)", a => a.RoomStart),
        F<AdmRow>("RoomTimeEnd", "text", "rowjson", "Room Time End (clock time as written)", a => a.RoomEnd),
        F<AdmRow>("OperationStartTime", "text", "rowjson", "Operation Start Time (clock time; else the stored Operation Start)", a => a.OpStart),
        F<AdmRow>("OperationEndTime", "text", "rowjson", "Operation End Time (clock time as written)", a => a.OpEnd),
        F<AdmRow>("ReservedMinutes", "number", "rowjson", "OR Reservation Duration(MINUTES)", a => a.ReservedMinutes),
        F<AdmRow>("SurgeonName", "text", "rowjson", "Surgeon Name", a => a.Surgeon),
        F<AdmRow>("AnaesthesiaResult", "text", "rowjson", "Anaesthesia Result, e.g. Confirm OR Booking", a => a.AnaesthesiaResult),
        F<AdmRow>("AdmissionNo", "text", "rowjson", "AdmissionNo", a => a.AdmissionNo),
        F<AdmRow>("CaseDate", "date", "built-in", "The day of the surgery: Surgery Date, else the OR reservation's date", a => a.CaseDate),
        F<AdmRow>("Performed", "bool", "built-in", "Procedure ID is not blank", a => a.Performed),
        F<AdmRow>("Reserved", "bool", "built-in", "OTReservationID is not blank or there is an OR reservation date", a => a.Reserved),
        F<AdmRow>("CaseKey", "text", "built-in", "One case: R + OTReservationID, else Q + AdmissionRequestNo, else the row", a => a.CaseKey),
        F<AdmRow>("SourceWeek", "date", "built-in", "The week whose upload the row came from (a later upload is fresher)", a => a.SourceWeek),
    ];

    private static readonly SourceField[] SsiFields =
    [
        F<SsiRow>("RowNo", "number", "column", "Row number in the file", s => s.Row.RowNo),
        F<SsiRow>("SsiId", "text", "column", "SSI ID", s => s.Row.SsiId),
        F<SsiRow>("SurgeryDate", "date", "column", "Surgery Date", s => s.Row.SurgeryDate),
        F<SsiRow>("PatientId", "text", "column", "Patient ID (masked in previews)", s => s.Row.PatientId),
        F<SsiRow>("AdmissionNo", "text", "column", "AdmissionNo", s => s.Row.AdmissionNo),
        F<SsiRow>("OtReservationId", "text", "column", "OTReservationID", s => s.Row.OtReservationId),
        F<SsiRow>("OrRoom", "text", "column", "OR room", s => s.Row.OrRoom),
        F<SsiRow>("ProcedureCode", "text", "column", "Procedure code", s => s.Row.ProcedureCode),
        F<SsiRow>("ProcedureName", "text", "column", "Procedure name", s => s.Row.ProcedureName),
        F<SsiRow>("Specialty", "text", "column", "Specialty", s => s.Row.Specialty),
        F<SsiRow>("Status", "text", "column", "Hold, or Deleted (left out)", s => s.Row.Status),
        F<SsiRow>("Surgeon", "text", "column", "Surgeon", s => s.Row.Surgeon),
        F<SsiRow>("Anaesthetist", "text", "column", "Anaesthetist", s => s.Row.Anaesthetist),
        F<SsiRow>("RoomIn", "text", "column", "Room in (clock time as written)", s => s.Row.RoomIn),
        F<SsiRow>("RoomOut", "text", "column", "Room out (clock time as written)", s => s.Row.RoomOut),
        F<SsiRow>("AnaesthesiaStart", "text", "column", "Anaesthesia start (clock time as written)", s => s.Row.AnaesthesiaStart),
        F<SsiRow>("AnaesthesiaEnd", "text", "column", "Anaesthesia end (clock time as written)", s => s.Row.AnaesthesiaEnd),
        F<SsiRow>("OperationStart", "text", "column", "Operation start (clock time as written)", s => s.Row.OperationStart),
        F<SsiRow>("OperationEnd", "text", "column", "Operation end (clock time as written)", s => s.Row.OperationEnd),
        F<SsiRow>("CaseKey", "text", "built-in", "One case: R + OTReservationID, else AdmissionNo on the day, else the row", s => s.CaseKey),
        F<SsiRow>("SourceWeek", "date", "built-in", "The week whose upload the row came from (a later upload is fresher)", s => s.SourceWeek),
    ];

    private static readonly SourceField[] ApprovalFields =
    [
        F<KpiApprovalRow>("RowNo", "number", "column", "Row number in the file", a => a.RowNo),
        F<KpiApprovalRow>("ApprovalNo", "text", "column", "ApprovalNo", a => a.ApprovalNo),
        F<KpiApprovalRow>("ApprovalStatus", "text", "column", "Approved, Partial Approved, DisApproved, In Progress, Cancelled", a => a.ApprovalStatus),
        F<KpiApprovalRow>("ApprovalType", "text", "column", "INPATIENT, INTERBRANCH REFERRAL, …", a => a.ApprovalType),
        F<KpiApprovalRow>("ApprovalDate", "date", "column", "ApprovalDate", a => a.ApprovalDate),
        F<KpiApprovalRow>("PatientId", "text", "column", "Patient ID (masked in previews)", a => a.PatientId),
        F<KpiApprovalRow>("ClinicName", "text", "column", "Clinic Name with its number prefix, e.g. 3-OB-GYNE: compare with norm(stripPrefix(ClinicName)) in @ListB", a => a.ClinicName),
        F<KpiApprovalRow>("DoctorName", "text", "column", "Doctor Name with its number prefix", a => a.DoctorName),
        F<KpiApprovalRow>("CompanyName", "text", "column", "Insurance company", a => a.CompanyName),
        F<KpiApprovalRow>("LastRemark", "text", "column", "Last Remark", a => a.LastRemark),
        F<KpiApprovalRow>("ReasonCategory", "text", "column", "Rejection reason Category from the report's second sheet", a => a.ReasonCategory),
    ];

    private static readonly SourceField[] CancellationFields =
    [
        F<KpiCancellationRow>("RowNo", "number", "column", "Row number in the file", c => c.RowNo),
        F<KpiCancellationRow>("CancelledOn", "date", "column", "Date of the cancellation, read with the format chosen on import", c => c.CancelledOn),
        F<KpiCancellationRow>("DateText", "text", "column", "The date as written", c => c.DateText),
        F<KpiCancellationRow>("DateNote", "text", "column", "ambiguous · other-format · blank", c => c.DateNote),
        F<KpiCancellationRow>("PatientName", "text", "column", "Patient name (never shown in previews)", c => c.PatientName),
        F<KpiCancellationRow>("PatientId", "text", "column", "Patient ID (masked in previews)", c => c.PatientId),
        F<KpiCancellationRow>("Surgeon", "text", "column", "Surgeon", c => c.Surgeon),
        F<KpiCancellationRow>("ProcedureName", "text", "column", "Procedure", c => c.ProcedureName),
        F<KpiCancellationRow>("Reason", "text", "column", "Reason chosen on the form", c => c.Reason),
        F<KpiCancellationRow>("SpecifyReason", "text", "column", "Specify reason (free text)", c => c.SpecifyReason),
        F<KpiCancellationRow>("Rescheduled", "text", "column", "Yes or No", c => c.Rescheduled),
    ];

    public static readonly SourceDef[] All =
    [
        new(Admissions, "Admission requests (week file)", "The rows of the admissions file uploaded with this week, in file order.", AdmFields),
        new(AdmissionsPool, "Admission requests (all files of the hospital)",
            "Every admissions file uploaded for this hospital, every week: for what happened to a request later and for matching surgeries to requests.", AdmFields),
        new(SsiPool, "SSI report (all uploads of the hospital)", "Every SSI report row uploaded for this hospital: a report often spans several weeks.", SsiFields),
        new(Approvals, "Approval Desk report (week)", "The rows of the Approval Desk report uploaded with this week.", ApprovalFields),
        new(Cancellations, "Same-day cancellation form (week)", "The rows of the cancellation form uploaded with this week.", CancellationFields),
    ];

    public static SourceDef? Find(string key) => All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The context objects every expression can read: Week.*, Hospital.*, Entries.*.</summary>
    public static readonly (string Object, string Field, string Type, string Description)[] ContextFields =
    [
        ("Week", "Start", "date", "The Sunday that starts the reporting week"),
        ("Week", "End", "date", "The Sunday after the week (exclusive)"),
        ("Week", "Title", "text", "The week's title"),
        ("Week", "ElectiveCasesPerformed", "number", "Cases performed typed on the week (overrides the count in A6 and D6); blank = not typed"),
        ("Hospital", "Name", "text", "The hospital's name"),
        ("Hospital", "Slug", "text", "The hospital's link name"),
        ("Hospital", "CapacityHours", "number", "Staffed OR hours a week (Settings → Hospitals)"),
        ("Entries", "AnaesthesiaMinutes", "number", "Average anaesthesia minutes entered on the week (weeks with no SSI report)"),
        ("Entries", "AnaesthesiaCases", "number", "Cases the entered anaesthesia minutes cover"),
    ];

    /// <summary>A source row as a formula row (built once per row and shared: steps copy before they add fields).</summary>
    public static FormulaRow Row(SourceDef source, object item)
    {
        var r = new FormulaRow();
        foreach (var f in source.Fields) r.Set(f.Name, f.Get(item));
        return r;
    }
}
