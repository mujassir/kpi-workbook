// The API's contract (KpiModels.cs on the server).
export interface KpiWeekSummary {
  id: string; title: string; weekStart: string; weekEnd: string; weekStartFixed: boolean; electiveCasesPerformed: number | null;
  admissionFile: string | null; admissionRows: number; approvalFile: string | null; approvalRows: number;
  cancellationFile: string | null; cancellationRows: number; createdBy: string; createdAt: string; updatedBy: string; updatedAt: string;
  kpis: Record<string, number | null>; status: string;
}
export interface KpiValue {
  code: string; name: string; unit: '%' | 'days'; better: 'higher' | 'lower'; method: string; source: string;
  value: number | null; numerator: number | null; denominator: number | null; basis: number | null;
  baseline: number | null; target: number | null; status: 'on' | 'off' | 'none' | 'nodata'; gap: number | null;
}
export interface ClinicConversion { clinic: string; requests: number; orDone: number; rate: number | null; }
export interface DoctorCount { rank: number; doctor: string; requests: number; }
export interface LeadCase { rank: number; patientId: string | null; patientName: string | null; doctor: string | null; clinic: string | null; requestNo: string | null; days: number; }
export interface StatusCount { status: string; count: number; share: number | null; }
export interface ApprovalGroup { name: string; approved: number; partial: number; disApproved: number; inProgress: number; cancelled: number; rate: number | null; }
export interface ReasonCount { reason: string; count: number; share: number | null; }
export interface Rejection { no: number; approvalNo: string; approvalDate: string | null; clinic: string | null; doctor: string | null; company: string | null; remark: string | null;
  /** From the rejection reason mapping in Settings; null when no rule matches. */ category: string | null; rule: string | null; }
export interface CancellationCase { rowNo: number; date: string | null; patientId: string | null; patientName: string | null; surgeon: string | null; procedure: string | null;
  reason: string | null; specifyReason: string | null; rescheduled: string | null; counted: boolean; problem: string | null; }
export interface Check { check: string; result: string; status: string; hint: string; }
export interface KpiWeekResult {
  week: KpiWeekSummary; kpis: KpiValue[];
  opd: { requests: number; orDone: number; clinics: ClinicConversion[]; conversionChart: ClinicConversion[]; topDoctors: DoctorCount[]; bottomDoctors: DoctorCount[];
    requestToClearAbove: LeadCase[]; clearToReservationAbove: LeadCase[]; };
  er: { requests: number; orDone: number; clinics: ClinicConversion[]; };
  insurance: { statuses: StatusCount[]; decided: number; byClinic: ApprovalGroup[]; clinicChart: ApprovalGroup[]; doctorChart: ApprovalGroup[];
    reasons: ReasonCount[]; rejections: number; uncategorised: number; rejectionList: Rejection[]; };
  booking: { cancellations: number; electiveCasesPerformed: number | null; rescheduled: number; rate: number | null; rescheduledRate: number | null;
    rateNotRescheduled: number | null; rateRescheduled: number | null; reasons: ReasonCount[]; cases: CancellationCase[]; };
  checks: Check[]; rejectionCategories: string[]; cancellationReasons: string[];
}
export interface TrendSeries { code: string; name: string; unit: '%' | 'days'; better: string; baseline: number | null; target: number | null; }
export interface Trends { kpis: TrendSeries[]; weeks: { id: string; title: string; weekStart: string; values: Record<string, number | null>; }[]; }
export interface TargetDto { code: string; name: string; unit: '%' | 'days'; better: string; baseline: number | null; target: number | null; }
export interface RuleDto { phrase: string; category: string; }
export interface Settings { clinics: string[]; targets: TargetDto[]; rejectionRules: RuleDto[]; surgeons: SurgeonDto[]; }
export interface SurgeonDto { id: string; displayName: string; reportName: string | null; employeeNo: string | null; specialty: string | null; }
export interface UserDto { id: string; userName: string; displayName: string; role: string; hasPassword: boolean; lastSignInAt: string | null; lockedUntil: string | null; }
export const REJECTION_CATEGORIES = ['Policy', 'Technical', 'Need Medical Justification', 'Wrong Code', 'Others'];
