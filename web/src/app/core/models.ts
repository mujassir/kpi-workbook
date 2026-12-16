// The API's contract (KpiModels.cs on the server).
export type Unit = '%' | 'days' | 'min' | 'hours' | 'count';
export type Better = 'higher' | 'lower' | 'none';
/** A KPI group's key: A to D are built in; group admins add others (KPI Engine → KPI groups). */
export type KpiGroupKey = string;
export const GROUP_NAMES: Record<string, string> = { A: 'Headline KPIs', B: 'Data quality', C: 'Intra-op KPIs', D: 'Supporting KPIs' };

export interface HospitalRef { id: string; slug: string; name: string; }
export interface HospitalDto extends HospitalRef {
  /** OR capacity: the staffed OR hours a week, all rooms together (C13 OR utilisation). */
  capacityHours: number | null; weeks: number;
}

export interface KpiWeekSummary {
  id: string; hospital: HospitalRef; title: string; weekStart: string; weekEnd: string; weekStartFixed: boolean; electiveCasesPerformed: number | null;
  admissionFile: string | null; admissionRows: number; approvalFile: string | null; approvalRows: number;
  cancellationFile: string | null; cancellationRows: number; ssiFile: string | null; ssiRows: number;
  /** The week holds only KPI values imported from a compiled WDS workbook (importedFrom). */ imported: boolean; importedFrom: string | null;
  createdBy: string; createdAt: string; updatedBy: string; updatedAt: string;
  kpis: Record<string, number | null>; status: string;
  /** Where the week's rows come from: an upload, the HIS sync, or a compiled-workbook import. */ origin?: 'upload' | 'sync' | 'imported'; syncedAt?: string | null;
}
export interface KpiValue {
  code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; method: string; source: string;
  value: number | null; numerator: number | null; denominator: number | null; basis: number | null; detail: string | null;
  baseline: number | null; target: number | null; status: 'on' | 'off' | 'none' | 'nodata'; gap: number | null;
}
export interface ClinicRequests { clinic: string; requests: number; reached: number; rate: number | null; }
export interface DoctorCount { rank: number; doctor: string; clinic: string | null; requests: number; }
/** patientId is masked: only the last 3 characters show. */
export interface LeadCase { rank: number; patientId: string | null; doctor: string | null; clinic: string | null; requestNo: string | null; days: number; }
export interface StatusCount { status: string; count: number; share: number | null; }
export interface ApprovalGroup { name: string; approved: number; partial: number; disApproved: number; inProgress: number; cancelled: number; rate: number | null; }
export interface ReasonCount { reason: string; count: number; share: number | null; }
export interface Rejection { no: number; approvalNo: string; approvalDate: string | null; clinic: string | null; doctor: string | null; company: string | null; remark: string | null;
  /** A rejection category of the settings, or Unclassified. */ category: string; /** The matched phrase, or "report" when the report's own sheet gave it. */ rule: string | null; }
export interface CancellationCase { rowNo: number; date: string | null; patientId: string | null; patientName: string | null; surgeon: string | null; procedure: string | null;
  reason: string | null; specifyReason: string | null; rescheduled: string | null; counted: boolean; problem: string | null;
  /** From the cancellation reason mapping (rows counted in the week); rule = "form" or the matched phrase. */ category: string | null; rule: string | null; }
export interface Check { check: string; result: string; status: string; hint: string; }
export interface Room { room: string; cases: number; roomMinutes: number; firstCases: number; firstOnTime: number; meanTurnover: number | null; }
export interface ClinicCases { clinic: string; cases: number; meanRoomMinutes: number | null; meanOperationMinutes: number | null; }
export interface OriginCount { clinic: string; cases: number; opd: number; er: number; unknown: number; elective: number | null; }
/** Entered on the week: the anaesthesia duration, used only when no SSI report covers the week. */
export interface WeekEntries { anaesthesiaMinutes: number | null; anaesthesiaCases: number | null; }

export interface KpiWeekResult {
  week: KpiWeekSummary; kpis: KpiValue[];
  opd: { requests: number; reserved: number; clinics: ClinicRequests[]; doctors: DoctorCount[];
    requestToClearAbove: LeadCase[]; clearToReservationAbove: LeadCase[]; clearTarget: number | null; reservationTarget: number | null; };
  er: { requests: number; reachedSurgery: number; clinics: ClinicRequests[]; };
  insurance: { statuses: StatusCount[]; decided: number; byClinic: ApprovalGroup[]; byDoctor: ApprovalGroup[]; reasons: ReasonCount[];
    rejections: number; duplicatesRemoved: number; reasonsFromReport: boolean; rejectionList: Rejection[]; };
  booking: { cancellations: number; casesPerformed: number; casesTyped: boolean; /** typed · ssi · admissions */ casesSource: string; rescheduled: number; noShows: number; rate: number | null; rescheduledRate: number | null;
    rateNotRescheduled: number | null; rateRescheduled: number | null; reasons: ReasonCount[]; cases: CancellationCase[]; };
  intraOp: { /** ssi · admissions (no SSI report covers the week) · none */ source: string; cases: number; casesWithTimes: number; rooms: Room[]; clinics: ClinicCases[];
    overrun: number | null; earlyFinish: number | null; staffedMinutes: number | null; sessionsSet: boolean;
    matched: number; opd: number; er: number; originUnknown: number; origins: OriginCount[]; };
  entries: WeekEntries; clinicsA: string[];
  checks: Check[]; rejectionCategories: string[]; cancellationCategories: string[];
}

export interface KpiCompare { code: string; value: number | null; previous: number | null; change: number | null;
  direction: 'better' | 'worse' | 'same' | null; rolling4: number | null; trend: (number | null)[]; }
export interface WeekComparison { weekId: string; previous: { id: string; title: string } | null; kpis: KpiCompare[]; }

export interface TrendSeries { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; baseline: number | null; target: number | null; }
export interface Trends { hospital: HospitalRef | null; kpis: TrendSeries[]; weeks: { id: string; title: string; weekStart: string; values: Record<string, number | null>; }[]; }

export interface GroupCell { weekId: string | null; value: number | null; previous: number | null; change: number | null; direction: 'better' | 'worse' | 'same' | null;
  status: 'on' | 'off' | 'none' | 'nodata'; basis: number | null;
  /** The baseline and target that apply: the hospital's own, else the group's. */ baseline: number | null; target: number | null; }
export interface GroupRow { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; target: number | null;
  hospitals: Record<string, GroupCell>; total: GroupCell; best: string | null; worst: string | null; method: string; source: string; }
export interface GroupOverview { weekStart: string | null; weekEnd: string | null; weekStarts: string[];
  hospitals: { slug: string; name: string; weekId: string | null; weekTitle: string | null; status: string | null; }[]; kpis: GroupRow[]; }

/** For a hospital: baseline / target are its overrides (null = the group's applies), shown beside groupBaseline / groupTarget. */
export interface TargetDto { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; baseline: number | null; target: number | null;
  groupBaseline?: number | null; groupTarget?: number | null; }
export interface RuleDto { phrase: string; category: string; }
export interface CategoryDto { name: string; noShow: boolean; }
export interface Settings { hospital: string | null; clinicsA: string[]; clinicsB: string[]; targets: TargetDto[]; rejectionRules: RuleDto[]; surgeons: SurgeonDto[];
  /** Unclassified is built in and not listed. */ rejectionCategories: string[]; cancellationCategories: CategoryDto[]; cancellationRules: RuleDto[]; }
export interface SurgeonDto { id: string; displayName: string; reportName: string | null; employeeNo: string | null; specialty: string | null; }
export interface UserDto { id: string; userName: string; displayName: string; role: string; hospital: string | null; hasPassword: boolean; lastSignInAt: string | null; lockedUntil: string | null; }
/** The category of a rejection or cancellation no category fits: built in. */
export const UNCLASSIFIED = 'Unclassified';

/** How the cancellation form's dates read with the format chosen on import. */
export interface DateCheck { format: 'dmy' | 'mdy'; rows: number; read: number; first: string | null; last: string | null; inWeek: number;
  ambiguous: number; otherFormat: number; unreadable: number; suggest: 'dmy' | 'mdy' | null; }
export const DATE_FORMATS: { value: 'dmy' | 'mdy'; label: string }[] = [{ value: 'dmy', label: 'DD/MM/YYYY' }, { value: 'mdy', label: 'MM/DD/YYYY' }];

export interface PastWeekColumn { col: number; header: string; label: string | null; weekStart: string | null; values: Record<string, number | null>;
  existing: { id: string; title: string } | null; existingImported: boolean; }
export interface PastWeeksPreview { fileName: string; hospital: string; kpis: TargetDto[]; weeks: PastWeekColumn[]; notes: string[]; }
export interface PastWeeksResult { created: number; replaced: number; skipped: string[]; }
