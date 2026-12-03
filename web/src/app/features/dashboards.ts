import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Auth } from '../core/auth';
import { formatDec } from '../core/decimal';
import { ApprovalGroup, CancellationCase, Check, ClinicConversion, DoctorCount, KpiValue, KpiWeekResult, LeadCase, ReasonCount, StatusCount, Trends, TrendSeries } from '../core/models';
import { apiResource } from '../core/resource';
import { WeekStore } from '../core/week';
import { BarRow, CHARTS, ChartSeries } from '../shared/charts';
import { KpiCard, chipKind, dmy, kpiText, weekLabel } from '../shared/kpi';
import { Col, UI } from '../shared/ui';

export type View = 'overview' | 'opd' | 'er' | 'booking' | 'cancellations' | 'rejections' | 'above' | 'checks';

const TITLES: Record<View, { title: string; purpose: string }> = {
  overview: { title: 'Overview', purpose: 'The eight weekly KPIs against baseline and target.' },
  opd: { title: 'A · OPD admission request to OR', purpose: 'OPD requests to OR, lead times, insurance rejection and the doctor rankings.' },
  er: { title: 'B · ER admission request to OR', purpose: 'ER requests and their OR conversion, by clinic.' },
  booking: { title: 'C · Booking', purpose: 'Same-day cancellations and rescheduling.' },
  cancellations: { title: 'Same-day cancellations', purpose: 'The rows of the cancellations file. Only rows dated inside the week are counted.' },
  rejections: { title: 'Insurance rejections', purpose: 'DisApproved INPATIENT approvals in the surgical clinics, with the category the rejection mapping gives them.' },
  above: { title: 'Above-target cases', purpose: 'OPD cases whose lead time is above the target, worst first.' },
  checks: { title: 'Data checks', purpose: 'The workbook’s START HERE status list. READY when nothing reads CHECK.' },
};

/** Every dashboard of the selected week (the week picker at the top). Which one comes from the route. */
@Component({
  selector: 'v-dashboard',
  imports: [RouterLink, KpiCard, ...CHARTS, ...UI],
  template: `
    <v-page [title]="t().title" [purpose]="purpose()">
      <v-state [loading]="(store.weeks.isLoading() && !store.weeks.value()) || (store.result.isLoading() && !store.result.value())" [error]="store.weeks.error() || store.result.error()">
        @if (store.weeks.value()?.length === 0) {
          <section class="card empty">
            <h2>No week yet</h2>
            <p class="muted">Upload the three files of a week to see its dashboards.</p>
            <a class="btn primary" routerLink="/weeks/new">New week</a>
          </section>
        } @else if (store.result.value(); as r) {
          @switch (view()) {
            @case ('overview') {
              <h2 class="sec">A · OPD admission request to OR</h2>
              <div class="grid kpis">
                @for (c of ['K1', 'K2', 'K3', 'K4', 'K5']; track c) { <v-kpi-card [kpi]="k(r, c)" /> }
              </div>
              <h2 class="sec">B · ER admission request to OR</h2>
              <div class="grid kpis"><v-kpi-card [kpi]="k(r, 'K8')" /></div>
              <h2 class="sec">C · Booking</h2>
              <div class="grid kpis"><v-kpi-card [kpi]="k(r, 'K6')" /> <v-kpi-card [kpi]="k(r, 'K7')" /></div>
              <section class="card" style="margin-top:14px">
                <h2>This week's data</h2>
                <dl class="kv">
                  <dt>Admission requests file</dt><dd>{{ r.week.admissionFile ?? '—' }} · {{ r.week.admissionRows }} rows</dd>
                  <dt>Approval Desk file</dt><dd>{{ r.week.approvalFile ?? '—' }} · {{ r.week.approvalRows }} rows</dd>
                  <dt>Cancellations file</dt><dd>{{ r.week.cancellationFile ?? 'not uploaded' }} · {{ r.week.cancellationRows }} rows</dd>
                  <dt>Elective cases performed</dt><dd>{{ r.week.electiveCasesPerformed ?? 'not entered' }}</dd>
                  <dt>Data checks</dt><dd><a routerLink="/data-checks" [queryParams]="{ week: r.week.id }">{{ r.week.status === 'READY' ? 'Ready — none failed' : 'Some need attention' }}</a></dd>
                </dl>
              </section>
            }
            @case ('opd') {
              <div class="grid kpis">
                @for (c of ['K1', 'K2', 'K3', 'K4', 'K5']; track c) { <v-kpi-card [kpi]="k(r, c)" /> }
              </div>
              <div class="grid two" style="margin-top:14px">
                <section class="card">
                  <h2>1.1 OR conversion rate by speciality</h2>
                  <p class="muted">The 13 OPD clinics with the most requests this week (latest request per patient), by conversion rate.</p>
                  <v-hbars [rows]="conversionBars(r)" [series]="rateSeries" [format]="pctFmt" [tickFormat]="pctFmt" />
                </section>
                <section class="card">
                  <h2>2.1 Insurance rejection reasons</h2>
                  <v-table [rows]="r.insurance.reasons" [columns]="reasonCols" caption="Rejection reasons" [total]="{ reason: 'Total', count: sum(r.insurance.reasons), share: sum(r.insurance.reasons) ? 1 : null }" />
                  <p class="faint">{{ r.insurance.rejections - r.insurance.uncategorised }} of {{ r.insurance.rejections }} rejections categorised.
                    @if (r.insurance.uncategorised) { <a routerLink="/dashboards/rejections" [queryParams]="{ week: r.week.id }">See the uncategorised</a> }</p>
                  <h2 style="margin-top:14px">Approval status (INPATIENT, surgical clinics)</h2>
                  <v-table [rows]="r.insurance.statuses" [columns]="statusCols" caption="Approval statuses" />
                </section>
                <section class="card">
                  <h2>2.2 Insurance rejection by clinic</h2>
                  <p class="muted">Clinics with at least one DisApproved, by rejection rate. The count is beside each bar.</p>
                  <v-hbars [rows]="groupBars(r.insurance.clinicChart)" [series]="rejSeries" [format]="pctFmt" [tickFormat]="pctFmt" />
                </section>
                <section class="card">
                  <h2>2.3 Insurance rejection by doctor</h2>
                  <p class="muted">Surgeons on the roster with at least one DisApproved (top 16 by rate).</p>
                  <v-hbars [rows]="groupBars(r.insurance.doctorChart)" [series]="rejSeries" [format]="pctFmt" [tickFormat]="pctFmt" />
                </section>
                <section class="card">
                  <h2>Top 10 doctors — OPD admission requests</h2>
                  <v-table [rows]="r.opd.topDoctors" [columns]="doctorCols" caption="Top 10 doctors" />
                </section>
                <section class="card">
                  <h2>Bottom 10 doctors — OPD admission requests</h2>
                  <v-table [rows]="r.opd.bottomDoctors" [columns]="doctorCols" caption="Bottom 10 doctors" />
                </section>
              </div>
              <section class="card" style="margin-top:14px">
                <h2>OPD requests and OR conversion by clinic</h2>
                <v-table [rows]="r.opd.clinics" [columns]="clinicCols" caption="OPD by clinic" [total]="{ clinic: 'All OPD requests', requests: r.opd.requests, orDone: r.opd.orDone, rate: r.opd.requests ? r.opd.orDone / r.opd.requests : null }" />
              </section>
            }
            @case ('er') {
              <div class="grid kpis"><v-kpi-card [kpi]="k(r, 'K8')" /></div>
              <section class="card" style="margin-top:14px">
                <h2>ER requests and OR conversion by clinic</h2>
                <v-table [rows]="r.er.clinics" [columns]="clinicCols" caption="ER by clinic" [total]="{ clinic: 'All ER requests', requests: r.er.requests, orDone: r.er.orDone, rate: r.er.requests ? r.er.orDone / r.er.requests : null }" />
              </section>
            }
            @case ('booking') {
              <div class="grid kpis"><v-kpi-card [kpi]="k(r, 'K6')" /> <v-kpi-card [kpi]="k(r, 'K7')" /></div>
              <div class="grid two" style="margin-top:14px">
                <section class="card">
                  <h2>6.1 Cancellation reasons</h2>
                  <v-table [rows]="r.booking.reasons" [columns]="reasonCols" caption="Cancellation reasons" [total]="{ reason: 'Total', count: sum(r.booking.reasons), share: sum(r.booking.reasons) ? 1 : null }" />
                </section>
                <section class="card">
                  <h2>6.2 Cancellation breakdown — rescheduled vs not</h2>
                  @if (r.booking.rate !== null) {
                    <v-columns [rows]="breakdown(r)" [series]="rateSeries" [format]="pctFmt2" [tickFormat]="pctFmt2" />
                    <p class="faint">Cancellation rate {{ kt(r.booking.rate, '%') }} = not rescheduled {{ kt(r.booking.rateNotRescheduled, '%') }} + rescheduled {{ kt(r.booking.rateRescheduled, '%') }}.</p>
                  } @else {
                    <p class="faint">Enter the elective cases performed on the <a [routerLink]="['/weeks', r.week.id]">week's details</a> to see the cancellation rate.</p>
                  }
                  <dl class="kv" style="margin-top:10px">
                    <dt>Same-day cancellations</dt><dd>{{ r.booking.cancellations }}</dd>
                    <dt>Elective cases performed</dt><dd>{{ r.booking.electiveCasesPerformed ?? 'not entered' }}</dd>
                    <dt>Rescheduled = Yes</dt><dd>{{ r.booking.rescheduled }}</dd>
                  </dl>
                </section>
              </div>
            }
            @case ('cancellations') {
              <section class="card">
                <v-table [rows]="r.booking.cases" [columns]="caseCols" caption="Cancellations" empty="No cancellations file, or no rows in it." />
              </section>
            }
            @case ('rejections') {
              <section class="card">
                <p class="muted">In report order. Each category comes from the
                  @if (auth.isAdmin()) { <a routerLink="/settings/rules">rejection reason mapping</a> } @else { rejection reason mapping }
                  in Settings: the first rule whose phrase the Last Remark contains. To change a category, change the mapping.
                  {{ r.insurance.rejections - r.insurance.uncategorised }} of {{ r.insurance.rejections }} categorised.</p>
                <div class="scroll">
                  <table class="rej">
                    <thead><tr><th>#</th><th>Approval no</th><th>Date</th><th>Clinic</th><th>Doctor</th><th>Insurance company</th><th>Rejection reason (Last Remark)</th><th>Category</th></tr></thead>
                    <tbody>
                      @for (x of r.insurance.rejectionList; track x.approvalNo) {
                        <tr [class.todo]="!x.category">
                          <td class="num">{{ x.no }}</td><td>{{ x.approvalNo }}</td><td>{{ dmy(x.approvalDate) }}</td><td>{{ x.clinic }}</td><td>{{ x.doctor }}</td>
                          <td>{{ x.company }}</td><td class="remark">{{ x.remark }}</td>
                          <td class="cat">@if (x.category) { {{ x.category }} } @else { <span class="none">No rule matches</span> }</td>
                        </tr>
                      } @empty { <tr><td colspan="8" class="faint">No rejections this week.</td></tr> }
                    </tbody>
                  </table>
                </div>
              </section>
            }
            @case ('above') {
              <div class="grid two">
                <section class="card">
                  <h2>Request → anaesthesia clearance above target ({{ kt(k(r, 'K3').target, 'days') }})</h2>
                  <p class="muted">{{ r.opd.requestToClearAbove.length }} OPD case(s), worst first.</p>
                  <v-table [rows]="r.opd.requestToClearAbove" [columns]="leadCols" caption="Above target, request to clearance" />
                </section>
                <section class="card">
                  <h2>Clearance → OR reservation above target ({{ kt(k(r, 'K4').target, 'days') }})</h2>
                  <p class="muted">{{ r.opd.clearToReservationAbove.length }} OPD case(s), worst first.</p>
                  <v-table [rows]="r.opd.clearToReservationAbove" [columns]="leadCols" caption="Above target, clearance to reservation" />
                </section>
              </div>
            }
            @case ('checks') {
              <section class="card">
                <v-table [rows]="r.checks" [columns]="checkCols" caption="Data checks" [pageSize]="50" />
                <p class="faint">To fix a check, open the <a [routerLink]="['/weeks', r.week.id]">week's details</a>: replace a file or enter the elective cases.</p>
              </section>
            }
          }
        }
      </v-state>
    </v-page>
  `,
  styles: `
    .sec { font-size: 16px; margin: 18px 0 12px; }
    .sec:first-child { margin-top: 0; }
    .grid.kpis { grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); }
    .empty { display: grid; gap: 10px; justify-items: start; }
    .scroll { overflow-x: auto; }
    table.rej { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.rej th, table.rej td { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--border); vertical-align: top; }
    table.rej th { color: var(--text-3); font-weight: 600; font-size: 12px; }
    table.rej tr.todo td { background: var(--warn-soft); }
    table.rej .remark { min-width: 260px; max-width: 420px; }
    table.rej .cat { min-width: 180px; }
    table.rej .none { font-size: 12px; font-weight: 600; color: var(--warn, #b45309); }
  `,
})
export class Dashboard {
  store = inject(WeekStore);
  auth = inject(Auth);
  view = input<View>('overview');
  t = computed(() => TITLES[this.view()]);
  purpose = computed(() => {
    const r = this.store.result.value();
    return r ? `${r.week.title} · ${weekLabel(r.week)}. ${this.t().purpose}` : this.t().purpose;
  });
  dmy = dmy; kt = kpiText;
  pctFmt = (v: number): string => `${formatDec(String(v), 0)}%`;
  pctFmt2 = (v: number): string => `${formatDec(String(v), 1)}%`;
  rateSeries: ChartSeries[] = [{ name: 'Rate', color: 'var(--chart-1)' }];
  rejSeries: ChartSeries[] = [{ name: 'Rejection rate', color: 'var(--chart-2)' }];

  reasonCols: Col<ReasonCount>[] = [{ key: 'reason', label: 'Reason' }, { key: 'count', label: 'Count', type: 'num', dp: 0 },
    { key: 'share', label: 'Share', type: 'pct', value: r => r.share === null ? null : r.share * 100 }];
  statusCols: Col<StatusCount>[] = [{ key: 'status', label: 'Status' }, { key: 'count', label: 'Count', type: 'num', dp: 0 },
    { key: 'share', label: 'Share', type: 'pct', value: r => r.share === null ? null : r.share * 100 }];
  doctorCols: Col<DoctorCount>[] = [{ key: 'rank', label: 'Rank', type: 'num', dp: 0 }, { key: 'doctor', label: 'Doctor' }, { key: 'requests', label: 'OPD admission requests', type: 'num', dp: 0 }];
  clinicCols: Col<ClinicConversion>[] = [{ key: 'clinic', label: 'Clinic' }, { key: 'requests', label: 'Requests (latest per patient)', type: 'num', dp: 0 },
    { key: 'orDone', label: 'OR done', type: 'num', dp: 0 }, { key: 'rate', label: 'Conversion', type: 'pct', value: r => r.rate === null ? null : r.rate * 100 }];
  leadCols: Col<LeadCase>[] = [{ key: 'rank', label: '#', type: 'num', dp: 0 }, { key: 'patientId', label: 'Patient ID' }, { key: 'doctor', label: 'Doctor', sub: r => r.clinic },
    { key: 'days', label: 'Days', type: 'num', dp: 2 }];
  caseCols: Col<CancellationCase>[] = [{ key: 'date', label: 'Date', value: r => r.date ? (r.date.length === 10 ? dmy(r.date) : r.date) : '—' },
    { key: 'patientId', label: 'Patient ID', sub: r => r.patientName }, { key: 'surgeon', label: 'Surgeon' }, { key: 'procedure', label: 'Procedure' },
    { key: 'reason', label: 'Reason', sub: r => r.specifyReason }, { key: 'rescheduled', label: 'Rescheduled' },
    { key: 'problem', label: 'Counted', type: 'chip', value: r => r.counted ? (r.problem ?? 'Yes') : (r.problem ?? 'No'), chip: r => r.problem ? (r.counted ? 'warn' : 'bad') : 'good' }];
  checkCols: Col<Check>[] = [{ key: 'check', label: 'Check', sub: r => r.hint || null }, { key: 'result', label: 'Result' },
    { key: 'status', label: 'Status', type: 'chip', chip: r => chipKind(r.status) }];

  k(r: KpiWeekResult, code: string): KpiValue { return r.kpis.find(x => x.code === code)!; }
  sum(rows: { count: number }[]): number { return rows.reduce((a, x) => a + x.count, 0); }
  conversionBars(r: KpiWeekResult): BarRow[] {
    return r.opd.conversionChart.map(c => ({ key: c.clinic, label: c.clinic, values: [(c.rate ?? 0) * 100], note: `${c.orDone} of ${c.requests}` }));
  }
  groupBars(g: ApprovalGroup[]): BarRow[] {
    return g.map(x => ({ key: x.name, label: x.name, values: [(x.rate ?? 0) * 100], note: `${x.disApproved} DisApproved` }));
  }
  breakdown(r: KpiWeekResult): BarRow[] {
    return [
      { key: 'rate', label: 'Cancellation rate', values: [(r.booking.rate ?? 0) * 100] },
      { key: 'not', label: 'Not rescheduled', values: [(r.booking.rateNotRescheduled ?? 0) * 100] },
      { key: 'res', label: 'Rescheduled', values: [(r.booking.rateRescheduled ?? 0) * 100] },
    ];
  }
}

/** Every week, oldest first: the weekly value against the baseline and the target. */
@Component({
  selector: 'v-trends',
  imports: [...CHARTS, ...UI],
  template: `
    <v-page title="Trends" purpose="Every week, oldest first: the weekly value against the baseline and the target. Click a point to open that week.">
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        @if (res.value(); as t) {
          @if (!t.weeks.length) { <p class="faint">No week yet.</p> }
          @else {
            <div class="grid two">
              @for (k of t.kpis; track k.code) {
                <section class="card">
                  <h2>{{ k.code.replace('K', '') }}. {{ k.name }}</h2>
                  <p class="muted">Baseline {{ kt(k.baseline, k.unit) }} · target {{ kt(k.target, k.unit) }} · {{ k.better }} is better</p>
                  <v-line [rows]="rows(t, k)" [series]="series(k)" [format]="fmt(k)" [tickFormat]="fmt(k)" />
                </section>
              }
            </div>
          }
        }
      </v-state>
    </v-page>
  `,
})
export class TrendsPage {
  kt = kpiText;
  res = apiResource<Trends>(() => 'kpi/trends');
  series(k: TrendSeries): ChartSeries[] {
    const s: ChartSeries[] = [{ name: 'This week', color: 'var(--chart-1)' }];
    if (k.baseline !== null) s.push({ name: 'Baseline', color: 'var(--text-3)' });
    if (k.target !== null) s.push({ name: 'Target', color: 'var(--chart-4)' });
    return s;
  }
  rows(t: Trends, k: TrendSeries): BarRow[] {
    const m = k.unit === '%' ? 100 : 1;
    return t.weeks.map(w => {
      const values: (number | null)[] = [w.values[k.code] === null || w.values[k.code] === undefined ? null : w.values[k.code]! * m];
      if (k.baseline !== null) values.push(k.baseline * m);
      if (k.target !== null) values.push(k.target * m);
      return { key: w.id, label: w.title, values, link: '/dashboards/overview', params: { week: w.id } };
    });
  }
  fmt(k: TrendSeries): (v: number) => string { return k.unit === '%' ? (v: number) => `${formatDec(String(v), 1)}%` : (v: number) => formatDec(String(v), 2); }
}
