import { Injectable, computed, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Api } from './api';
import { apiResource } from './resource';

/** A KPI section of a custom dashboard: its header ('' for none) and its KPI widgets, in order. */
export interface DashSection { title: string | null; codes: string[]; }
export type ListWidth = 'half' | 'full';
/** A list widget on a page: which one, its title (null: the built-in one) and its width. */
export interface DashList { key: ListKey; title: string | null; width: ListWidth; }
export interface DashLayout { sections: DashSection[]; lists: DashList[]; }

/** A custom dashboard, under "Custom dashboards" in the menu. Seeded: a copy of one of the app's own pages. */
export interface CustomDashboard {
  key: string; label: string; title: string; purpose: string; icon: string; sortOrder: number; status: 'active' | 'retired'; seeded: boolean;
  layout: DashLayout; createdBy: string; createdAt: string; updatedBy: string; updatedAt: string;
}
/** A page's menu entry and heading (Settings → Custom dashboards). Key only when adding or cloning. */
export interface CustomDashboardEdit { key?: string; label: string; title: string; purpose: string | null; icon: string | null; }

/** What importing a dashboards file changes (or changed, when applied): one line per dashboard added or changed. */
export interface DashboardsImportResult {
  applied: boolean; fileName: string | null; exportedBy: string | null; exportedAt: string | null;
  changes: { kind: string; subject: string; summary: string }[]; warnings: string[];
}

/** The list widgets: the tables and breakdowns of the app's dashboards. */
export type ListKey = 'compare' | 'elective' | 'opdClinics' | 'erClinics' | 'reasons' | 'breakdown' | 'rooms' | 'clinicCases'
  | 'aboveClear' | 'aboveReservation' | 'cancellations' | 'rejections' | 'checks';
export const LIST_WIDGETS: { key: ListKey; title: string; about: string; width: ListWidth }[] = [
  { key: 'compare', title: 'Every KPI — this week against the previous week', about: 'Every KPI with the previous week, the change, the 8-week trend, the 4-week rolling value and the target.', width: 'full' },
  { key: 'elective', title: 'A9 · Elective (OPD) share of performed cases', about: 'Cases performed this week by clinic or specialty, split OPD / ER.', width: 'half' },
  { key: 'opdClinics', title: 'OPD requests with an OR reservation, by clinic', about: 'OPD admission requests and how many got an OR reservation.', width: 'half' },
  { key: 'erClinics', title: 'ER requests that reached surgery within 14 days, by clinic', about: 'ER admission requests and how many reached surgery.', width: 'full' },
  { key: 'reasons', title: 'B7 · Cancellation reasons', about: 'Same-day cancellations by reason category.', width: 'half' },
  { key: 'breakdown', title: 'Cancellation breakdown — rescheduled vs not', about: 'The cancellation rate split into rescheduled and not, with the counts.', width: 'half' },
  { key: 'rooms', title: 'By OR room', about: 'Cases, room minutes, first cases on time and turnover per OR room.', width: 'half' },
  { key: 'clinicCases', title: 'By specialty / clinic', about: 'Cases and mean room and operation time per specialty (SSI report) or clinic.', width: 'half' },
  { key: 'aboveClear', title: 'Request → anaesthesia clearance above target', about: 'OPD cases whose request-to-clearance time is above the target, worst first.', width: 'half' },
  { key: 'aboveReservation', title: 'Clearance → OR reservation above target', about: 'OPD cases whose clearance-to-reservation time is above the target, worst first.', width: 'half' },
  { key: 'cancellations', title: 'Same-day cancellations', about: 'Every row of the cancellations file, with its category and whether it is counted.', width: 'full' },
  { key: 'rejections', title: 'Insurance rejections', about: 'DisApproved approvals in scope, with their rejection category.', width: 'full' },
  { key: 'checks', title: 'Data checks', about: "The week's data checks: READY when nothing reads CHECK.", width: 'full' },
];
export const LIST_WIDGET = new Map(LIST_WIDGETS.map(w => [w.key, w]));

/** The icons a page can have in the menu (the API accepts these). */
export const DASH_ICONS = ['dashboard', 'op-dashboard', 'er-dashboard', 'or-dashboard', 'ip-dashboard', 'calendar', 'periods', 'data-quality', 'list', 'shield',
  'info', 'star', 'layers', 'reports', 'doctors', 'hospital', 'profitability', 'compare'];

/** The custom dashboards, read once for the whole app (the menu, the pages, Settings); written by group admins. */
@Injectable({ providedIn: 'root' })
export class CustomDashboards {
  private api = inject(Api);
  res = apiResource<CustomDashboard[]>(() => 'kpi/dashboards/pages');
  all = computed(() => this.res.value() ?? []);
  /** The pages in the menu, in order. */
  active = computed(() => this.all().filter(p => p.status === 'active'));
  page(key: string): CustomDashboard | undefined { return this.all().find(p => p.key === key); }
  reload(): void { this.res.reload(); }

  private async run<T>(call: Promise<T>): Promise<T> { const r = await call; this.res.reload(); return r; }
  add(e: CustomDashboardEdit) { return this.run(firstValueFrom(this.api.post<CustomDashboard>('kpi/dashboards/pages', e))); }
  clone(from: string, e: CustomDashboardEdit) { return this.run(firstValueFrom(this.api.post<CustomDashboard>(`kpi/dashboards/pages/${from}/clone`, e))); }
  edit(key: string, e: CustomDashboardEdit) { return this.run(firstValueFrom(this.api.put<CustomDashboard>(`kpi/dashboards/pages/${key}`, e))); }
  saveLayout(key: string, title: string, purpose: string, layout: DashLayout) {
    return this.run(firstValueFrom(this.api.put<CustomDashboard>(`kpi/dashboards/pages/${key}/layout`, { title, purpose, ...layout })));
  }
  resetLayout(key: string) { return this.run(firstValueFrom(this.api.delete<CustomDashboard>(`kpi/dashboards/pages/${key}/layout`))); }
  retire(key: string) { return this.run(firstValueFrom(this.api.post<CustomDashboard>(`kpi/dashboards/pages/${key}/retire`, {}))); }
  restore(key: string) { return this.run(firstValueFrom(this.api.post<CustomDashboard>(`kpi/dashboards/pages/${key}/restore`, {}))); }
  order(keys: string[]) { return this.run(firstValueFrom(this.api.put<CustomDashboard[]>('kpi/dashboards/pages/order', { keys }))); }
  importFile(body: unknown, fileName: string, apply: boolean) {
    const call = firstValueFrom(this.api.post<DashboardsImportResult>(
      `kpi/dashboards/pages/import?apply=${apply}&fileName=${encodeURIComponent(fileName)}`, body));
    return apply ? this.run(call) : call;
  }
  remove(key: string) { return this.run(firstValueFrom(this.api.delete(`kpi/dashboards/pages/${key}`))); }
}
