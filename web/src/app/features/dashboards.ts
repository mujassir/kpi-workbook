import { Component, computed, inject, input, signal } from '@angular/core';
import { KpiGroups } from '../core/kpi-groups';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { API } from '../core/api';
import { formatDec } from '../core/decimal';
import { HospitalStore } from '../core/hospital';
import {
  CancellationCase, Check, ClinicCases, ClinicRequests, GroupCell, GroupOverview, GroupRow,
  KpiCompare, KpiValue, KpiWeekResult, LeadCase, OriginCount, ReasonCount, Rejection, Room, Trends, TrendSeries, UNCLASSIFIED,
} from '../core/models';
import { apiResource } from '../core/resource';
import { WeekStore } from '../core/week';
import { BarRow, CHARTS, ChartSeries } from '../shared/charts';
import { Download } from '../shared/download';
import { Info, KpiInfo, MiniRange, RangeDomain, Spark, rangeDomain, betterText, changeText, chipKind, dirArrow, dmy, kpiText, weekLabel } from '../shared/kpi';
import { Col, UI } from '../shared/ui';
import { Confirm } from '../shared/confirm';
import { Auth, toApiError } from '../core/auth';
import { DashboardLayouts, KpiTiles, TileSection, defaultTiles } from './dashboard-tiles';

export type View = 'overview' | 'opd' | 'er' | 'booking' | 'intraop' | 'supporting' | 'cancellations' | 'rejections' | 'above' | 'checks';

const TITLES: Record<View, { title: string; purpose: string }> = {
  overview: { title: 'Overview', purpose: 'The headline KPIs and every KPI against the previous week.' },
  opd: { title: 'OPD admission request to OR', purpose: 'Lead times, OR reservation, the elective share of cases, insurance rejection and the doctors.' },
  er: { title: 'ER admission request to surgery', purpose: 'ER requests that reached surgery within 14 days, by clinic.' },
  booking: { title: 'Booking', purpose: 'Same-day cancellations, rescheduling and no-shows.' },
  intraop: { title: 'Intra-op', purpose: 'Surgical volume, theatre time, on-time starts, turnover, out-of-hours cases and OR utilisation, from the SSI report.' },
  supporting: { title: 'Supporting KPIs', purpose: 'Volumes, insurance approval and pending cases, and the data quality of the week.' },
  cancellations: { title: 'Same-day cancellations', purpose: 'The rows of the cancellations file. Only rows dated inside the week are counted.' },
  rejections: { title: 'Insurance rejections', purpose: 'DisApproved approvals in scope, with their category from the rejection reason mapping.' },
  above: { title: 'Above-target cases', purpose: 'OPD cases whose lead time is above the target, worst first. Patient IDs are masked.' },
  checks: { title: 'Data checks', purpose: 'READY when nothing reads CHECK.' },
};

/** The KPI tile sections of each dashboard page. */
const SECTIONS: Partial<Record<View, TileSection[]>> = {
  overview: ['overview'], opd: ['opd'], er: ['er'], booking: ['booking'], intraop: ['intraop'], supporting: ['supporting', 'quality'],
};

const pctCol = (r: { rate: number | null }) => r.rate === null ? null : r.rate * 100;

const TILES_KEY = 'kpi.tileView';
const TILE_VIEWS: View[] = ['overview', 'opd', 'er', 'booking', 'intraop', 'supporting'];
function readTiles(): 'tiles' | 'range' {
  try { return localStorage.getItem(TILES_KEY) === 'range' ? 'range' : 'tiles'; } catch { return 'tiles'; }
}

const GROUP_SHOW_KEY = 'kpi.groupShow';
type GroupShow = 'numbers' | 'graph' | 'both';
function readGroupShow(): GroupShow {
  try { const v = localStorage.getItem(GROUP_SHOW_KEY); return v === 'numbers' || v === 'graph' ? v : 'both'; } catch { return 'both'; }
}

/** Every dashboard of the selected hospital and week (the pickers at the top). Which one comes from the route. */
@Component({
  selector: 'v-dashboard',
  imports: [RouterLink, Info, KpiInfo, KpiTiles, Spark, Download, ...CHARTS, ...UI],
  template: `
    <v-page [title]="pageTitle()" [purpose]="purpose()" [wide]="view() === 'rejections'">
      <ng-container actions>
        @if (hasTiles() && auth.isGroupAdmin() && store.result.value() && !editing()) {
          <button class="btn" type="button" (click)="arrange()">Edit KPI widgets</button>
        }
        @if (hasTiles()) {
          <div class="seg" role="group" aria-label="KPI view">
            <button type="button" [class.on]="tiles() === 'tiles'" [attr.aria-pressed]="tiles() === 'tiles'" (click)="setTiles('tiles')">Tiles</button>
            <button type="button" [class.on]="tiles() === 'range'" [attr.aria-pressed]="tiles() === 'range'" (click)="setTiles('range')">Range</button>
          </div>
        }
        @if (store.result.value(); as r) {
          @if (view() === 'overview') {
            <v-download [url]="API + '/kpi/weeks/' + r.week.id + '/export'" label="Download Excel output" preparing="Preparing the workbook…" fallbackName="OR Performance.xlsx" />
          }
        }
      </ng-container>
      <v-state [loading]="(store.weeks.isLoading() && !store.weeks.value()) || (store.result.isLoading() && !store.result.value()) || (hasTiles() && layouts.res.isLoading() && !layouts.res.value())" [error]="store.weeks.error() || store.result.error()">
        @if (store.weeks.value()?.length === 0) {
          <section class="card empty">
            <h2>No week yet for {{ hospitals.current()?.name }}</h2>
            <p class="muted">Upload the files of a week to see this hospital's dashboards.</p>
            <a class="btn primary" routerLink="/weeks/new" [queryParams]="{ hospital: hospitals.slug() }">Add week</a>
          </section>
        } @else if (store.result.value(); as r) {
          @if (r.week.imported) {
            <p class="notice" role="status">{{ r.week.title }} was imported from {{ r.week.importedFrom }}: only its KPI values, no breakdowns or lists.
              <a [routerLink]="['/weeks', r.week.id]">Week details</a></p>
          }
          @switch (view()) {
            @case ('overview') {
              <h2 class="sec">Headline KPIs</h2>
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('overview', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="Headline KPIs" (codesChange)="setDraft('overview', $event)" />
              <section class="card" style="margin-top:16px">
                <h2>Every KPI — this week against the previous week</h2>
                <p class="muted">Change in percentage points for rates. Green = better, red = worse, by the KPI's direction. The trend shows the last 8 weeks of this hospital.</p>
                <div class="scroll">
                  <table class="cmp">
                    <thead><tr><th>KPI</th><th class="n">This week</th><th class="n">Previous</th><th class="n">Change</th><th>Trend</th><th class="n">4-week rolling</th><th class="n">Target</th><th>Status</th></tr></thead>
                    @for (g of groups; track g) {
                      <tbody>
                        <tr class="grp"><th colspan="8">{{ groupName(g) }}</th></tr>
                        @for (k of group(r, g); track k.code) {
                          <tr>
                            <td><span class="code">{{ k.code }}</span> {{ k.name }} <v-kpi-info [kpi]="k" /></td>
                            <td class="n strong">{{ kt(k.value, k.unit) }}</td>
                            <td class="n">{{ kt(c(k.code)?.previous, k.unit) }}</td>
                            <td class="n" [class]="'n ' + (c(k.code)?.direction ?? '')">{{ arrow(c(k.code)?.direction, c(k.code)?.change) }} {{ ct(c(k.code)?.change, k.unit) }}</td>
                            <td><v-spark [values]="c(k.code)?.trend ?? []" [direction]="c(k.code)?.direction" [label]="k.name" /></td>
                            <td class="n">{{ kt(c(k.code)?.rolling4, k.unit) }}</td>
                            <td class="n">{{ kt(k.target, k.unit) }}</td>
                            <td><span [class]="'st ' + k.status">{{ statusWord(k) }}</span></td>
                          </tr>
                        }
                      </tbody>
                    }
                  </table>
                </div>
              </section>
            }
            @case ('opd') {
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('opd', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="OPD KPIs" (codesChange)="setDraft('opd', $event)" />
              <div class="grid two" style="margin-top:14px">
                <section class="card">
                  <h2>A9 · Elective (OPD) share of performed cases
                    <v-info label="About this table">Cases performed this week ({{ r.intraOp.source === 'ssi' ? 'SSI report' : 'admissions file' }}) by {{ r.intraOp.source === 'ssi' ? 'specialty' : 'clinic' }}.
                    Origin from the matched admission request's Admitted From ER; {{ r.intraOp.originUnknown }} of {{ r.intraOp.cases }} case(s) have no match and are left out.</v-info></h2>
                  <v-table [rows]="r.intraOp.origins" [columns]="originCols" caption="Elective share by clinic" />
                </section>
                <section class="card">
                  <h2>OPD requests with an OR reservation, by clinic</h2>
                  <v-table [rows]="r.opd.clinics" [columns]="requestCols('Reserved')" caption="OPD by clinic"
                    [total]="{ clinic: 'All OPD requests', requests: r.opd.requests, reached: r.opd.reserved, rate: r.opd.requests ? r.opd.reserved / r.opd.requests : null }" />
                </section>
              </div>
            }
            @case ('er') {
<v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('er', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="ER KPIs" (codesChange)="setDraft('er', $event)" />
              <section class="card" style="margin-top:14px">
                <h2>ER requests that reached surgery within 14 days, by clinic</h2>
                <v-table [rows]="r.er.clinics" [columns]="requestCols('Reached surgery')" caption="ER by clinic"
                  [total]="{ clinic: 'All ER requests', requests: r.er.requests, reached: r.er.reachedSurgery, rate: r.er.requests ? r.er.reachedSurgery / r.er.requests : null }" />
              </section>
            }
            @case ('booking') {
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('booking', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="Booking KPIs" (codesChange)="setDraft('booking', $event)" />
              <div class="grid two" style="margin-top:14px">
                <section class="card">
                  <h2>B7 · Cancellation reasons</h2>
                  <v-table [rows]="r.booking.reasons" [columns]="reasonCols" caption="Cancellation reasons" [total]="{ reason: 'Total', count: sum(r.booking.reasons), share: sum(r.booking.reasons) ? 1 : null }" />
                  <p class="faint">Categories from the @if (auth.isGroupAdmin()) { <a routerLink="/settings/cancellation-rules">cancellation reason mapping</a> } @else { cancellation reason mapping } in Settings.
                    <a routerLink="/dashboards/cancellations" [queryParams]="{ week: r.week.id }">See every cancellation</a></p>
                </section>
                <section class="card">
                  <h2>Cancellation breakdown — rescheduled vs not</h2>
                  @if (r.booking.rate !== null) {
                    <v-columns [rows]="breakdown(r)" [series]="rateSeries" [format]="pctFmt2" [tickFormat]="pctFmt2" />
                    <p class="faint">Cancellation rate {{ kt(r.booking.rate, '%') }} = not rescheduled {{ kt(r.booking.rateNotRescheduled, '%') }} + rescheduled {{ kt(r.booking.rateRescheduled, '%') }}.</p>
                  } @else { <p class="faint">No cases performed or cancellations this week.</p> }
                  <dl class="kv" style="margin-top:10px">
                    <dt>Same-day cancellations</dt><dd>{{ r.booking.cancellations }}</dd>
                    <dt>Cases performed</dt><dd>{{ r.booking.casesPerformed }} {{ casesFrom(r.booking.casesSource) }}</dd>
                    <dt>Rescheduled = Yes</dt><dd>{{ r.booking.rescheduled }}</dd>
                    <dt>Patient no-show</dt><dd>{{ r.booking.noShows }}</dd>
                  </dl>
                </section>
              </div>
            }
            @case ('intraop') {
              @if (r.intraOp.source === 'admissions') {
                <p class="notice">No SSI report covers this week: the cases come from the admissions files.
                  @if (auth.canAddWeek()) { Upload the SSI report on a <a [routerLink]="['/weeks', r.week.id]">week's details</a> (any week: its cases are matched by surgery date). }</p>
              }
              @if (!r.intraOp.sessionsSet) {
                <p class="notice">OR utilisation (C13) needs the hospital's weekly hour capacity.
                  @if (auth.isAdmin()) { <a routerLink="/settings/hospitals">Set them in Settings → Hospitals</a>. } @else { Ask an administrator to set them. }</p>
              }
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('intraop', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="Intra-op KPIs" (codesChange)="setDraft('intraop', $event)" />
              <div class="grid two" style="margin-top:14px">
                <section class="card">
                  <h2>By OR room</h2>
                  <v-table [rows]="r.intraOp.rooms" [columns]="roomCols" caption="OR rooms" />
                  <p class="faint">{{ r.intraOp.casesWithTimes }} of {{ r.intraOp.cases }} cases have room and operation times.
                    @if (r.intraOp.staffedMinutes) { Staffed this week: {{ r.intraOp.staffedMinutes.toLocaleString() }} min. }</p>
                </section>
                <section class="card">
                  <h2>{{ r.intraOp.source === 'ssi' ? 'By specialty' : 'By clinic' }}</h2>
                  <v-table [rows]="r.intraOp.clinics" [columns]="clinicCaseCols" caption="Cases by clinic" />
                  @if (r.intraOp.source === 'ssi') { <p class="faint">{{ r.intraOp.matched }} of {{ r.intraOp.cases }} cases matched to an admission request (their reserved start and duration feed C7–C11).</p> }
                  <dl class="kv" style="margin-top:10px">
                    <dt>Over the booked duration by &gt; 15%</dt><dd>{{ kt(r.intraOp.overrun, '%') }}</dd>
                    <dt>Under the booked duration by &gt; 15%</dt><dd>{{ kt(r.intraOp.earlyFinish, '%') }}</dd>
                  </dl>
                </section>
              </div>
            }
            @case ('supporting') {
              <h2 class="sec">Supporting KPIs</h2>
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('supporting', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="Supporting KPIs" (codesChange)="setDraft('supporting', $event)" />
              <h2 class="sec">Data quality</h2>
              <v-kpi-tiles [kpis]="r.kpis" [codes]="tilesOf('quality', r)" [cmp]="c" [mode]="tiles()" [editing]="editing()" label="Data quality KPIs" (codesChange)="setDraft('quality', $event)" />
            }
            @case ('cancellations') {
              <v-table [rows]="r.booking.cases" [columns]="caseCols" caption="Cancellations" empty="No cancellations file, or no rows in it." />
            }
            @case ('rejections') {
              <v-table [rows]="r.insurance.rejectionList" [columns]="rejCols" caption="Insurance rejections" empty="No rejections this week." />
            }
            @case ('above') {
              <div class="grid two">
                <section class="card">
                  <h2>Request → anaesthesia clearance above target ({{ kt(r.opd.clearTarget, 'days') }})</h2>
                  <p class="muted">{{ r.opd.requestToClearAbove.length }} OPD case(s), worst first.</p>
                  <v-table [rows]="r.opd.requestToClearAbove" [columns]="leadCols" caption="Above target, request to clearance" />
                </section>
                <section class="card">
                  <h2>Clearance → OR reservation above target ({{ kt(r.opd.reservationTarget, 'days') }})</h2>
                  <p class="muted">{{ r.opd.clearToReservationAbove.length }} OPD case(s), worst first.</p>
                  <v-table [rows]="r.opd.clearToReservationAbove" [columns]="leadCols" caption="Above target, clearance to reservation" />
                </section>
              </div>
            }
            @case ('checks') {
              <section class="card">
                <v-table [rows]="r.checks" [columns]="checkCols" caption="Data checks" [pageSize]="50" />
                <p class="faint">To fix a check, open the <a [routerLink]="['/weeks', r.week.id]">week's details</a>: replace a file or enter what the files lack.</p>
              </section>
            }
          }
          @if (editing()) {
            <div class="arrange-bar" role="region" aria-label="Edit KPI widgets">
              <span><strong>Editing this page's KPI widgets</strong> <span class="faint">for every hospital. Drag a widget onto another's place, or use its arrows.
                {{ layoutNote() }}</span></span>
              <span class="sp"></span>
              @if (layoutError()) { <span class="bad" role="alert">{{ layoutError() }}</span> }
              <button class="btn ghost" type="button" (click)="resetTiles(r)" [disabled]="layoutBusy()">Default widgets</button>
              <button class="btn" type="button" (click)="cancelArrange()" [disabled]="layoutBusy()">Cancel</button>
              <button class="btn primary" type="button" (click)="saveTiles(r)" [disabled]="layoutBusy() || !layoutDirty()">{{ layoutBusy() ? 'Saving…' : 'Save' }}</button>
            </div>
          }
        }
      </v-state>
    </v-page>
  `,
  styles: `
    .sec { font-size: 16px; margin: 18px 0 12px; }
    .sec:first-of-type { margin-top: 0; }
    .grid.kpis { grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); grid-auto-rows: 1fr; align-items: stretch; }
    .empty { display: grid; gap: 10px; justify-items: start; }
    .scroll { overflow-x: auto; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; }
    table.cmp { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.cmp th, table.cmp td { text-align: left; padding: 9px 10px; border-bottom: 1px solid var(--border); white-space: nowrap; }
    table.cmp thead th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; }
    table.cmp tr.grp th { padding-top: 14px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--accent-strong); }
    table.cmp td:first-child { white-space: normal; min-width: 240px; }
    table.cmp .n { text-align: right; font-variant-numeric: tabular-nums; }
    table.cmp .strong { font-weight: 700; }
    table.cmp .better { color: var(--good); font-weight: 600; } table.cmp .worse { color: var(--bad); font-weight: 600; } table.cmp .same { color: var(--text-3); }
    .arrange-bar { position: sticky; bottom: 0; z-index: 5; display: flex; gap: 8px 10px; flex-wrap: wrap; align-items: center; padding: 10px 12px; margin-top: 16px;
      background: var(--surface-solid); border: 1px solid var(--accent); border-radius: 12px; box-shadow: var(--shadow-sm); font-size: 13px; }
    .arrange-bar .sp { flex: 1; }
    .arrange-bar .bad { color: var(--bad); }
    .st { font-size: 12px; font-weight: 600; } .st.on { color: var(--good); } .st.off { color: var(--bad); } .st.none, .st.nodata { color: var(--text-3); }
  `,
})
export class Dashboard {
  store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  auth = inject(Auth);
  API = API;
  view = input<View>('overview');
  private kpiGroups = inject(KpiGroups);
  /** The KPI groups in their order (KPI Engine → KPI groups). */
  get groups(): string[] { return this.kpiGroups.keys(); }
  t = computed(() => TITLES[this.view()]);
  pageTitle = computed(() => { const h = this.hospitals.current()?.name; return h ? `${h} · ${this.t().title}` : this.t().title; });
  purpose = computed(() => {
    const r = this.store.result.value();
    if (r && this.view() === 'rejections') {
      // One line: the week, where the categories come from, and how many found one.
      const from = r.insurance.reasonsFromReport ? "the report's reasons sheet and reason mapping" : 'the reason mapping';
      return `${r.week.title} · ${weekLabel(r.week)} · DisApproved approvals in report order · `
        + `${this.categorised(r)} of ${r.insurance.rejections} categorised by ${from}, the rest Unclassified (red).`;
    }
    return r ? `${r.week.title} · ${weekLabel(r.week)}. ${this.t().purpose}` : this.t().purpose;
  });
  private cmpMap = computed(() => new Map((this.store.comparison.value()?.kpis ?? []).map(x => [x.code, x])));
  c = (code: string): KpiCompare | null => this.cmpMap().get(code) ?? null;
  dmy = dmy; kt = kpiText; ct = changeText; arrow = dirArrow; label = weekLabel;
  groupName = (g: string) => this.kpiGroups.name(g);
  statusWord = (k: KpiValue) => k.status === 'on' ? 'On target' : k.status === 'off' ? 'Off target' : k.status === 'nodata' ? 'No data' : k.better === 'none' ? 'Monitored' : 'No target';
  pctFmt2 = (v: number): string => `${formatDec(String(v), 1)}%`;
  /** The dashboards with KPI tiles, which offer the Tiles | Range switch. */
  hasTiles = computed(() => TILE_VIEWS.includes(this.view()));
  /** Tiles or range cards for the KPI tiles of every dashboard; remembered in this browser. */
  tiles = signal<'tiles' | 'range'>(readTiles());
  setTiles(v: 'tiles' | 'range'): void {
    this.tiles.set(v);
    try { localStorage.setItem(TILES_KEY, v); } catch { /* storage unavailable */ }
  }
  rateSeries: ChartSeries[] = [{ name: 'Rate', color: 'var(--chart-1)' }];

  reasonCols: Col<ReasonCount>[] = [{ key: 'reason', label: 'Reason' }, { key: 'count', label: 'Count', type: 'num', dp: 0 },
    { key: 'share', label: 'Share', type: 'pct', value: r => r.share === null ? null : r.share * 100 }];
  originCols: Col<OriginCount>[] = [{ key: 'clinic', label: 'Clinic / specialty' }, { key: 'cases', label: 'Cases', type: 'num', dp: 0 },
    { key: 'opd', label: 'OPD', type: 'num', dp: 0 }, { key: 'er', label: 'ER', type: 'num', dp: 0 }, { key: 'unknown', label: 'Unknown', type: 'num', dp: 0 },
    { key: 'elective', label: 'Elective', type: 'pct', value: r => r.elective === null ? null : r.elective * 100 }];
  casesFrom = (s: string) => s === 'typed' ? '(typed on the week)' : s === 'ssi' ? '(SSI report)' : '(admissions file: no SSI report)';
  requestCols = (reached: string): Col<ClinicRequests>[] => [{ key: 'clinic', label: 'Clinic' }, { key: 'requests', label: 'Requests', type: 'num', dp: 0 },
    { key: 'reached', label: reached, type: 'num', dp: 0 }, { key: 'rate', label: 'Rate', type: 'pct', value: pctCol }];
  roomCols: Col<Room>[] = [{ key: 'room', label: 'Room' }, { key: 'cases', label: 'Cases', type: 'num', dp: 0 },
    { key: 'roomMinutes', label: 'Room minutes', type: 'num', dp: 0 },
    { key: 'firstOnTime', label: 'First cases on time', value: r => `${r.firstOnTime} of ${r.firstCases}` },
    { key: 'meanTurnover', label: 'Mean turnover (min)', type: 'num', dp: 0 }];
  clinicCaseCols: Col<ClinicCases>[] = [{ key: 'clinic', label: 'Clinic' }, { key: 'cases', label: 'Cases', type: 'num', dp: 0 },
    { key: 'meanRoomMinutes', label: 'Mean room time (min)', type: 'num', dp: 0 }, { key: 'meanOperationMinutes', label: 'Mean operation (min)', type: 'num', dp: 0 }];
  leadCols: Col<LeadCase>[] = [{ key: 'rank', label: '#', type: 'num', dp: 0 }, { key: 'patientId', label: 'Patient ID' }, { key: 'doctor', label: 'Doctor', sub: r => r.clinic },
    { key: 'requestNo', label: 'Request no' }, { key: 'days', label: 'Days', type: 'num', dp: 2 }];
  caseCols: Col<CancellationCase>[] = [{ key: 'date', label: 'Date', value: r => r.date ? (r.date.length === 10 ? dmy(r.date) : r.date) : '—' },
    { key: 'patientId', label: 'Patient ID', sub: r => r.patientName }, { key: 'surgeon', label: 'Surgeon' }, { key: 'procedure', label: 'Procedure' },
    { key: 'reason', label: 'Reason', sub: r => r.specifyReason }, { key: 'category', label: 'Category', value: r => r.category ?? '—', sub: r => r.rule && r.rule !== 'form' ? 'rule: ' + r.rule : null },
    { key: 'rescheduled', label: 'Rescheduled' },
    { key: 'problem', label: 'Counted', type: 'chip', value: r => r.counted ? (r.problem ?? 'Yes') : (r.problem ?? 'No'), chip: r => r.problem ? (r.counted ? 'warn' : 'bad') : 'good' }];
  rejCols: Col<Rejection>[] = [{ key: 'no', label: '#', type: 'num', dp: 0 }, { key: 'approvalNo', label: 'Approval no' },
    { key: 'approvalDate', label: 'Date', value: r => r.approvalDate ? dmy(r.approvalDate) : '—' }, { key: 'clinic', label: 'Clinic' }, { key: 'doctor', label: 'Doctor' },
    { key: 'company', label: 'Insurance company' }, { key: 'remark', label: 'Rejection reason (Last Remark)', minWidth: '13rem' },
    { key: 'category', label: 'Category', bad: r => r.category === UNCLASSIFIED,
      sub: r => r.rule ? (r.rule === 'report' ? 'from the report' : 'rule: ' + r.rule) : null }];
  checkCols: Col<Check>[] = [{ key: 'check', label: 'Check', sub: r => r.hint || null }, { key: 'result', label: 'Result' },
    { key: 'status', label: 'Status', type: 'chip', chip: r => chipKind(r.status) }];

  // ── Arranging the KPI tiles (group admins): one layout per section, for every hospital ──
  layouts = inject(DashboardLayouts);
  private ask = inject(Confirm);
  editing = signal(false);
  drafts = signal<Partial<Record<TileSection, string[]>>>({});
  layoutBusy = signal(false);
  layoutError = signal<string | null>(null);
  /** The tile sections of this page. */
  sections = computed<TileSection[]>(() => SECTIONS[this.view()] ?? []);
  tilesOf(s: TileSection, r: KpiWeekResult): string[] {
    return (this.editing() ? this.drafts()[s] : undefined) ?? this.layouts.codes(s, r.kpis);
  }
  setDraft(s: TileSection, codes: string[]): void { this.drafts.update(d => ({ ...d, [s]: codes })); }
  /** The sections whose arranged tiles differ from what is saved. */
  private changed(r: KpiWeekResult): TileSection[] {
    return this.sections().filter(s => { const d = this.drafts()[s]; return d && d.join() !== this.layouts.codes(s, r.kpis).join(); });
  }
  layoutDirty = computed(() => { const r = this.store.result.value(); return !!r && this.editing() && this.changed(r).length > 0; });
  layoutNote = computed(() => {
    const saved = this.sections().map(s => this.layouts.layout(s)).filter(l => !!l);
    if (!saved.length) return 'This page shows its default tiles.';
    const last = saved.reduce((a, b) => (a.updatedAt > b.updatedAt ? a : b));
    return `KPI widgets last edited by ${last.updatedBy}, ${new Date(last.updatedAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}.`;
  });
  arrange(): void { this.drafts.set({}); this.layoutError.set(null); this.editing.set(true); }
  async cancelArrange(): Promise<void> {
    if (this.layoutDirty() && !await this.ask.ask({ title: 'Discard the widget changes?', ok: 'Discard', danger: true, message: 'The KPI widgets go back to how they were saved.' })) return;
    this.editing.set(false); this.drafts.set({}); this.layoutError.set(null);
  }
  /** Every section of the page back to its default tiles (saved with Save). */
  resetTiles(r: KpiWeekResult): void {
    const d: Partial<Record<TileSection, string[]>> = {};
    for (const s of this.sections()) d[s] = defaultTiles(s, r.kpis);
    this.drafts.set(d);
  }
  async saveTiles(r: KpiWeekResult): Promise<void> {
    this.layoutBusy.set(true); this.layoutError.set(null);
    try {
      await this.layouts.save(this.changed(r).map(s => {
        const codes = this.drafts()[s]!;
        return { section: s, codes, isDefault: codes.join() === defaultTiles(s, r.kpis).join() };
      }));
      this.editing.set(false); this.drafts.set({});
    } catch (e) { this.layoutError.set(toApiError(e).message); }
    finally { this.layoutBusy.set(false); }
  }
  async canLeave(): Promise<boolean> {
    if (!this.layoutDirty()) return true;
    return this.ask.ask({ title: 'Leave without saving the KPI widgets?', ok: 'Leave without saving', danger: true, message: 'The KPI widget changes on this page are not saved yet.' });
  }

  k(r: KpiWeekResult, code: string): KpiValue { return r.kpis.find(x => x.code === code)!; }
  group(r: KpiWeekResult, g: string): KpiValue[] { return r.kpis.filter(x => x.group === g); }
  sum(rows: { count: number }[]): number { return rows.reduce((a, x) => a + x.count, 0); }
  categorised(r: KpiWeekResult): number { return r.insurance.rejectionList.filter(x => x.category !== 'Unclassified').length; }
  breakdown(r: KpiWeekResult): BarRow[] {
    return [
      { key: 'rate', label: 'Cancellation rate', values: [(r.booking.rate ?? 0) * 100] },
      { key: 'not', label: 'Not rescheduled', values: [(r.booking.rateNotRescheduled ?? 0) * 100] },
      { key: 'res', label: 'Rescheduled', values: [(r.booking.rateRescheduled ?? 0) * 100] },
    ];
  }
}

/** Every week of the hospital, oldest first: the weekly value against the baseline and the target. */
@Component({
  selector: 'v-trends',
  imports: [...CHARTS, ...UI],
  template: `
    <v-page [title]="(hospitals.current()?.name ?? '') + ' · Trends'" [wide]="true" purpose="Every week of the hospital, oldest first: the weekly value against the baseline and the target. Click a point to open that week.">
      <div class="trend-bar">
        <div class="seg" role="group" aria-label="KPI group">
          @for (g of groups; track g) { <button type="button" [class.on]="group() === g" (click)="group.set(g)">{{ groupName(g) }}</button> }
        </div>
        <div class="seg" role="group" aria-label="Time range">
          @for (r of ranges; track r.months) { <button type="button" [class.on]="months() === r.months" [attr.aria-pressed]="months() === r.months" (click)="months.set(r.months)">{{ r.label }}</button> }
        </div>
      </div>
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        @if (res.value(); as t) {
          @if (!t.weeks.length) { <p class="faint">No week yet.</p> }
          @else if (!weeks(t).length) { <p class="faint">No week in this range.</p> }
          @else {
            <div class="grid two">
              @for (k of shown(t); track k.code) {
                <section class="card">
                  <h2>{{ k.code }} · {{ k.name }}</h2>
                  <p class="muted">Baseline {{ kt(k.baseline, k.unit) }} · target {{ kt(k.target, k.unit) }} · {{ better(k.better) }}</p>
                  <v-line [rows]="rows(t, k)" [series]="series(k)" [format]="fmt(k)" [tickFormat]="fmt(k)" />
                </section>
              }
            </div>
          }
        }
      </v-state>
    </v-page>
  `,
  styles: `
    .trend-bar { display: flex; justify-content: space-between; align-items: center; gap: 8px 16px; flex-wrap: wrap; margin-bottom: 16px; }
  `,
})
export class TrendsPage {
  hospitals = inject(HospitalStore);
  kt = kpiText; better = betterText;
  private kpiGroups = inject(KpiGroups);
  /** The KPI groups in their order (KPI Engine → KPI groups). */
  get groups(): string[] { return this.kpiGroups.keys(); }
  group = signal('A');
  groupName = (g: string) => this.kpiGroups.name(g);
  res = apiResource<Trends>(() => this.hospitals.slug() ? 'kpi/trends' : null, () => ({ hospital: this.hospitals.slug() }));
  shown = (t: Trends) => t.kpis.filter(k => k.group === this.group());
  /** Quick ranges, counted back from the hospital's latest week (not today), so older data still shows. 0 = every week. */
  ranges = [{ months: 1, label: '1M' }, { months: 3, label: '3M' }, { months: 6, label: '6M' }, { months: 12, label: '1Y' }, { months: 0, label: 'All' }];
  months = signal(0);
  weeks(t: Trends): Trends['weeks'] {
    const n = this.months();
    if (!n || !t.weeks.length) return t.weeks;
    const last = t.weeks.reduce((a, w) => w.weekStart > a ? w.weekStart : a, t.weeks[0].weekStart);
    const d = new Date(last + 'T00:00:00Z');
    d.setUTCMonth(d.getUTCMonth() - n);
    const cutoff = d.toISOString().slice(0, 10);
    return t.weeks.filter(w => w.weekStart > cutoff);
  }
  series(k: TrendSeries): ChartSeries[] {
    const s: ChartSeries[] = [{ name: 'Week', color: 'var(--chart-1)' }];
    if (k.baseline !== null) s.push({ name: 'Baseline', color: 'var(--text-3)' });
    if (k.target !== null) s.push({ name: 'Target', color: 'var(--chart-4)' });
    return s;
  }
  rows(t: Trends, k: TrendSeries): BarRow[] {
    const m = k.unit === '%' ? 100 : 1;
    return this.weeks(t).map(w => {
      const v = w.values[k.code];
      const values: (number | null)[] = [v === null || v === undefined ? null : v * m];
      if (k.baseline !== null) values.push(k.baseline * m);
      if (k.target !== null) values.push(k.target * m);
      return { key: w.id, label: w.title.replace(/^Week\s+/i, ''), values, link: '/dashboards/overview', params: { week: w.id } };
    });
  }
  fmt(k: TrendSeries): (v: number) => string {
    return k.unit === '%' ? (v: number) => `${formatDec(String(v), 1)}%` : k.unit === 'days' ? (v: number) => formatDec(String(v), 2) : (v: number) => formatDec(String(v), 0);
  }
}

/** The three hospitals side by side for one reporting week, with the group total. */
@Component({
  selector: 'v-group',
  imports: [FormsModule, RouterLink, Download, KpiInfo, MiniRange, ...UI],
  template: `
    <v-page title="Group overview" [wide]="true" purpose="Every hospital's KPIs for the same reporting week, with the change against its previous week and the group total. Same definitions and rules for every hospital.">
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        @if (res.value(); as g) {
          @if (!g.weekStarts.length) { <section class="card"><p class="faint">No week yet in any hospital.</p></section> }
          @else {
            <div class="hosp">
              @for (h of g.hospitals; track h.slug) {
                <div class="card h">
                  <strong>{{ h.name }}</strong>
                  @if (h.weekId) {
                    <a routerLink="/dashboards/overview" [queryParams]="{ hospital: h.slug, week: h.weekId }">{{ h.weekTitle }}</a>
                    <span [class]="'st ' + (h.status === 'READY' ? 'on' : 'off')">{{ h.status === 'READY' ? 'Data ready' : 'Data checks to look at' }}</span>
                  } @else { <span class="faint">No week uploaded for these dates.</span> }
                </div>
              }
            </div>
            <div class="show-bar">
              <div class="seg" role="group" aria-label="Show">
                @for (o of showOptions; track o.v) {
                  <button type="button" [class.on]="show() === o.v" [attr.aria-pressed]="show() === o.v" (click)="setShow(o.v)">{{ o.label }}</button>
                }
              </div>
              <div class="tools">
                <label class="pick"><span class="sr-only">Week</span>
                  <select [ngModel]="g.weekStart" (ngModelChange)="week.set($event)" aria-label="Reporting week">
                    @for (w of g.weekStarts; track w) { <option [value]="w">{{ weekText(w) }}</option> }
                  </select>
                </label>
                <v-download [url]="exportUrl(g)" label="Download Excel" preparing="Preparing…" fallbackName="OR Performance - Group.xlsx" />
              </div>
            </div>
            <section class="card">
              <div class="scroll">
                <table class="grid-t">
                  <thead>
                    <tr>
                      <th rowspan="2">KPI</th><th rowspan="2" class="n">Target</th>
                      @for (h of g.hospitals; track h.slug) { <th class="n hcol">{{ h.name }}</th> }
                      <th class="n hcol total">Group</th><th rowspan="2">Best</th><th rowspan="2">Worst</th>
                    </tr>
                    <tr>
                      @for (h of g.hospitals; track h.slug) { <th class="n sub">this week · vs prev.</th> }
                      <th class="n sub total">this week · vs prev.</th>
                    </tr>
                  </thead>
                  @for (grp of groups; track grp) {
                    <tbody>
                      <tr class="grp"><th [attr.colspan]="g.hospitals.length + 5">{{ groupName(grp) }}</th></tr>
                      @for (k of rowsOf(g, grp); track k.code) {
                        <tr>
                          <td><span class="code">{{ k.code }}</span> {{ k.name }} <v-kpi-info [kpi]="k" /></td>
                          <td class="n faint">{{ kt(k.target, k.unit) }}</td>
                          @for (h of g.hospitals; track h.slug) {
                            <td class="n cell">
                              @if (k.hospitals[h.slug]; as x) {
                                @if (show() !== 'graph') {
                                  <span [class]="'v ' + x.status">{{ kt(x.value, k.unit) }}</span>
                                  <span [class]="'d ' + (x.direction ?? '')">{{ arrow(x.direction, x.change) }} {{ ct(x.change, k.unit) }}</span>
                                }
                                @if (show() !== 'numbers') { <v-mini-range class="mini" [value]="x.value" [previous]="x.previous" [baseline]="x.baseline" [target]="x.target"
                                              [better]="k.better" [unit]="k.unit" [status]="x.status" [domain]="dom(k)" /> }
                              } @else { <span class="faint">—</span> }
                            </td>
                          }
                          <td class="n cell total">
                            @if (show() !== 'graph') {
                              <span class="v strong">{{ kt(k.total.value, k.unit) }}</span>
                              <span [class]="'d ' + (k.total.direction ?? '')">{{ arrow(k.total.direction, k.total.change) }} {{ ct(k.total.change, k.unit) }}</span>
                            }
                            @if (show() !== 'numbers') {
                              <v-mini-range class="mini" [value]="k.total.value" [previous]="k.total.previous" [baseline]="k.total.baseline" [target]="k.total.target"
                                            [better]="k.better" [unit]="k.unit" [status]="k.total.status" [domain]="dom(k)" />
                            }
                          </td>
                          <td class="bw good">{{ hName(g, k.best) }}</td>
                          <td class="bw bad">{{ hName(g, k.worst) }}</td>
                        </tr>
                      }
                    </tbody>
                  }
                </table>
              </div>
              @if (show() !== 'numbers') { <p class="faint note">Bar: right is better; one scale per row, so the hospitals can be compared. Filled dot this week (green on target, red off),
                hollow dot last week, blue tick the target, grey tick the baseline; the bar is green past the target and red short of it.
                @if (show() === 'graph') { Hover a bar for its figures. }</p> }
              <p class="faint note">Value colour: green on target, red off target (each hospital's own target). Change colour: green better, red worse than the hospital's previous week; rates change in percentage points.
                Group = the three hospitals together: rates are Σ numerators ÷ Σ denominators, means and medians over every case, counts added up.</p>
            </section>
          }
        }
      </v-state>
    </v-page>
  `,
  styles: `
    .pick select { border-radius: 999px; padding: 6px 14px; font-size: 13px; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    .show-bar { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 10px; }
    .tools { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .hosp { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; margin-bottom: 14px; }
    .h { display: grid; gap: 4px; padding: 14px 16px; }
    .h strong { font-size: 15px; }
    .scroll { overflow-x: auto; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; }
    table.grid-t { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.grid-t th, table.grid-t td { text-align: left; padding: 9px 12px; border-bottom: 1px solid var(--border); vertical-align: top; }
    table.grid-t thead th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; white-space: nowrap; }
    table.grid-t thead th.hcol { color: var(--text); font-size: 13px; border-bottom: none; text-transform: none; letter-spacing: 0; }
    table.grid-t thead th.sub { font-weight: 500; font-size: 11px; text-transform: none; letter-spacing: 0; }
    table.grid-t tr.grp th { padding-top: 14px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--accent-strong); }
    table.grid-t td:first-child { min-width: 240px; }
    .n { text-align: right; font-variant-numeric: tabular-nums; }
    .cell { white-space: nowrap; min-width: 120px; }
    .cell .mini { width: 120px; margin: 6px 0 0 auto; }
    .cell .mini:first-child { margin-top: 2px; }
    .cell .v, .cell .d { display: block; }
    .cell .v { font-weight: 600; }
    .cell .v.on { color: var(--good); } .cell .v.off { color: var(--bad); }
    .cell .d { font-size: 11.5px; color: var(--text-3); }
    .cell .d.better { color: var(--good); } .cell .d.worse { color: var(--bad); }
    .total { background: var(--surface-2); }
    .strong { font-weight: 700; }
    .bw { font-size: 12px; white-space: nowrap; } .bw.good { color: var(--good); } .bw.bad { color: var(--bad); }
    .st { font-size: 12px; font-weight: 600; } .st.on { color: var(--good); } .st.off { color: var(--warn, #b45309); }
    .note { margin: 10px 0 0; }
  `,
})
export class GroupPage {
  API = API;
  week = signal<string | null>(null);
  res = apiResource<GroupOverview>(() => 'kpi/group', () => ({ weekStart: this.week() }));
  private kpiGroups = inject(KpiGroups);
  /** The KPI groups in their order (KPI Engine → KPI groups). */
  get groups(): string[] { return this.kpiGroups.keys(); }
  kt = kpiText; ct = changeText; arrow = dirArrow;
  groupName = (g: string) => this.kpiGroups.name(g);
  weekText = (w: string) => { const d = new Date(w + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + 6); return weekLabel({ weekStart: w, weekEnd: d.toISOString().slice(0, 10) }); };
  rowsOf = (g: GroupOverview, grp: string): GroupRow[] => g.kpis.filter(k => k.group === grp);
  hName = (g: GroupOverview, slug: string | null) => slug ? g.hospitals.find(h => h.slug === slug)?.name ?? '' : '—';
  exportUrl = (g: GroupOverview) => `${API}/kpi/group/export` + (g.weekStart ? `?weekStart=${g.weekStart}` : '');
  cell = (x: GroupCell | undefined) => x;
  /** One scale per KPI row: every hospital's and the group's values, previous values, baselines and targets. */
  private domains = computed(() => {
    const g = this.res.value();
    const m = new Map<string, RangeDomain | null>();
    for (const k of g?.kpis ?? [])
      m.set(k.code, rangeDomain([...Object.values(k.hospitals), k.total].flatMap(x => [x.value, x.previous, x.baseline, x.target])));
    return m;
  });
  dom = (k: GroupRow) => this.domains().get(k.code) ?? null;
  /** What each hospital cell shows: the figures, the range bar or both. Remembered in this browser. */
  showOptions: { v: GroupShow; label: string }[] = [{ v: 'numbers', label: 'Numbers' }, { v: 'graph', label: 'Graph' }, { v: 'both', label: 'Both' }];
  show = signal<GroupShow>(readGroupShow());
  setShow(v: GroupShow): void { this.show.set(v); try { localStorage.setItem(GROUP_SHOW_KEY, v); } catch { /* private mode */ } }
}
