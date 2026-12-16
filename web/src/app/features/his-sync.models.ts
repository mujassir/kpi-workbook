// The HIS sync page's contract (HisSyncEndpoints.cs and SyncReads.cs on the server).

export type SourceKind = 'admissions' | 'approvals' | 'cancellations' | 'ssi';
export const SOURCES: SourceKind[] = ['admissions', 'approvals', 'cancellations', 'ssi'];
export const SOURCE_LABEL: Record<string, string> = { admissions: 'Admissions', approvals: 'Approval Desk', cancellations: 'Cancellations', ssi: 'SSI' };
export type Mode = 'Running' | 'Paused' | 'Stopped';

export interface SyncProblem { hospital: string | null; projectId: string | null; message: string; until: string | null; }
export interface SyncWorker {
  state: string; offline: boolean; startedAt: string | null; lastTickAt: string | null; machine: string | null; appVersion: string | null;
  backfillDone: number; backfillTotal: number; backfillWindowOpen: boolean; lastDirectoryRefreshAt: string | null; directoryError: string | null;
  nextCurrentWeekRun: string | null; nextRecentWeeksRun: string | null; droppedLogEntries: number; problems: SyncProblem[];
}
export interface SyncControl {
  mode: Mode; pausedUntil: string | null; reason: string | null; modeChangedBy: string | null; modeChangedAt: string | null;
  applyToDashboards: boolean; currentWeekMinutes: number; recentWeeks: number; recentWeeksAtMinute: number; backfillWeeks: number;
  backfillFromHour: number | null; backfillToHour: number | null; maxParallelHospitals: number; updatedBy: string | null; updatedAt: string | null;
}
export interface SyncSourceControl { kind: SourceKind; enabled: boolean; commandTimeoutSec: number; defaultCommandTimeoutSec: number; updatedBy: string | null; updatedAt: string | null; }
export interface SyncCell {
  source: SourceKind; on: boolean; done: number; total: number; failed: number; running: number; queued: number;
  lastCheckedAt: string | null; lastChangedAt: string | null; lastError: string | null; color: string;
}
export interface SyncHospitalView {
  projectId: string; hospital: string; hisName: string | null; setupId: string | null; foundInHis: boolean; hisSeenAt: string | null;
  enabled: boolean; mode: Mode; effectiveMode: Mode; pausedUntil: string | null; reason: string | null; changedBy: string | null;
  applyToDashboards: boolean; backfillFrom: string | null; sources: SyncCell[]; problems: string[];
}
export interface SyncOverview {
  now: string; worker: SyncWorker;
  mode: { mode: Mode; effectiveMode: Mode; pausedUntil: string | null; reason: string | null; changedBy: string | null; changedAt: string | null };
  control: SyncControl; sourceControls: SyncSourceControl[];
  counts: { running: number; queued: number; failed24h: number; done24h: number; exceptions24h: number | null };
  hospitals: SyncHospitalView[];
}
export interface ApplyResult { hospital: string; created: number; updated: number; unchanged: number; locked: string[]; rejected: string[]; waiting: string[]; }
export interface ApplyStatus { lastRunAt: string | null; lastAppliedAt: string | null; lastError: string | null; pending: number; state: string; lastBatch: ApplyResult[]; }
export interface KpiHospital { id: string; slug: string; name: string; }
export interface OverviewResponse {
  configured: boolean; enabled?: boolean; hasConnection?: boolean; uiUrl?: string | null; error?: string | null;
  overview?: SyncOverview; apply?: ApplyStatus; weeksByOrigin?: Record<string, Record<string, number>>; kpiHospitals: KpiHospital[];
}
export interface SyncJob {
  id: number; hospital: string; projectId: string; source: SourceKind; weekStart: string; trigger: string; status: string;
  queuedAt: string; startedAt: string | null; finishedAt: string | null; rowCount: number | null; changed: boolean | null; error: string | null; durationMs: number | null;
}
export interface JobsPage { total: number; jobs: SyncJob[]; queuedByTrigger: Record<string, number>; }
export interface FailingWeek { hospitalSlug: string; source: SourceKind; weekStart: string; error: string | null; attempts: number; nextRetryAt: string | null; lastCheckedAt: string | null; }
export interface SyncRequest { id: number; kind: string; hospitalSlug: string | null; source: string | null; fromWeek: string | null; toWeek: string | null; requestedBy: string; createdAt: string; doneAt: string | null; result: string | null; }
export interface LockedWeek { id: string; title: string; weekStart: string; createdBy: string; updatedAt: string; hospital: string; hospitalName: string; }
export interface WeekCell { source: SourceKind; status: string | null; rowCount: number; lastCheckedAt: string | null; lastChangedAt: string | null; error: string | null; attempts: number; nextRetryAt: string | null; job: string | null; }
export interface HospitalWeek {
  weekStart: string; title: string; sources: WeekCell[];
  week: { id: string; title: string; weekStart: string; origin: string; imported: boolean; syncedAt: string | null } | null;
}
export interface HospitalControl {
  projectId: string; hospitalSlug: string; enabled: boolean; mode: Mode; pausedUntil: string | null; reason: string | null;
  modeChangedBy: string | null; modeChangedAt: string | null;
  admissionsOn: boolean; approvalsOn: boolean; cancellationsOn: boolean; ssiOn: boolean; applyToDashboards: boolean; backfillFrom: string | null;
  createdBy: string; createdAt: string; updatedBy: string | null; updatedAt: string | null;
}
export interface Range { min: number; max: number; label: string; }
export interface ControlLogEntry { id: number; at: string; userName: string; scope: string; setting: string; oldValue: string | null; newValue: string | null; reason: string | null; }
export interface ControlsResponse {
  control: SyncControl | null; defaults: SyncControl | null; hospitals: HospitalControl[]; sources: SyncSourceControl[];
  limits: { currentWeekMinutes: Range; recentWeeks: Range; backfillWeeks: Range; hour: Range; maxParallelHospitals: Range; commandTimeoutSec: Range };
  log: ControlLogEntry[];
}
export interface HisProject { projectId: string; setupId: string | null; name: string | null; seenAt: string; current: boolean; usedBy: string | null; }

/** Server times are UTC without a zone marker. */
export function utc(d: string | null | undefined): Date | null {
  if (!d) return null;
  return new Date(/Z$|[+-]\d\d:\d\d$/.test(d) ? d : d + 'Z');
}
export function when(d: string | null | undefined): string {
  const x = utc(d);
  return x ? x.toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }) : '—';
}
export function ago(d: string | null | undefined): string {
  const x = utc(d);
  if (!x) return 'never';
  const s = Math.round((Date.now() - x.getTime()) / 1000);
  if (s < 0) return 'in ' + (s > -3600 ? `${Math.round(-s / 60)} min` : `${Math.round(-s / 3600)} h`);
  return s < 60 ? `${s}s ago` : s < 3600 ? `${Math.round(s / 60)} min ago` : s < 86400 ? `${Math.round(s / 3600)} h ago` : `${Math.round(s / 86400)} d ago`;
}
export function weekRange(d: string | null | undefined): string {
  if (!d) return '—';
  const s = new Date(d.slice(0, 10) + 'T00:00:00'), e = new Date(s);
  e.setDate(s.getDate() + 6);
  const o: Intl.DateTimeFormatOptions = { day: '2-digit', month: 'short' };
  return `${s.toLocaleDateString('en-GB', o)} – ${e.toLocaleDateString('en-GB', o)} ${e.getFullYear()}`;
}
export function hhmm(minutes: number): string { return `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`; }
/** A datetime-local input's value (local time) as an ISO instant, or null. */
export function localToIso(v: string): string | null { return v ? new Date(v).toISOString() : null; }
