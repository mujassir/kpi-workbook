import { Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Auth, toApiError } from '../core/auth';
import { CustomDashboards, DashLayout, DashList, LIST_WIDGET, LIST_WIDGETS, ListKey } from '../core/custom-dashboards';
import { formatDec } from '../core/decimal';
import { HospitalStore } from '../core/hospital';
import { KpiGroups } from '../core/kpi-groups';
import {
  CancellationCase, Check, ClinicCases, ClinicRequests, KpiCompare, KpiValue, KpiWeekResult, LeadCase, OriginCount, ReasonCount, Rejection, Room, UNCLASSIFIED,
} from '../core/models';
import { WeekStore } from '../core/week';
import { BarRow, CHARTS, ChartSeries } from '../shared/charts';
import { Confirm } from '../shared/confirm';
import { Icon } from '../shared/icon';
import { KpiInfo, Spark, changeText, chipKind, dirArrow, dmy, kpiText } from '../shared/kpi';
import { Col, UI } from '../shared/ui';
import { KpiTiles } from './dashboard-tiles';

const pctCol = (r: { rate: number | null }) => r.rate === null ? null : r.rate * 100;

/** One list widget's content (its title is the page's): the tables and breakdowns of the app's own dashboards. */
@Component({
  selector: 'v-list-widget',
  imports: [RouterLink, KpiInfo, Spark, ...CHARTS, ...UI],
  template: `
    @let r = result();
    @switch (key()) {
      @case ('compare') {
        <p class="muted">Change in percentage points for rates. Green = better, red = worse, by the KPI's direction. The trend shows the last 8 weeks of this hospital.</p>
        <div class="scroll">
          <table class="cmp">
            <thead><tr><th>KPI</th><th class="n">This week</th><th class="n">Previous</th><th class="n">Change</th><th>Trend</th><th class="n">4-week rolling</th><th class="n">Target</th><th>Status</th></tr></thead>
            @for (g of kpiGroups.keys(); track g) {
              <tbody>
                <tr class="grp"><th colspan="8">{{ kpiGroups.name(g) }}</th></tr>
                @for (k of inGroup(g); track k.code) {
                  <tr>
                    <td><span class="code">{{ k.code }}</span> {{ k.name }} <v-kpi-info [kpi]="k" /></td>
                    <td class="n strong">{{ kt(k.value, k.unit) }}</td>
                    <td class="n">{{ kt(c(k.code)?.previous, k.unit) }}</td>
                    <td [class]="'n ' + (c(k.code)?.direction ?? '')">{{ arrow(c(k.code)?.direction, c(k.code)?.change) }} {{ ct(c(k.code)?.change, k.unit) }}</td>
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
      }
      @case ('elective') {
        <v-table [rows]="r.intraOp.origins" [columns]="originCols" caption="Elective share by clinic" />
        <p class="faint">Cases performed this week ({{ r.intraOp.source === 'ssi' ? 'SSI report' : 'admissions file' }}); origin from the matched admission request.
          {{ r.intraOp.originUnknown }} of {{ r.intraOp.cases }} case(s) have no match and are left out.</p>
      }
      @case ('opdClinics') {
        <v-table [rows]="r.opd.clinics" [columns]="requestCols('Reserved')" caption="OPD by clinic"
          [total]="{ clinic: 'All OPD requests', requests: r.opd.requests, reached: r.opd.reserved, rate: r.opd.requests ? r.opd.reserved / r.opd.requests : null }" />
      }
      @case ('erClinics') {
        <v-table [rows]="r.er.clinics" [columns]="requestCols('Reached surgery')" caption="ER by clinic"
          [total]="{ clinic: 'All ER requests', requests: r.er.requests, reached: r.er.reachedSurgery, rate: r.er.requests ? r.er.reachedSurgery / r.er.requests : null }" />
      }
      @case ('reasons') {
        <v-table [rows]="r.booking.reasons" [columns]="reasonCols" caption="Cancellation reasons" [total]="{ reason: 'Total', count: sum(r.booking.reasons), share: sum(r.booking.reasons) ? 1 : null }" />
        <p class="faint">Categories from the cancellation reason mapping in Settings.</p>
      }
      @case ('breakdown') {
        @if (r.booking.rate !== null) {
          <v-columns [rows]="breakdown(r)" [series]="rateSeries" [format]="pct" [tickFormat]="pct" />
          <p class="faint">Cancellation rate {{ kt(r.booking.rate, '%') }} = not rescheduled {{ kt(r.booking.rateNotRescheduled, '%') }} + rescheduled {{ kt(r.booking.rateRescheduled, '%') }}.</p>
        } @else { <p class="faint">No cases performed or cancellations this week.</p> }
        <dl class="kv">
          <dt>Same-day cancellations</dt><dd>{{ r.booking.cancellations }}</dd>
          <dt>Cases performed</dt><dd>{{ r.booking.casesPerformed }}</dd>
          <dt>Rescheduled = Yes</dt><dd>{{ r.booking.rescheduled }}</dd>
          <dt>Patient no-show</dt><dd>{{ r.booking.noShows }}</dd>
        </dl>
      }
      @case ('rooms') {
        <v-table [rows]="r.intraOp.rooms" [columns]="roomCols" caption="OR rooms" />
        <p class="faint">{{ r.intraOp.casesWithTimes }} of {{ r.intraOp.cases }} cases have room and operation times.</p>
      }
      @case ('clinicCases') {
        <v-table [rows]="r.intraOp.clinics" [columns]="clinicCaseCols" caption="Cases by clinic" />
        <dl class="kv">
          <dt>Over the booked duration by &gt; 15%</dt><dd>{{ kt(r.intraOp.overrun, '%') }}</dd>
          <dt>Under the booked duration by &gt; 15%</dt><dd>{{ kt(r.intraOp.earlyFinish, '%') }}</dd>
        </dl>
      }
      @case ('aboveClear') {
        <p class="muted">{{ r.opd.requestToClearAbove.length }} OPD case(s) above {{ kt(r.opd.clearTarget, 'days') }}, worst first.</p>
        <v-table [rows]="r.opd.requestToClearAbove" [columns]="leadCols" caption="Above target, request to clearance" />
      }
      @case ('aboveReservation') {
        <p class="muted">{{ r.opd.clearToReservationAbove.length }} OPD case(s) above {{ kt(r.opd.reservationTarget, 'days') }}, worst first.</p>
        <v-table [rows]="r.opd.clearToReservationAbove" [columns]="leadCols" caption="Above target, clearance to reservation" />
      }
      @case ('cancellations') {
        <v-table [rows]="r.booking.cases" [columns]="caseCols" caption="Cancellations" empty="No cancellations file, or no rows in it." />
      }
      @case ('rejections') {
        <v-table [rows]="r.insurance.rejectionList" [columns]="rejCols" caption="Insurance rejections" empty="No rejections this week." />
      }
      @case ('checks') {
        <v-table [rows]="r.checks" [columns]="checkCols" caption="Data checks" [pageSize]="50" />
        <p class="faint">To fix a check, open the <a [routerLink]="['/weeks', r.week.id]">week's details</a>.</p>
      }
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .scroll { overflow-x: auto; }
    .faint, .muted { margin: 8px 0 0; }
    .muted:first-child { margin: 0 0 8px; }
    .kv { margin-top: 10px; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; }
    table.cmp { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.cmp th, table.cmp td { text-align: left; padding: 9px 10px; border-bottom: 1px solid var(--border); white-space: nowrap; }
    table.cmp thead th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; }
    table.cmp tr.grp th { padding-top: 14px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--accent-strong); }
    table.cmp td:first-child { white-space: normal; min-width: 240px; }
    table.cmp .n { text-align: right; font-variant-numeric: tabular-nums; }
    table.cmp .strong { font-weight: 700; }
    table.cmp .better { color: var(--good); font-weight: 600; } table.cmp .worse { color: var(--bad); font-weight: 600; } table.cmp .same { color: var(--text-3); }
    .st { font-size: 12px; font-weight: 600; } .st.on { color: var(--good); } .st.off { color: var(--bad); } .st.none, .st.nodata { color: var(--text-3); }
  `,
})
export class ListWidget {
  key = input.required<ListKey>();
  result = input.required<KpiWeekResult>();
  cmp = input.required<(code: string) => KpiCompare | null>();
  kpiGroups = inject(KpiGroups);
  kt = kpiText; ct = changeText; arrow = dirArrow;
  c = (code: string) => this.cmp()(code);
  pct = (v: number): string => `${formatDec(String(v), 1)}%`;
  rateSeries: ChartSeries[] = [{ name: 'Rate', color: 'var(--chart-1)' }];
  inGroup(g: string): KpiValue[] { return this.result().kpis.filter(k => k.group === g); }
  sum(rows: { count: number }[]): number { return rows.reduce((a, x) => a + x.count, 0); }
  statusWord = (k: KpiValue) => k.status === 'on' ? 'On target' : k.status === 'off' ? 'Off target' : k.status === 'nodata' ? 'No data' : k.better === 'none' ? 'Monitored' : 'No target';
  breakdown(r: KpiWeekResult): BarRow[] {
    return [
      { key: 'rate', label: 'Cancellation rate', values: [(r.booking.rate ?? 0) * 100] },
      { key: 'not', label: 'Not rescheduled', values: [(r.booking.rateNotRescheduled ?? 0) * 100] },
      { key: 'res', label: 'Rescheduled', values: [(r.booking.rateRescheduled ?? 0) * 100] },
    ];
  }
  reasonCols: Col<ReasonCount>[] = [{ key: 'reason', label: 'Reason' }, { key: 'count', label: 'Count', type: 'num', dp: 0 },
    { key: 'share', label: 'Share', type: 'pct', value: r => r.share === null ? null : r.share * 100 }];
  originCols: Col<OriginCount>[] = [{ key: 'clinic', label: 'Clinic / specialty' }, { key: 'cases', label: 'Cases', type: 'num', dp: 0 },
    { key: 'opd', label: 'OPD', type: 'num', dp: 0 }, { key: 'er', label: 'ER', type: 'num', dp: 0 }, { key: 'unknown', label: 'Unknown', type: 'num', dp: 0 },
    { key: 'elective', label: 'Elective', type: 'pct', value: r => r.elective === null ? null : r.elective * 100 }];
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
}

/** A section while editing: an id to track it by, as sections have no key of their own. */
interface EditSection { id: number; title: string; codes: string[]; }
interface Draft { title: string; purpose: string; sections: EditSection[]; lists: DashList[]; }

const TILES_KEY = 'kpi.tileView';
function readTiles(): 'tiles' | 'range' {
  try { return localStorage.getItem(TILES_KEY) === 'range' ? 'range' : 'tiles'; } catch { return 'tiles'; }
}

/**
 * A dashboard (/dashboards/:key) of the selected hospital and week: its KPI sections and list widgets. Group admins edit the
 * whole page in place: its title and subtitle, its sections (header, order, KPI widgets, which move between sections) and its list widgets
 * (order, title, half or full width), saved for every hospital.
 */
@Component({
  selector: 'v-custom-dashboard',
  imports: [FormsModule, RouterLink, Icon, KpiTiles, ListWidget, ...UI],
  template: `
    <v-page [title]="heading()" [purpose]="purpose()" [wide]="true">
      <ng-container actions>
        @if (page() && auth.isGroupAdmin() && store.result.value() && !editing()) {
          <button class="btn" type="button" (click)="startEdit()">Edit page</button>
        }
        @if (page() && hasKpis()) {
          <div class="seg" role="group" aria-label="KPI view">
            <button type="button" [class.on]="tiles() === 'tiles'" [attr.aria-pressed]="tiles() === 'tiles'" (click)="setTiles('tiles')">Tiles</button>
            <button type="button" [class.on]="tiles() === 'range'" [attr.aria-pressed]="tiles() === 'range'" (click)="setTiles('range')">Range</button>
          </div>
        }
      </ng-container>
      <v-state [loading]="(pages.res.isLoading() && !pages.res.value()) || (store.weeks.isLoading() && !store.weeks.value()) || (store.result.isLoading() && !store.result.value())"
               [error]="pages.res.error() || store.weeks.error() || store.result.error()">
        @if (!page()) {
          <section class="card empty">
            <h2>There is no dashboard at /dashboards/{{ key() }}</h2>
            <p class="muted">It may have been deleted.@if (auth.isGroupAdmin()) { See <a routerLink="/settings/dashboards">Settings → Dashboards</a>. }</p>
          </section>
        } @else if (page()!.status === 'retired' && !auth.isGroupAdmin()) {
          <section class="card empty"><h2>{{ page()!.title }} is retired</h2><p class="muted">It is no longer in use.</p></section>
        } @else if (store.weeks.value()?.length === 0) {
          <section class="card empty">
            <h2>No week yet for {{ hospitals.current()?.name }}</h2>
            <p class="muted">Upload the files of a week to see this hospital's dashboards.</p>
            <a class="btn primary" routerLink="/weeks/new" [queryParams]="{ hospital: hospitals.slug() }">Add week</a>
          </section>
        } @else if (store.result.value(); as r) {
          @if (page()!.status === 'retired') {
            <p class="notice" role="status">This dashboard is retired: it is not in the menu. Bring it back in <a routerLink="/settings/dashboards">Settings → Dashboards</a>.</p>
          }
          @if (r.week.imported) {
            <p class="notice" role="status">{{ r.week.title }} was imported from {{ r.week.importedFrom }}: only its KPI values, no breakdowns or lists.
              <a [routerLink]="['/weeks', r.week.id]">Week details</a></p>
          }
          @if (hasC13() && !r.intraOp.sessionsSet) {
            <p class="notice" role="status">OR utilisation (C13) needs the hospital's weekly hour capacity.
              @if (auth.isAdmin()) { <a routerLink="/settings/hospitals">Set them in Settings → Hospitals</a>. } @else { Ask an administrator to set them. }</p>
          }
          @if (editing()) {
            <section class="card title-edit">
              <label class="field">Page title
                <input [ngModel]="draft()!.title" (ngModelChange)="setTitle($event)" maxlength="80" autocomplete="off" [class.bad]="!draft()!.title.trim()" />
              </label>
              <label class="field">Subtitle
                <input [ngModel]="draft()!.purpose" (ngModelChange)="setPurpose($event)" maxlength="300" autocomplete="off" placeholder="The line under the title (optional)" />
              </label>
              <p class="faint">The menu label and icon are set in <a routerLink="/settings/dashboards">Settings → Dashboards</a>.</p>
            </section>
          }

          @for (s of sections(); track s.id; let si = $index, first = $first, last = $last) {
            @if (editing()) {
              <div class="sec-edit" role="group" [attr.aria-label]="'Section ' + (si + 1)">
                <span class="sec-no">Section {{ si + 1 }}</span>
                <input class="sec-title" [ngModel]="s.title" (ngModelChange)="renameSection(s.id, $event)" maxlength="80" placeholder="Section header (optional)"
                       autocomplete="off" [attr.aria-label]="'Header of section ' + (si + 1)" />
                <button type="button" class="ic" (click)="moveSection(si, -1)" [disabled]="first" [attr.aria-label]="'Move section ' + (si + 1) + ' up'" title="Move up">↑</button>
                <button type="button" class="ic" (click)="moveSection(si, 1)" [disabled]="last" [attr.aria-label]="'Move section ' + (si + 1) + ' down'" title="Move down">↓</button>
                <button type="button" class="ic x" (click)="removeSection(s)" [attr.aria-label]="'Remove section ' + (si + 1)" title="Remove the section">×</button>
              </div>
            } @else if (s.title && s.codes.length) {
              <h2 class="sec">{{ s.title }}</h2>
            }
            @if (editing() || s.codes.length) {
              <v-kpi-tiles class="tiles" [kpis]="r.kpis" [codes]="s.codes" [cmp]="c" [mode]="tiles()" [editing]="editing()" [label]="s.title || heading()"
                           dragGroup="custom" [taken]="takenOutside(s.id)" (codesChange)="setCodes(s.id, $event)" />
            }
          }
          @if (editing()) {
            <button type="button" class="btn add-sec" (click)="addSection()" [disabled]="sections().length >= 12"><v-icon name="plus" [size]="16" /> Add a section</button>
          }

          @if (lists().length || editing()) {
            <div class="lists" [class.arranging]="editing()" role="list" aria-label="List widgets">
              @for (w of lists(); track w.key; let i = $index, last = $last) {
                <section class="card lw" role="listitem" [class.full]="w.width === 'full'" [class.over]="editing() && listFrom() !== null && listOver() === i"
                         [class.dragging]="listFrom() === i" [attr.draggable]="editing() ? 'true' : null"
                         (dragstart)="listStart($event, i)" (dragend)="listEnd()" (dragover)="listEnter($event, i)" (drop)="listDrop($event, i)">
                  @if (editing()) {
                    <div class="lw-tools">
                      <span class="grip" aria-hidden="true" title="Drag to move">⠿</span>
                      <input class="lw-title" [ngModel]="w.title ?? ''" (ngModelChange)="renameList(i, $event)" maxlength="80" autocomplete="off"
                             [placeholder]="listTitle(w)" [attr.aria-label]="'Title of ' + listTitle(w)" />
                      <div class="seg sm" role="group" [attr.aria-label]="'Width of ' + listTitle(w)">
                        <button type="button" [class.on]="w.width === 'half'" [attr.aria-pressed]="w.width === 'half'" (click)="setWidth(i, 'half')">Half</button>
                        <button type="button" [class.on]="w.width === 'full'" [attr.aria-pressed]="w.width === 'full'" (click)="setWidth(i, 'full')">Full</button>
                      </div>
                      <button type="button" class="ic" (click)="moveList(i, -1)" [disabled]="i === 0" [attr.aria-label]="'Move ' + listTitle(w) + ' earlier'" title="Move earlier">←</button>
                      <button type="button" class="ic" (click)="moveList(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + listTitle(w) + ' later'" title="Move later">→</button>
                      <button type="button" class="ic x" (click)="removeList(i)" [attr.aria-label]="'Remove ' + listTitle(w)" title="Remove from this page">×</button>
                    </div>
                  } @else {
                    <h2>{{ listTitle(w) }}</h2>
                  }
                  <v-list-widget [key]="w.key" [result]="r" [cmp]="c" />
                </section>
              }
              @if (editing()) {
                <div class="lw add" (dragover)="listEnter($event, lists().length)" (drop)="listDrop($event, lists().length)"
                     [class.over]="listFrom() !== null && listOver() === lists().length">
                  <button type="button" class="plus" (click)="openPicker()" [disabled]="!addableLists().length" aria-haspopup="dialog">
                    <span class="ring"><v-icon name="plus" [size]="30" [stroke]="2.2" /></span>
                    <span>{{ addableLists().length ? 'Add a list widget' : 'Every list widget is on this page' }}</span>
                  </button>
                </div>
              }
            </div>
          }

          @if (editing()) {
            <div class="arrange-bar" role="region" aria-label="Edit page">
              <span><strong>Editing this page</strong> <span class="faint">for every hospital. Last edited by {{ page()!.updatedBy }}, {{ when(page()!.updatedAt) }}.</span></span>
              <span class="sp"></span>
              @if (error()) { <span class="bad" role="alert">{{ error() }}</span> }
              <button class="btn ghost" type="button" (click)="resetPage()" [disabled]="busy()">Default widgets</button>
              <button class="btn" type="button" (click)="cancel()" [disabled]="busy()">Cancel</button>
              <button class="btn primary" type="button" (click)="save()" [disabled]="busy() || !dirty() || !draft()!.title.trim()">{{ busy() ? 'Saving…' : 'Save' }}</button>
            </div>
          }
        }
      </v-state>
    </v-page>

    <dialog #picker class="picker" aria-label="Add a list widget" (close)="pickerOpen.set(false)" (click)="outside($event)">
      @if (pickerOpen()) {
        <div class="p-head"><h2>Add a list widget</h2><button type="button" class="ic" (click)="closePicker()" aria-label="Close">×</button></div>
        <div class="p-body">
          @for (w of addableLists(); track w.key) {
            <button type="button" class="p-item" (click)="addList(w.key)">
              <strong>{{ w.title }}</strong><span class="faint">{{ w.about }}</span><span class="chip">{{ w.width === 'full' ? 'Full width' : 'Half width' }}</span>
            </button>
          }
        </div>
        <div class="p-foot"><button type="button" class="btn" (click)="closePicker()">Cancel</button></div>
      }
    </dialog>
  `,
  styles: `
    .empty { display: grid; gap: 10px; justify-items: start; }
    .sec { font-size: 16px; margin: 18px 0 12px; }
    .sec:first-child { margin-top: 0; }
    .tiles { display: block; }
    .tiles + .tiles, .tiles + .sec-edit, .tiles + .sec { margin-top: 16px; }
    .title-edit { margin-bottom: 16px; }
    .title-edit .field { display: grid; gap: 6px; font-size: 13px; font-weight: 600; max-width: 560px; }
    .title-edit .field + .field { margin-top: 12px; }
    .title-edit input { font-size: 16px; }
    .title-edit p { margin: 8px 0 0; font-size: 12.5px; }
    input.bad { border-color: var(--bad); }
    .sec-edit { display: flex; align-items: center; gap: 8px; margin: 0 0 10px; padding: 8px 10px; border: 1px dashed var(--accent); border-radius: 12px; background: var(--accent-soft); }
    .sec-no { font-size: 12px; font-weight: 650; color: var(--accent-strong); white-space: nowrap; }
    .sec-title { flex: 1; min-width: 0; font-size: 15px; font-weight: 600; }
    .ic { display: inline-grid; place-items: center; width: 28px; height: 28px; padding: 0; border: 1px solid var(--border); border-radius: 8px; background: var(--surface-solid);
      color: var(--text-2); cursor: pointer; font-size: 14px; line-height: 1; flex: none; }
    .ic:hover:not(:disabled) { color: var(--text); border-color: var(--accent); }
    .ic:disabled { opacity: .35; cursor: default; }
    .ic.x:hover:not(:disabled) { color: var(--bad); }
    .add-sec { margin-top: 14px; display: inline-flex; align-items: center; gap: 6px; }
    .lists { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; margin-top: 16px; align-items: start; }
    .lw { min-width: 0; }
    .lw.full { grid-column: 1 / -1; }
    @media (max-width: 900px) { .lists { grid-template-columns: minmax(0, 1fr); } }
    .lw h2 { font-size: 16px; margin: 0 0 12px; }
    .arranging .lw { outline: 1px dashed var(--border-strong, var(--border)); outline-offset: 2px; }
    .arranging .lw[draggable="true"] { cursor: grab; }
    .lw.over { outline: 2px solid var(--accent); }
    .lw.dragging { opacity: .45; }
    .lw-tools { display: flex; align-items: center; gap: 6px; margin-bottom: 12px; flex-wrap: wrap; }
    .grip { color: var(--text-3); cursor: grab; font-size: 16px; }
    .lw-title { flex: 1; min-width: 160px; font-weight: 600; }
    .seg.sm button { padding: 4px 10px; font-size: 12px; }
    .lw.add { display: grid; place-items: center; min-height: 150px; border: 1px dashed var(--border-strong, var(--border)); border-radius: 14px; }
    .plus { all: unset; box-sizing: border-box; display: grid; justify-items: center; gap: 8px; padding: 12px; border-radius: 14px; cursor: pointer; color: var(--text-2); font-size: 13.5px; font-weight: 600; }
    .plus .ring { display: grid; place-items: center; width: 64px; height: 64px; border-radius: 50%; border: 2px solid var(--accent); color: var(--accent); background: var(--accent-soft);
      transition: transform var(--fast), background var(--fast), color var(--fast); }
    .plus:hover:not(:disabled) .ring { transform: scale(1.06); background: var(--accent); color: var(--on-accent, #fff); }
    .plus:focus-visible { box-shadow: var(--ring); }
    .plus:disabled { cursor: default; opacity: .5; }
    .arrange-bar { position: sticky; bottom: 0; z-index: 5; display: flex; gap: 8px 10px; flex-wrap: wrap; align-items: center; padding: 10px 12px; margin-top: 16px;
      background: var(--surface-solid); border: 1px solid var(--accent); border-radius: 12px; box-shadow: var(--shadow-sm); font-size: 13px; }
    .arrange-bar .sp { flex: 1; }
    .arrange-bar .bad { color: var(--bad); }
    dialog.picker { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg, 16px); background: var(--bg, var(--surface-solid)); color: var(--text);
      box-shadow: var(--shadow-lg); width: min(720px, calc(100vw - 48px)); max-height: min(760px, calc(100vh - 48px)); overflow: hidden; }
    dialog.picker[open] { display: flex; flex-direction: column; }
    dialog.picker::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    .p-head { display: flex; align-items: center; gap: 10px; padding: 16px 20px; border-bottom: 1px solid var(--border); background: var(--surface-solid); }
    .p-head h2 { margin: 0; flex: 1; font-size: 18px; }
    .p-body { overflow: auto; padding: 12px 20px; display: grid; gap: 8px; }
    .p-item { all: unset; box-sizing: border-box; display: grid; gap: 4px; padding: 12px 14px; border: 1px solid var(--border); border-radius: 12px; cursor: pointer; background: var(--surface-solid); }
    .p-item:hover, .p-item:focus-visible { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent); }
    .p-item .faint { font-size: 12.5px; }
    .p-item .chip { justify-self: start; font-size: 11px; color: var(--text-3); border: 1px solid var(--border); border-radius: 999px; padding: 1px 8px; }
    .p-foot { display: flex; justify-content: flex-end; padding: 12px 20px; border-top: 1px solid var(--border); background: var(--surface-solid); }
  `,
})
export class CustomDashboardPage {
  /** The page's address, from the route. */
  key = input.required<string>();
  store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  auth = inject(Auth);
  pages = inject(CustomDashboards);
  private ask = inject(Confirm);

  page = computed(() => this.pages.page(this.key()));
  heading = computed(() => {
    const t = (this.editing() ? this.draft()?.title.trim() : null) || this.page()?.title || 'Dashboard';
    const h = this.hospitals.current()?.name;
    return h ? `${h} · ${t}` : t;
  });
  purpose = computed(() => (this.editing() ? this.draft()?.purpose.trim() : this.page()?.purpose) ?? '');
  private cmpMap = computed(() => new Map((this.store.comparison.value()?.kpis ?? []).map(x => [x.code, x])));
  c = (code: string): KpiCompare | null => this.cmpMap().get(code) ?? null;

  tiles = signal<'tiles' | 'range'>(readTiles());
  setTiles(v: 'tiles' | 'range'): void { this.tiles.set(v); try { localStorage.setItem(TILES_KEY, v); } catch { /* storage unavailable */ } }

  // ── The page as shown, or as being edited ──
  editing = signal(false);
  draft = signal<Draft | null>(null);
  busy = signal(false);
  error = signal<string | null>(null);
  private nextId = 1;
  private toDraft(title: string, purpose: string, l: DashLayout): Draft {
    return { title, purpose, sections: l.sections.map(s => ({ id: this.nextId++, title: s.title ?? '', codes: [...s.codes] })), lists: l.lists.map(x => ({ ...x })) };
  }
  /** The saved page as a draft, so the view and the editor read the same shape (ids stay stable while the layout is unchanged). */
  private shownDraft = computed(() => { const p = this.page(); return p ? this.toDraft(p.title, p.purpose ?? '', p.layout) : null; });
  private current = computed(() => (this.editing() ? this.draft() : this.shownDraft()));
  sections = computed(() => this.current()?.sections ?? []);
  lists = computed(() => this.current()?.lists ?? []);
  /** OR utilisation is on the page (it needs the hospital's weekly hour capacity). */
  hasC13 = computed(() => this.sections().some(s => s.codes.some(c => c.toUpperCase() === 'C13')));
  /** The Tiles / Range switch: only when a KPI widget is on the page (as edited, while editing). */
  hasKpis = computed(() => this.sections().some(s => s.codes.length));
  takenOutside = (id: number) => this.sections().filter(s => s.id !== id).flatMap(s => s.codes);

  constructor() {
    // Another page opened from the menu while editing: leave the editor (the route guard asked about unsaved changes).
    effect(() => { this.key(); untracked(() => { this.editing.set(false); this.draft.set(null); }); });
  }

  private layoutOf(d: Draft): DashLayout {
    return { sections: d.sections.map(s => ({ title: s.title.trim(), codes: s.codes })), lists: d.lists.map(l => ({ ...l, title: l.title?.trim() || null })) };
  }
  dirty = computed(() => {
    const d = this.draft(), p = this.page();
    if (!this.editing() || !d || !p) return false;
    return d.title.trim() !== p.title || d.purpose.trim() !== (p.purpose ?? '')
      || JSON.stringify(this.layoutOf(d)) !== JSON.stringify(this.layoutOf(this.toDraft(p.title, p.purpose ?? '', p.layout)));
  });

  startEdit(): void {
    const p = this.page();
    if (!p) return;
    this.draft.set(this.toDraft(p.title, p.purpose ?? '', p.layout));
    this.error.set(null);
    this.editing.set(true);
  }
  async cancel(): Promise<void> {
    if (this.dirty() && !await this.ask.ask({ title: 'Discard the page changes?', ok: 'Discard', danger: true, message: 'The page goes back to how it was saved.' })) return;
    this.editing.set(false); this.draft.set(null); this.error.set(null);
  }
  async save(): Promise<void> {
    const d = this.draft();
    if (!d) return;
    this.busy.set(true); this.error.set(null);
    try {
      await this.pages.saveLayout(this.key(), d.title.trim(), d.purpose.trim(), this.layoutOf(d));
      this.editing.set(false); this.draft.set(null);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
  /** Back to the default page (saved at once): a seeded page as the app's own page shows it, an added one a single empty section. */
  async resetPage(): Promise<void> {
    const p = this.page();
    if (!p) return;
    const what = p.seeded ? 'its first title, subtitle, sections, KPI and list widgets' : 'one empty section and no list widget';
    if (!await this.ask.ask({ title: 'Back to the default widgets?', ok: 'Use the default widgets', danger: true,
      message: `${p.title} goes back to ${what}, for every hospital. Any change not saved is lost.` })) return;
    this.busy.set(true); this.error.set(null);
    try {
      await this.pages.resetLayout(p.key);
      this.editing.set(false); this.draft.set(null);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving the page?', ok: 'Leave without saving', danger: true, message: 'The changes to this page are not saved yet.' });
  }
  when = (iso: string) => new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

  private edit(f: (d: Draft) => Draft): void { this.draft.update(d => (d ? f(d) : d)); }
  setTitle(t: string): void { this.edit(d => ({ ...d, title: t })); }
  setPurpose(t: string): void { this.edit(d => ({ ...d, purpose: t })); }

  // ── Sections ──
  setCodes(id: number, codes: string[]): void { this.edit(d => ({ ...d, sections: d.sections.map(s => (s.id === id ? { ...s, codes } : s)) })); }
  renameSection(id: number, title: string): void { this.edit(d => ({ ...d, sections: d.sections.map(s => (s.id === id ? { ...s, title } : s)) })); }
  addSection(): void { this.edit(d => ({ ...d, sections: [...d.sections, { id: this.nextId++, title: '', codes: [] }] })); }
  moveSection(i: number, by: number): void {
    this.edit(d => { const out = [...d.sections]; const [s] = out.splice(i, 1); out.splice(i + by, 0, s); return { ...d, sections: out }; });
  }
  async removeSection(s: EditSection): Promise<void> {
    if (s.codes.length && !await this.ask.ask({ title: 'Remove the section?', ok: 'Remove', danger: true,
      message: `${s.title || 'The section'} and its ${s.codes.length} KPI widget(s) come off this page (saved with Save).` })) return;
    this.edit(d => ({ ...d, sections: d.sections.filter(x => x.id !== s.id) }));
  }

  // ── List widgets ──
  listTitle(w: DashList): string {
    if (w.title) return w.title;
    const r = this.store.result.value();
    if (w.key === 'clinicCases' && r) return r.intraOp.source === 'ssi' ? 'By specialty' : 'By clinic';
    if (w.key === 'aboveClear' && r) return `Request → anaesthesia clearance above target (${kpiText(r.opd.clearTarget, 'days')})`;
    if (w.key === 'aboveReservation' && r) return `Clearance → OR reservation above target (${kpiText(r.opd.reservationTarget, 'days')})`;
    return LIST_WIDGET.get(w.key)?.title ?? w.key;
  }
  addableLists = computed(() => { const on = new Set(this.lists().map(l => l.key)); return LIST_WIDGETS.filter(w => !on.has(w.key)); });
  private setLists(f: (l: DashList[]) => DashList[]): void { this.edit(d => ({ ...d, lists: f([...d.lists]) })); }
  renameList(i: number, title: string): void { this.setLists(l => l.map((x, j) => (j === i ? { ...x, title } : x))); }
  setWidth(i: number, width: 'half' | 'full'): void { this.setLists(l => l.map((x, j) => (j === i ? { ...x, width } : x))); }
  moveList(i: number, by: number): void { this.setLists(l => { const [x] = l.splice(i, 1); l.splice(i + by, 0, x); return l; }); }
  removeList(i: number): void { this.setLists(l => l.filter((_, j) => j !== i)); }
  addList(key: ListKey): void {
    const w = LIST_WIDGET.get(key)!;
    this.setLists(l => [...l, { key, title: null, width: w.width }]);
    this.closePicker();
  }
  listFrom = signal<number | null>(null);
  listOver = signal<number | null>(null);
  listStart(e: DragEvent, i: number): void {
    if (!this.editing() || (e.target as HTMLElement).closest('input, button')) return;
    this.listFrom.set(i);
    e.dataTransfer?.setData('text/plain', String(i));
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }
  listEnter(e: DragEvent, i: number): void {
    if (!this.editing() || this.listFrom() === null) return;
    e.preventDefault();
    this.listOver.set(i);
  }
  listDrop(e: DragEvent, to: number): void {
    const from = this.listFrom();
    this.listEnd();
    if (!this.editing() || from === null) return;
    e.preventDefault();
    // The dragged widget takes the place of the one it is dropped on (or goes last, dropped on "Add a list widget").
    this.setLists(l => { const [x] = l.splice(from, 1); l.splice(Math.min(to, l.length), 0, x); return l; });
  }
  listEnd(): void { this.listFrom.set(null); this.listOver.set(null); }

  private picker = viewChild.required<ElementRef<HTMLDialogElement>>('picker');
  pickerOpen = signal(false);
  openPicker(): void { this.pickerOpen.set(true); this.picker().nativeElement.showModal(); }
  closePicker(): void { this.picker().nativeElement.close(); }
  outside(e: MouseEvent): void { if (e.target === this.picker().nativeElement) this.closePicker(); }
}
