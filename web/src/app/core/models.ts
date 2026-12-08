// The API's contract (KpiModels.cs on the server).
export type Unit = '%' | 'days' | 'min' | 'hours' | 'count';
export type Better = 'higher' | 'lower' | 'none';
export type KpiGroupKey = 'A' | 'B' | 'C' | 'D';
export const GROUP_NAMES: Record<string, string> = { A: 'Headline KPIs', B: 'Data quality', C: 'Intra-op KPIs', D: 'Supporting KPIs' };

export interface HospitalRef { id: string; slug: string; name: string; }
export interface HospitalDto extends HospitalRef {
  orRooms: string[]; sessionStart: string | null; sessionEnd: string | null; workingDays: number[]; weeks: number;
}

export interface KpiWeekSummary {
  id: string; hospital: HospitalRef; title: string; weekStart: string; weekEnd: string; weekStartFixed: boolean; electiveCasesPerformed: number | null;
  admissionFile: string | null; admissionRows: number; approvalFile: string | null; approvalRows: number;
  cancellationFile: string | null; cancellationRows: number; createdBy: string; createdAt: string; updatedBy: string; updatedAt: string;
  kpis: Record<string, number | null>; status: string;
}
export interface KpiValue {
  code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; method: string; source: string;
  value: number | null; numerator: number | null; denominator: number | null; basis: number | null; detail: string | null;
  baseline: number | null; target: number | null; status: 'on' | 'off' | 'none' | 'nodata'; gap: number | null;
}
export interface ClinicConversion { clinic: string; surgeries: number; consultations: number | null; rate: number | null; }
export interface ClinicRequests { clinic: string; requests: number; reached: number; rate: number | null; }
export interface DoctorCount { rank: number; doctor: string; clinic: string | null; requests: number; }
/** patientId is masked: only the last 3 characters show. */
export interface LeadCase { rank: number; patientId: string | null; doctor: string | null; clinic: string | null; requestNo: string | null; days: number; }
export interface StatusCount { status: string; count: number; share: number | null; }
export interface ApprovalGroup { name: string; approved: number; partial: number; disApproved: number; inProgress: number; cancelled: number; rate: number | null; }
export interface ReasonCount { reason: string; count: number; share: number | null; }
export interface Rejection { no: number; approvalNo: string; approvalDate: string | null; clinic: string | null; doctor: string | null; company: string | null; remark: string | null;
  /** Policy · Medical · Technical · Unclassified. */ category: string; /** The matched phrase, or "report" when the report's own sheet gave it. */ rule: string | null; }
export interface CancellationCase { rowNo: number; date: string | null; patientId: string | null; patientName: string | null; surgeon: string | null; procedure: string | null;
  reason: string | null; specifyReason: string | null; rescheduled: string | null; counted: boolean; problem: string | null; }
export interface Check { check: string; result: string; status: string; hint: string; }
export interface Room { room: string; cases: number; roomMinutes: number; utilisation: number | null; firstCases: number; firstOnTime: number; meanTurnover: number | null; }
export interface ClinicCases { clinic: string; cases: number; meanRoomMinutes: number | null; meanOperationMinutes: number | null; }
export interface WeekEntries { opdConsultations: Record<string, number> | null; anaesthesiaMinutes: number | null; anaesthesiaCases: number | null; }

export interface KpiWeekResult {
  week: KpiWeekSummary; kpis: KpiValue[];
  opd: { requests: number; reserved: number; conversion: ClinicConversion[]; clinics: ClinicRequests[]; doctors: DoctorCount[];
    requestToClearAbove: LeadCase[]; clearToReservationAbove: LeadCase[]; clearTarget: number | null; reservationTarget: number | null; };
  er: { requests: number; reachedSurgery: number; clinics: ClinicRequests[]; };
  insurance: { statuses: StatusCount[]; decided: number; byClinic: ApprovalGroup[]; byDoctor: ApprovalGroup[]; reasons: ReasonCount[];
    rejections: number; duplicatesRemoved: number; reasonsFromReport: boolean; rejectionList: Rejection[]; };
  booking: { cancellations: number; casesPerformed: number; casesTyped: boolean; rescheduled: number; noShows: number; rate: number | null; rescheduledRate: number | null;
    rateNotRescheduled: number | null; rateRescheduled: number | null; reasons: ReasonCount[]; cases: CancellationCase[]; };
  intraOp: { cases: number; casesWithTimes: number; rooms: Room[]; clinics: ClinicCases[]; overrun: number | null; earlyFinish: number | null;
    staffedMinutes: number | null; sessionsSet: boolean; };
  entries: WeekEntries; clinicsA: string[];
  checks: Check[]; rejectionCategories: string[]; cancellationReasons: string[];
}

export interface KpiCompare { code: string; value: number | null; previous: number | null; change: number | null;
  direction: 'better' | 'worse' | 'same' | null; rolling4: number | null; trend: (number | null)[]; }
export interface WeekComparison { weekId: string; previous: { id: string; title: string } | null; kpis: KpiCompare[]; }

export interface TrendSeries { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; baseline: number | null; target: number | null; }
export interface Trends { hospital: HospitalRef | null; kpis: TrendSeries[]; weeks: { id: string; title: string; weekStart: string; values: Record<string, number | null>; }[]; }

export interface GroupCell { weekId: string | null; value: number | null; previous: number | null; change: number | null; direction: 'better' | 'worse' | 'same' | null;
  status: 'on' | 'off' | 'none' | 'nodata'; basis: number | null; }
export interface GroupRow { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; target: number | null;
  hospitals: Record<string, GroupCell>; total: GroupCell; best: string | null; worst: string | null; method: string; source: string; }
export interface GroupOverview { weekStart: string | null; weekEnd: string | null; weekStarts: string[];
  hospitals: { slug: string; name: string; weekId: string | null; weekTitle: string | null; status: string | null; }[]; kpis: GroupRow[]; }

/** For a hospital: baseline / target are its overrides (null = the group's applies), shown beside groupBaseline / groupTarget. */
export interface TargetDto { code: string; group: KpiGroupKey; name: string; unit: Unit; better: Better; baseline: number | null; target: number | null;
  groupBaseline?: number | null; groupTarget?: number | null; }
export interface RuleDto { phrase: string; category: string; }
export interface Settings { hospital: string | null; clinicsA: string[]; clinicsB: string[]; targets: TargetDto[]; rejectionRules: RuleDto[]; surgeons: SurgeonDto[]; }
export interface SurgeonDto { id: string; displayName: string; reportName: string | null; employeeNo: string | null; specialty: string | null; }
export interface UserDto { id: string; userName: string; displayName: string; role: string; hospital: string | null; hasPassword: boolean; lastSignInAt: string | null; lockedUntil: string | null; }
export const REJECTION_CATEGORIES = ['Policy', 'Medical', 'Technical', 'Unclassified'];
