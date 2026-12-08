import { HttpEventType } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API, Api } from '../core/api';
import { Auth, toApiError } from '../core/auth';
import { KpiWeekResult, KpiWeekSummary } from '../core/models';
import { apiResource } from '../core/resource';
import { HospitalStore } from '../core/hospital';
import { WeekStore } from '../core/week';
import { ACCEPT, KpiDrop, chipKind, dmy, fileSize, kpiText, weekLabel } from '../shared/kpi';
import { Download } from '../shared/download';
import { Icon } from '../shared/icon';
import { Confirm } from '../shared/confirm';
import { Col, UI } from '../shared/ui';

/** Every week, newest first. */
@Component({
  selector: 'v-weeks',
  imports: [RouterLink, ...UI],
  template: `
    <v-page [title]="(hospitals.current()?.name ?? '') + ' · Week history'" purpose="Each week is one upload of the three files for the hospital, kept under its title. Open a week to change it, enter what the files lack or replace a file.">
      <ng-container actions>@if (auth.canAddWeek()) { <a class="btn primary" routerLink="/weeks/new" [queryParams]="{ hospital: hospitals.slug() }">Add week</a> }</ng-container>
      <section class="card">
        <v-state [loading]="store.weeks.isLoading() && !store.weeks.value()" [error]="store.weeks.error()">
          <v-table [rows]="store.weeks.value() ?? []" [columns]="cols" caption="Week history" [empty]="'No week yet for ' + (hospitals.current()?.name ?? 'this hospital') + '.' + (auth.canAddWeek() ? ' Add the first one with Add week.' : '')" />
        </v-state>
      </section>
    </v-page>
  `,
})
export class WeeksPage {
  store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  auth = inject(Auth);
  /** Always show the current list when the page opens. */
  constructor() { this.store.refresh(); }
  cols: Col<KpiWeekSummary>[] = [
    { key: 'title', label: 'Title', link: r => `/weeks/${r.id}`, sub: r => weekLabel(r), minWidth: '18rem' },
    { key: 'status', label: 'Status', type: 'chip', value: r => r.status || '—', chip: r => chipKind(r.status) },
    { key: 'a5', label: 'OPD → OR', type: 'text', value: r => kpiText(r.kpis['A5'], '%') },
    { key: 'a8', label: 'ER → surgery', type: 'text', value: r => kpiText(r.kpis['A8'], '%') },
    { key: 'a2', label: 'Insurance rejection', type: 'text', value: r => kpiText(r.kpis['A2'], '%') },
    { key: 'a6', label: 'Same-day cancellation', type: 'text', value: r => kpiText(r.kpis['A6'], '%') },
    { key: 'rows', label: 'Rows (adm. · approvals · canc.)', value: r => `${r.admissionRows} · ${r.approvalRows} · ${r.cancellationRows}` },
    { key: 'createdBy', label: 'Added by', value: r => r.createdBy },
    { key: 'updatedBy', label: 'Last change', value: r => `${dmy(r.updatedAt)} · ${r.updatedBy}` },
  ];
}

/** What the server found in one dropped file. */
interface InspectFile { index: number; fileName: string; kind: Kind | null; rows: number; note: string | null; }
interface Inspect {
  files: InspectFile[]; weekStart: string | null; weekEnd: string | null; suggestedTitle: string | null;
  existing: { id: string; title: string } | null; missing: Kind[];
}
type Kind = 'admissions' | 'approvals' | 'cancellations';
/** One dropped file and the kind it is used as ('' = not used). */
interface Dropped { file: File; found: InspectFile | null; kind: Kind | ''; }

const KINDS: { kind: Kind; label: string; required: boolean }[] = [
  { kind: 'admissions', label: 'Consolidated Admission Requests', required: true },
  { kind: 'approvals', label: 'Approval Desk report', required: true },
  { kind: 'cancellations', label: 'Same-day cancellations', required: false },
];

/** Drop the week's three files together: each one is recognised by its content, then confirmed and uploaded in one go. */
@Component({
  selector: 'v-new-week',
  imports: [FormsModule, RouterLink, Icon, Download, ...UI],
  template: `
    <v-page [title]="(hospitals.current()?.name ?? '') + ' · Add week'" purpose="The week is added to the hospital chosen at the top. Drop the week's three files together. Each file is recognised by what is inside it; check the summary, then upload. When the KPIs are ready, download the Excel output or open the dashboards.">
      @if (result(); as r) {
        <section class="card done" aria-live="polite">
          <div class="done-head">
            <span class="ok-mark"><v-icon name="check" [size]="20" /></span>
            <div>
              <h2>{{ r.week.title }} is ready</h2>
              <p class="muted">{{ label(r.week) }} · uploaded and processed in {{ seconds(elapsed()) }}</p>
            </div>
          </div>
          <dl class="facts">
            <div><dt>Hospital</dt><dd>{{ r.week.hospital.name }}</dd></div>
            <div><dt>Admission requests</dt><dd>{{ r.week.admissionRows.toLocaleString() }} rows</dd></div>
            <div><dt>Approval Desk</dt><dd>{{ r.week.approvalRows.toLocaleString() }} rows</dd></div>
            <div><dt>Cancellations</dt><dd>{{ r.week.cancellationFile ? r.week.cancellationRows.toLocaleString() + ' rows' : 'not uploaded' }}</dd></div>
            <div><dt>Cases performed</dt><dd>{{ r.booking.casesPerformed }} {{ r.booking.casesTyped ? '(typed)' : '(from the file)' }}</dd></div>
            <div><dt>Data checks</dt><dd [class.bad]="toCheck(r) > 0">{{ toCheck(r) ? toCheck(r) + ' to look at' : 'all OK' }}</dd></div>
          </dl>
          <ul class="kpis">
            @for (k of headline(r); track k.code) {
              <li [class]="k.status"><span>{{ k.code }} · {{ k.name }}</span><strong class="num">{{ kpiText(k.value, k.unit) }}</strong></li>
            }
          </ul>
          <div class="output">
            <div>
              <h3>Output</h3>
              <p class="muted">The week's results as an Excel workbook: every KPI against the previous week, the dashboards and lists, then the three input tabs.</p>
            </div>
            <v-download [url]="API + '/kpi/weeks/' + r.week.id + '/export'" label="Download Excel output" preparing="Preparing the workbook…" fallbackName="OR Performance Dashboard.xlsx" />
          </div>
          <div class="next">
            <a class="btn" routerLink="/dashboards/overview" [queryParams]="{ hospital: r.week.hospital.slug, week: r.week.id }">Open dashboards</a>
            <a class="btn" [routerLink]="['/weeks', r.week.id]">Enter OPD consultations and anaesthesia</a>
            @if (toCheck(r)) { <a class="btn" routerLink="/data-checks" [queryParams]="{ week: r.week.id }">Data checks</a> }
              <button class="btn" type="button" (click)="reset()">Add another week</button>
          </div>
        </section>
      } @else {
      <section class="card">
        <div class="zone" [class.over]="over()" [class.off]="busy()" (dragover)="dragOver($event)" (dragleave)="over.set(false)" (drop)="dropped($event)">
          <input #picker type="file" multiple [accept]="ACCEPT.join(',')" (change)="picked(picker)" [disabled]="busy()" aria-label="Choose the week's files" />
          <button type="button" class="target" (click)="picker.click()" [disabled]="busy()">
            <v-icon name="data-import" [size]="26" />
            <span><strong>{{ over() ? 'Drop the files' : 'Drop the three files here' }}</strong> or <u>browse</u> (select them together)</span>
            <span class="faint">Consolidated Admission Requests · Approval Desk report · Same-day cancellations (optional) — {{ ACCEPT.join(' · ') }}</span>
          </button>
        </div>

        @if (files().length) {
          <table class="files">
            <thead><tr><th>File</th><th>Recognised as</th><th class="num">Rows</th><th></th></tr></thead>
            <tbody>
              @for (d of files(); track d.file; let i = $index) {
                <tr [class.unused]="!d.kind" [class.dup]="!!d.kind && dupKinds().has(d.kind)">
                  <td class="fname"><div><strong [title]="d.file.name">{{ d.file.name }}</strong><span class="faint">{{ size(d.file.size) }}</span></div></td>
                  <td>
                    @if (reading() && !d.found) { <span class="faint">Reading…</span> }
                    @else {
                      <select [ngModel]="d.kind" (ngModelChange)="setKind(i, $event)" [disabled]="busy()" [attr.aria-label]="'Use ' + d.file.name + ' as'">
                        @for (k of KINDS; track k.kind) { <option [value]="k.kind">{{ k.label }}</option> }
                        <option value="">Not used</option>
                      </select>
                      @if (d.found && d.kind && d.found.kind !== d.kind) { <span class="warn">changed by hand (detected: {{ kindLabel(d.found.kind) }})</span> }
                      @if (d.found?.note) { <span class="warn">{{ d.found!.note }}</span> }
                      @if (d.kind && dupKinds().has(d.kind)) { <span class="bad">Two files are marked as {{ kindLabel(d.kind) }}.</span> }
                    }
                  </td>
                  <td class="num">{{ d.found && d.found.kind === d.kind ? d.found.rows.toLocaleString() : '—' }}</td>
                  <td class="x"><button type="button" class="icon" (click)="remove(i)" [disabled]="busy()" [attr.aria-label]="'Remove ' + d.file.name"><v-icon name="close" [size]="14" /></button></td>
                </tr>
              }
            </tbody>
          </table>
          <ul class="slots">
            @for (k of KINDS; track k.kind) {
              <li [class.ok]="has(k.kind)" [class.miss]="!has(k.kind) && k.required">
                <v-icon [name]="has(k.kind) ? 'check' : 'close'" [size]="12" />
                {{ k.label }} @if (!has(k.kind)) { <span>— {{ k.required ? 'missing' : 'none (optional)' }}</span> }
              </li>
            }
          </ul>
        }

        @if (existing(); as w) {
          <p class="notice bad">{{ hospitals.current()?.name }} already has the week {{ weekText() }} as “{{ w.title }}”.
            <a class="open" [routerLink]="['/weeks', w.id]">Open {{ w.title }}</a> to replace its files, or delete it first.</p>
        }

        <form class="upload" (submit)="create($event)">
          <label class="wide">Title <input name="title" [(ngModel)]="title" maxlength="200" placeholder="e.g. Week 22-28 Nov" required [class.invalid]="!!sameTitle()" />
            @if (sameTitle(); as w) { <span class="clash">A week is already called “{{ w.title }}”. <a [routerLink]="['/weeks', w.id]">Open it</a> or choose another title.</span> }
            @else if (titleAuto()) { <span class="faint">Suggested from the request dates; change it if you like</span> }</label>
          <label><span class="lt">Week start (Sunday) <em class="opt">Optional</em></span> <input type="date" name="weekStart" [(ngModel)]="weekStart" [class.invalid]="!!sameWeek()" />
            @if (sameWeek(); as w) { <span class="clash">{{ label(w) }} already exists as “{{ w.title }}”. <a [routerLink]="['/weeks', w.id]">Open it</a> to replace its files.</span> }
            @else if (found()?.weekStart && !weekStart) { <span class="faint">Blank = from the request dates: {{ weekText() }}</span> }
            @else { <span class="faint">Blank = from the admission request dates</span> }</label>
          <label><span class="lt">Cases performed <em class="opt">Optional</em></span>
            <input type="number" name="elective" min="0" [(ngModel)]="elective" placeholder="Auto: from the admissions file" />
            <span class="hint">Leave blank to count cases with a Procedure ID in the admissions file.</span>
            <span class="hint">Enter the OR census figure only to override it.</span></label>
          <div class="wide row">
            <button class="btn primary" type="submit" [disabled]="!canUpload()">{{ busy() ? 'Working…' : 'Upload and calculate' }}</button>
            @if (!busy() && !error()) { <span class="faint">{{ readyText() }}</span> }
            @if (error()) { <span class="notice bad">{{ error() }}@if (errorWeek()) { <a class="open" [routerLink]="['/weeks', errorWeek()]">Open {{ weekTitle(errorWeek()!) }}</a> }</span> }
          </div>
          @if (busy()) {
            <div class="wide progress" role="status" aria-live="polite">
              <ol class="steps">
                <li [class.now]="phase() === 'upload'" [class.done]="phase() !== 'upload'">
                  <span class="dot">@if (phase() !== 'upload') { <v-icon name="check" [size]="12" /> } @else { 1 }</span>
                  Uploading the files <span class="faint">{{ phase() === 'upload' ? sent() + '%' : '' }}</span></li>
                <li [class.now]="phase() === 'process'">
                  <span class="dot">2</span>
                  Reading the rows and calculating the KPIs <span class="faint">{{ phase() === 'process' ? seconds(elapsed()) : '' }}</span></li>
                <li><span class="dot">3</span> Output ready</li>
              </ol>
              <div class="track" [class.busy]="phase() === 'process'"><span [style.width.%]="phase() === 'upload' ? sent() / 2 : 100"></span></div>
              <p class="faint">{{ phase() === 'upload' ? 'Sending ' + size(total()) + '…' : 'Large weeks take up to a minute. Keep this page open.' }}</p>
            </div>
          }
        </form>
        <p class="faint" style="margin:10px 0 0">Files are recognised by their header text: AdmissionRequestNo and AdmissionRequestDate for the admission requests, ApprovalStatus and ApprovalType (sheet "All") for the Approval Desk report, and a DATE heading in column A for the cancellation form, which is read by position: date, patient name, patient ID, surgeon, procedure, —, specify reason, cancellation reason, rescheduled (Yes / No).</p>
      </section>
      }
    </v-page>
  `,
  styles: `
    input[type=file] { display: none; }
    .zone { border-radius: var(--radius-sm); transition: background .15s, box-shadow .15s; }
    .zone.over .target { border-color: var(--accent); background: var(--accent-soft); color: var(--accent-strong); }
    .zone.off { opacity: .6; }
    .target { all: unset; box-sizing: border-box; width: 100%; cursor: pointer; display: grid; justify-items: center; gap: 6px; text-align: center; padding: 28px 12px;
              border: 1.5px dashed var(--border-strong); border-radius: var(--radius-sm); color: var(--text-2); font-size: 14px; background: var(--surface-2); }
    .target:hover:not(:disabled), .target:focus-visible { border-color: var(--accent); color: var(--accent-strong); }
    .target:focus-visible { box-shadow: 0 0 0 3px var(--accent-soft); }
    .target u { color: var(--accent-strong); text-underline-offset: 2px; }
    .target .faint { font-size: 12px; }
    .files { width: 100%; border-collapse: collapse; margin-top: 14px; font-size: 13px; }
    .files th { text-align: left; font-size: 12px; color: var(--text-3); font-weight: 600; padding: 6px 8px; border-bottom: 1px solid var(--border); }
    .files td { padding: 8px; border-bottom: 1px solid var(--border); vertical-align: top; }
    .files .fname { width: 40%; }
    .files .fname div { display: grid; gap: 2px; min-width: 200px; }
    .files .fname strong { overflow-wrap: anywhere; }
    .files select { min-width: 240px; }
    .files .warn, .files .bad { display: block; font-size: 12px; margin-top: 3px; }
    .files .warn { color: var(--warn, var(--text-3)); }
    .files .bad { color: var(--bad); }
    .files tr.unused td { color: var(--text-3); }
    .files tr.dup td { background: color-mix(in srgb, var(--bad) 6%, transparent); }
    .num { text-align: right; font-variant-numeric: tabular-nums; }
    .x { width: 1%; }
    .icon { all: unset; cursor: pointer; display: grid; place-items: center; width: 26px; height: 26px; border-radius: 6px; color: var(--text-3); }
    .icon:hover { background: var(--border); color: var(--text); }
    .icon:focus-visible { outline: 2px solid var(--accent); }
    .slots { list-style: none; padding: 0; margin: 12px 0 0; display: flex; gap: 8px; flex-wrap: wrap; }
    .slots li { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; font-weight: 600; padding: 4px 10px; border-radius: 999px;
                background: var(--surface-2); border: 1px solid var(--border); color: var(--text-3); }
    .slots li span { font-weight: 400; }
    .slots li.ok { color: var(--good); border-color: color-mix(in srgb, var(--good) 40%, var(--border)); }
    .slots li.miss { color: var(--bad); border-color: color-mix(in srgb, var(--bad) 40%, var(--border)); }
    .notice { margin: 14px 0 0; }
    .upload { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 12px 16px; margin-top: 16px; }
    .upload label { display: grid; gap: 4px; align-content: start; font-size: 13px; font-weight: 600; color: var(--text-2); }
    .upload label span { font-weight: 400; font-size: 12px; }
    .upload label span.lt { display: flex; align-items: center; gap: 6px; font-size: 13px; font-weight: 600; }
    .opt { font-style: normal; font-size: 10.5px; font-weight: 600; letter-spacing: .03em; padding: 1px 7px; border-radius: 999px;
           background: var(--surface-2); border: 1px solid var(--border); color: var(--text-3); }
    .hint { color: var(--text-3); line-height: 1.4; }
    .hint + .hint { margin-top: -2px; }
    .upload .wide { grid-column: 1 / -1; }
    .upload .row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .upload input { max-width: 420px; }
    .open { margin-left: 8px; font-weight: 600; white-space: nowrap; }
    .upload input.invalid { border-color: var(--bad); }
    .upload .clash { color: var(--bad); }
    .progress { display: grid; gap: 10px; padding: 14px 16px; border: 1px solid var(--border); border-radius: var(--radius-sm); background: var(--surface-2); }
    .steps { list-style: none; margin: 0; padding: 0; display: grid; gap: 6px; font-size: 13px; color: var(--text-3); }
    .steps li { display: flex; align-items: center; gap: 8px; }
    .steps li.now { color: var(--text); font-weight: 600; }
    .steps li.done { color: var(--good); }
    .steps .dot { display: grid; place-items: center; width: 20px; height: 20px; border-radius: 50%; font-size: 11px; font-weight: 700;
                  border: 1.5px solid currentColor; flex: none; }
    .steps li.now .dot { border-color: var(--accent); color: var(--accent-strong); }
    .steps li .faint { font-weight: 400; font-variant-numeric: tabular-nums; }
    .track { position: relative; height: 6px; border-radius: 999px; background: var(--border); overflow: hidden; }
    .track span { position: absolute; inset: 0 auto 0 0; border-radius: inherit; background: var(--accent); transition: width .2s; }
    .track.busy span { width: 35% !important; animation: slide 1.2s ease-in-out infinite; }
    @keyframes slide { from { left: -35%; } to { left: 100%; } }
    @media (prefers-reduced-motion: reduce) { .track.busy span { animation: none; width: 100% !important; opacity: .5; } }
    .progress p { margin: 0; font-size: 12px; }
    .done { display: grid; gap: 18px; }
    .done-head { display: flex; gap: 12px; align-items: center; }
    .done-head h2 { margin: 0; }
    .done-head p { margin: 2px 0 0; }
    .ok-mark { display: grid; place-items: center; width: 38px; height: 38px; border-radius: 50%; flex: none;
               background: color-mix(in srgb, var(--good) 14%, transparent); color: var(--good); }
    .facts { display: grid; grid-template-columns: repeat(auto-fill, minmax(170px, 1fr)); gap: 10px; margin: 0; }
    .facts div { padding: 10px 12px; border: 1px solid var(--border); border-radius: var(--radius-sm); background: var(--surface-2); }
    .facts dt { font-size: 12px; color: var(--text-3); }
    .facts dd { margin: 2px 0 0; font-weight: 600; font-variant-numeric: tabular-nums; }
    .facts dd.bad { color: var(--bad); }
    .kpis { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(250px, 1fr)); gap: 6px 16px; font-size: 13px; }
    .kpis li { display: flex; justify-content: space-between; gap: 10px; padding: 6px 0; border-bottom: 1px solid var(--border); color: var(--text-2); }
    .kpis li.on strong { color: var(--good); }
    .kpis li.off strong { color: var(--bad); }
    .output { display: flex; align-items: center; justify-content: space-between; gap: 16px; flex-wrap: wrap; padding: 16px;
              border-radius: var(--radius-sm); background: var(--accent-soft); }
    .output h3 { margin: 0 0 4px; }
    .output p { margin: 0; max-width: 60ch; }
    .next { display: flex; gap: 10px; flex-wrap: wrap; }
  `,
})
export class NewWeekPage {
  private api = inject(Api);
  private router = inject(Router);
  private store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  headline = (r: KpiWeekResult) => r.kpis.filter(k => k.group === 'A');
  /** Compare against the current list of weeks; when the hospital at the top changes, check the dropped files against its weeks. */
  constructor() {
    this.store.refresh();
    effect(() => { this.hospitals.slug(); untracked(() => { if (this.files().length) void this.inspect(); }); });
  }
  ACCEPT = ACCEPT; KINDS = KINDS; size = fileSize; label = weekLabel;

  files = signal<Dropped[]>([]);
  found = signal<Inspect | null>(null);
  reading = signal(false);
  over = signal(false);
  private titleV = signal('');
  private weekV = signal('');
  /** True while the title is the suggested one (so a new suggestion may replace it). */
  titleAuto = signal(false);
  get title(): string { return this.titleV(); }
  set title(v: string) { this.titleV.set(v ?? ''); this.titleAuto.set(false); }
  get weekStart(): string { return this.weekV(); }
  set weekStart(v: string) { this.weekV.set(v ?? ''); }
  elective: number | null = null;
  busy = signal(false);
  API = API; kpiText = kpiText;
  /** Upload: the request body is going up (sent = %). Process: the server is reading the rows and calculating. */
  phase = signal<'upload' | 'process'>('upload');
  sent = signal(0);
  total = signal(0);
  elapsed = signal(0);
  result = signal<KpiWeekResult | null>(null);
  toCheck = (r: KpiWeekResult) => r.checks.filter(c => c.status === 'CHECK').length;
  seconds = (s: number) => s < 60 ? `${s} s` : `${Math.floor(s / 60)} min ${s % 60} s`;
  error = signal<string | null>(null);
  errorWeek = signal<string | null>(null);
  weekTitle = (id: string) => this.store.weeks.value()?.find(w => w.id === id)?.title ?? 'that week';
  kindLabel = (k: Kind | null) => KINDS.find(x => x.kind === k)?.label ?? 'not recognised';

  has = (k: Kind) => this.files().some(d => d.kind === k);
  dupKinds = computed(() => {
    const seen = new Set<string>(), dup = new Set<string>();
    for (const d of this.files()) if (d.kind) (seen.has(d.kind) ? dup : seen).add(d.kind);
    return dup;
  });
  weekText = computed(() => { const f = this.found(); return f?.weekStart && f.weekEnd ? weekLabel({ weekStart: f.weekStart, weekEnd: f.weekEnd }) : ''; });
  /** The week the dates in the admission file fall on already exists (only when no week start is typed). */
  existing = computed(() => this.weekV() || !this.has('admissions') ? null : this.found()?.existing ?? null);

  sameTitle = computed(() => {
    const t = this.titleV().trim().toLowerCase();
    return t ? (this.store.weeks.value() ?? []).find(w => w.title.trim().toLowerCase() === t) ?? null : null;
  });
  sameWeek = computed(() => {
    const v = this.weekV();
    if (!v) return null;
    const d = new Date(v + 'T00:00:00Z');
    if (isNaN(d.getTime())) return null;
    d.setUTCDate(d.getUTCDate() - d.getUTCDay());
    const sunday = d.toISOString().slice(0, 10);
    return (this.store.weeks.value() ?? []).find(w => w.weekStart.slice(0, 10) === sunday) ?? null;
  });

  readyText = computed(() => {
    if (!this.files().length) return 'Drop the files to begin.';
    if (this.reading()) return 'Reading the files…';
    const missing = KINDS.filter(k => k.required && !this.has(k.kind)).map(k => k.label);
    if (missing.length) return `Not found among the files: ${missing.join(' and ')}.`;
    if (this.dupKinds().size) return 'Mark each kind on one file only.';
    if (!this.titleV().trim()) return 'Give the week a title.';
    if (this.existing()) return 'This week already exists: open it to replace its files.';
    if (this.sameTitle() || this.sameWeek()) return 'Change the title or week start above.';
    return 'Ready.';
  });
  canUpload = computed(() => !this.busy() && !this.reading() && this.has('admissions') && this.has('approvals') && !this.dupKinds().size
    && !!this.titleV().trim() && !this.sameTitle() && !this.sameWeek() && !this.existing());

  dragOver(e: DragEvent): void { e.preventDefault(); if (!this.busy()) this.over.set(true); }
  dropped(e: DragEvent): void {
    e.preventDefault(); this.over.set(false);
    if (!this.busy() && e.dataTransfer?.files?.length) this.add(Array.from(e.dataTransfer.files));
  }
  picked(el: HTMLInputElement): void { const f = Array.from(el.files ?? []); el.value = ''; if (f.length) this.add(f); }
  remove(i: number): void { this.files.update(l => l.filter((_, j) => j !== i)); this.inspect(); }
  setKind(i: number, kind: Kind | ''): void { this.files.update(l => l.map((d, j) => j === i ? { ...d, kind } : d)); }

  private add(list: File[]): void {
    this.error.set(null); this.errorWeek.set(null);
    const bad = list.filter(f => !ACCEPT.some(a => f.name.toLowerCase().endsWith(a)));
    if (bad.length) this.error.set(`Skipped ${bad.map(f => f.name).join(', ')}: use ${ACCEPT.join(', ')} files.`);
    const keep = list.filter(f => !bad.includes(f));
    // A file with the same name replaces the earlier one.
    this.files.update(l => [...l.filter(d => !keep.some(f => f.name === d.file.name)), ...keep.map(file => ({ file, found: null, kind: '' as const }))]);
    this.inspect();
  }

  /** Ask the server what each file is; files the user already marked by hand keep their choice. */
  private reads = 0;
  private async inspect(): Promise<void> {
    const list = this.files();
    const n = ++this.reads;
    if (!list.length) { this.found.set(null); this.reading.set(false); return; }
    const body = new FormData();
    list.forEach(d => body.append('files', d.file));
    if (this.hospitals.slug()) body.append('hospital', this.hospitals.slug()!);
    this.reading.set(true);
    try {
      const r = await firstValueFrom(this.api.post<Inspect>('kpi/weeks/inspect', body));
      if (n !== this.reads) return; // the list changed meanwhile; a newer read is on its way
      const taken = new Set<string>();
      this.files.set(list.map((d, i) => {
        const found = r.files[i] ?? null;
        const manual = d.found && d.kind !== (d.found.kind ?? '');
        let kind: Kind | '' = manual ? d.kind : found?.kind ?? '';
        if (!manual && kind && taken.has(kind)) kind = '';
        if (kind) taken.add(kind);
        return { ...d, found, kind };
      }));
      this.found.set(r);
      if (r.suggestedTitle && (!this.titleV().trim() || this.titleAuto())) { this.titleV.set(r.suggestedTitle); this.titleAuto.set(true); }
    } catch (err) { if (n === this.reads) this.error.set(toApiError(err).message); }
    finally { if (n === this.reads) this.reading.set(false); }
  }

  async create(e: Event): Promise<void> {
    e.preventDefault();
    this.error.set(null); this.errorWeek.set(null);
    if (!this.canUpload()) { this.error.set(this.readyText() === 'Ready.' ? 'Fix the items above first.' : this.readyText()); return; }
    const body = new FormData();
    body.append('hospital', this.hospitals.slug() ?? '');
    body.append('title', this.titleV().trim());
    if (this.weekV()) body.append('weekStart', this.weekV());
    if (this.elective !== null && this.elective !== undefined && String(this.elective) !== '') body.append('electiveCasesPerformed', String(this.elective));
    for (const d of this.files()) if (d.kind) body.append(d.kind, d.file);
    this.busy.set(true); this.phase.set('upload'); this.sent.set(0); this.elapsed.set(0);
    this.total.set(this.files().filter(d => d.kind).reduce((n, d) => n + d.file.size, 0));
    const started = Date.now();
    const tick = setInterval(() => this.elapsed.set(Math.round((Date.now() - started) / 1000)), 500);
    try {
      const r = await new Promise<KpiWeekResult>((resolve, reject) => this.api.upload<KpiWeekResult>('kpi/weeks', body).subscribe({
        next: ev => {
          if (ev.type === HttpEventType.UploadProgress) {
            this.sent.set(ev.total ? Math.round(100 * ev.loaded / ev.total) : 0);
            if (ev.total && ev.loaded >= ev.total) this.phase.set('process');
          } else if (ev.type === HttpEventType.Response) resolve(ev.body!);
        },
        error: reject,
      }));
      this.elapsed.set(Math.round((Date.now() - started) / 1000));
      this.store.refresh();
      this.result.set(r);
      window.scrollTo({ top: 0, behavior: 'smooth' });
    } catch (err) { const a = toApiError(err); this.error.set(a.message); this.errorWeek.set(a.weekId ?? null); }
    finally { clearInterval(tick); this.busy.set(false); }
  }

  /** Start again with an empty form. */
  reset(): void {
    this.result.set(null); this.files.set([]); this.found.set(null); this.error.set(null); this.errorWeek.set(null);
    this.titleV.set(''); this.titleAuto.set(false); this.weekV.set(''); this.elective = null;
  }
}

/** One week: title, elective cases, reporting week, its files (replace or download), delete (admin). */
@Component({
  selector: 'v-week-details',
  imports: [FormsModule, RouterLink, KpiDrop, Download, ...UI],
  template: `
    @if (week(); as r) {
      <v-page [title]="r.week.hospital.name + ' · ' + r.week.title" [purpose]="label(r.week) + ' · Sunday–Saturday' + (r.week.weekStartFixed ? ' (set by hand)' : ' (from the request dates)')">
        <ng-container actions>
          <v-chip [value]="r.week.status" [kind]="chip(r.week.status)" />
          <a class="btn" routerLink="/dashboards/overview" [queryParams]="{ hospital: r.week.hospital.slug, week: r.week.id }">Dashboards</a>
          <a class="btn" routerLink="/data-checks" [queryParams]="{ hospital: r.week.hospital.slug, week: r.week.id }">Data checks</a>
        </ng-container>
        @if (error()) { <p class="notice bad">{{ error() }}@if (errorWeek()) { <a class="open" [routerLink]="['/weeks', errorWeek()]">Open {{ weekTitle(errorWeek()!) }}</a> }</p> }
        @if (saved()) { <p class="notice">Saved. The KPIs were recalculated.</p> }
        @if (!canEdit(r)) { <p class="notice" role="status">{{ readOnlyWhy(r) }}</p> }
        <div class="grid two">
          <section class="card">
            <h2>Week</h2>
            <form class="edit" (submit)="save($event)">
              <fieldset class="plain" [disabled]="!canEdit(r)">
              <label>Title <input name="t" [(ngModel)]="eTitle" maxlength="200" /></label>
              <label><span class="lt">Cases performed <em class="opt">Optional</em></span>
                <input type="number" min="0" name="e" [(ngModel)]="eElective" [placeholder]="'Auto: ' + r.intraOp.cases + ' from the admissions file'" />
                <span class="hint">Leave blank to use the {{ r.intraOp.cases }} cases counted from the admissions file.</span>
                <span class="hint">Enter the OR census figure only to override it. It is the base of the cancellation and no-show rates.</span></label>
              <label>Week start (Sunday) <input type="date" name="w" [(ngModel)]="eWeek" />
                <span class="faint">Clear it to follow the admission request dates again.</span></label>
              </fieldset>
              @if (canEdit(r) || auth.isAdmin()) {
                <div class="row">
                  @if (canEdit(r)) { <button class="btn primary" type="submit" [disabled]="busy()">Save</button> }
                  @if (auth.isAdmin()) { <button class="btn danger" type="button" (click)="remove()" [disabled]="busy()">Delete this week</button> }
                </div>
              }
            </form>
          </section>
          <section class="card">
            <h2>Files</h2>
            @if (canEdit(r)) { <p class="muted">Uploading a file again replaces that file's rows; the KPIs are recalculated.</p> }
            @for (f of files(r); track f.kind) {
              @if (canEdit(r)) {
                <v-kpi-drop class="file" mode="replace" [label]="f.label" [hint]="(f.name ?? 'not uploaded') + ' · ' + f.rows + ' rows'" [disabled]="busy()" (chosen)="replace(f.kind, $event)" />
              } @else {
                <p class="file-ro"><strong>{{ f.label }}</strong> <span class="faint">{{ (f.name ?? 'not uploaded') + ' · ' + f.rows + ' rows' }}</span></p>
              }
              @if (f.name) { <a class="dl" [href]="API + '/kpi/weeks/' + r.week.id + '/files/' + f.kind">Download {{ f.name }}</a> }
            }
            <p class="faint">Added {{ dmy(r.week.createdAt) }} by {{ r.week.createdBy }} · last change {{ dmy(r.week.updatedAt) }} by {{ r.week.updatedBy }}</p>
          </section>
        </div>
        <section class="card entries">
          <h2>Entered on the week</h2>
          <p class="muted">What the three files do not hold. Enter it for this hospital's week; the KPIs are recalculated when you save.</p>
          <form (submit)="saveEntries($event)">
            <fieldset class="plain" [disabled]="!canEdit(r)">
            <div class="ent-grid">
              <fieldset>
                <legend>OPD consultations per clinic <span class="faint">— for A1 surgical clinic conversion</span></legend>
                <p class="faint">Consultations in the week from the OPD census, for each surgical clinic (list A). Blank = not entered.</p>
                <div class="opd">
                  @for (c of r.clinicsA; track c) {
                    <label><span>{{ c }}</span><input type="number" min="0" [name]="'opd-' + $index" [(ngModel)]="eOpd[c]" /></label>
                  }
                </div>
                <p class="faint">Total {{ opdTotal().toLocaleString() }} consultations.</p>
              </fieldset>
              <fieldset>
                <legend>Anaesthesia <span class="faint">— for C14 anaesthesia duration</span></legend>
                <p class="faint">Average anaesthesia start → end this week, from the anaesthesia record. The admissions file has no anaesthesia times.</p>
                <label class="one">Average duration (minutes) <input type="number" min="0" max="1440" step="1" name="anMin" [(ngModel)]="eAnMin" /></label>
                <label class="one">Cases it covers <input type="number" min="0" name="anCases" [(ngModel)]="eAnCases" />
                  <span class="faint">Weights the hospital in the group average. Blank = the cases performed.</span></label>
              </fieldset>
            </div>
            </fieldset>
            @if (canEdit(r)) { <div class="row"><button class="btn primary" type="submit" [disabled]="busy()">Save entries</button></div> }
          </form>
        </section>
        <section class="card output">
          <div>
            <h2>Output</h2>
            <p class="muted">The week's results as an Excel workbook:
              KPI Ref (every KPI against the previous week) · OPD · ER · Booking · Intra-op · Supporting · Rejection Reasons · Cancellations · Above target · Trends · Data checks,
              then the three input tabs with the rows as uploaded.</p>
          </div>
          <v-download [url]="API + '/kpi/weeks/' + r.week.id + '/export'" label="Download Excel output" preparing="Preparing the workbook…" fallbackName="OR Performance Dashboard.xlsx" />
        </section>
      </v-page>
    } @else {
      <v-page title="Week"><v-state [loading]="res.isLoading()" [error]="res.error()"><p class="faint">Loading the week…</p></v-state></v-page>
    }
  `,
  styles: `
    /* Wraps a form's fields so one [disabled] makes them read-only; no box of its own. */
    fieldset.plain { display: contents; }
    fieldset.plain:disabled input, fieldset.plain:disabled select { background: var(--surface-2); color: var(--text-2); cursor: not-allowed; border-style: dashed; }
    .file-ro { margin: 0 0 10px; padding: 10px 12px; border: 1px solid var(--border); border-radius: var(--radius-sm, 8px); }
    .edit { display: grid; gap: 12px; }
    .edit label { display: grid; gap: 4px; font-size: 13px; font-weight: 600; color: var(--text-2); max-width: 360px; }
    .edit label span { font-weight: 400; font-size: 12px; }
    .edit label span.lt { display: flex; align-items: center; gap: 6px; font-size: 13px; font-weight: 600; }
    .opt { font-style: normal; font-size: 10.5px; font-weight: 600; letter-spacing: .03em; padding: 1px 7px; border-radius: 999px;
           background: var(--surface-2); border: 1px solid var(--border); color: var(--text-3); }
    .hint { color: var(--text-3); line-height: 1.4; }
    .hint + .hint { margin-top: -2px; }
    .row { display: flex; gap: 10px; flex-wrap: wrap; }
    .file { margin-top: 8px; }
    .dl { display: inline-block; font-size: 12px; margin: 4px 0 6px 2px; }
    .btn.danger { color: var(--bad); }
    .open { margin-left: 8px; font-weight: 600; white-space: nowrap; }
    .entries { margin-top: 14px; }
    .ent-grid { display: grid; grid-template-columns: 2fr 1fr; gap: 16px; }
    @media (max-width: 900px) { .ent-grid { grid-template-columns: 1fr; } }
    fieldset { border: 1px solid var(--border); border-radius: var(--radius-sm); padding: 10px 14px 12px; margin: 0; min-width: 0; }
    legend { font-weight: 600; font-size: 13px; padding: 0 4px; }
    fieldset p { margin: 4px 0 8px; font-size: 12px; }
    .opd { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 6px 14px; }
    .opd label { display: flex; align-items: center; justify-content: space-between; gap: 8px; font-size: 12.5px; }
    .opd label span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .opd input { width: 90px; flex: none; }
    .one { display: grid; gap: 4px; font-size: 13px; font-weight: 600; color: var(--text-2); margin-bottom: 10px; max-width: 260px; }
    .one span { font-weight: 400; font-size: 12px; }
    .entries .row { margin-top: 12px; }
    .output { margin-top: 14px; display: flex; gap: 16px; align-items: center; justify-content: space-between; flex-wrap: wrap; }
    .output h2 { margin: 0 0 4px; }
    .output p { margin: 0; max-width: 760px; }
    .output .btn { display: inline-flex; align-items: center; gap: 8px; text-decoration: none; white-space: nowrap; }
    .output v-icon { transform: rotate(180deg); }
  `,
})
export class WeekDetailsPage {
  /** May the signed-in user change this week? Admins: yes; editors: the weeks they added. The server checks the same. */
  canEdit = (r: KpiWeekResult) => this.auth.canEditWeek(r.week.createdBy);
  readOnlyWhy = (r: KpiWeekResult) => this.auth.user()?.role === 'editor'
    ? `View only: ${r.week.createdBy} added this week. Editors change only the weeks they added.`
    : 'View only: your role reads the data and changes nothing.';
  private api = inject(Api);
  private ask = inject(Confirm);
  private router = inject(Router);
  private store = inject(WeekStore);
  auth = inject(Auth);
  API = API;
  id = input.required<string>();
  res = apiResource<KpiWeekResult>(() => `kpi/weeks/${this.id()}`);
  private updated = signal<KpiWeekResult | null>(null);
  week = computed(() => { const u = this.updated(); return u && u.week.id === this.id() ? u : this.res.value() ?? null; });
  busy = signal(false);
  error = signal<string | null>(null);
  saved = signal(false);
  errorWeek = signal<string | null>(null);
  weekTitle = (id: string) => this.store.weeks.value()?.find(w => w.id === id)?.title ?? 'that week';
  eTitle = ''; eElective: number | null = null; eWeek = '';
  eOpd: Record<string, number | null> = {}; eAnMin: number | null = null; eAnCases: number | null = null;
  opdTotal(): number { return Object.values(this.eOpd).reduce<number>((a, v) => a + (v === null || v === undefined || String(v) === '' ? 0 : Number(v)), 0); }
  label = weekLabel; chip = chipKind; dmy = dmy;
  private filledFor = '';

  /** Fill the form once each time a week (or a newer version of it) arrives. */
  ngDoCheck(): void {
    const r = this.week();
    if (r && this.filledFor !== r.week.id + r.week.updatedAt) this.fill(r);
  }

  private fill(r: KpiWeekResult): void {
    this.filledFor = r.week.id + r.week.updatedAt;
    this.eTitle = r.week.title; this.eElective = r.week.electiveCasesPerformed; this.eWeek = r.week.weekStartFixed ? r.week.weekStart : '';
    const opd = r.entries.opdConsultations ?? {};
    this.eOpd = Object.fromEntries(r.clinicsA.map(c => [c, opd[c] ?? null]));
    this.eAnMin = r.entries.anaesthesiaMinutes; this.eAnCases = r.entries.anaesthesiaCases;
  }

  files(r: KpiWeekResult) {
    return [
      { kind: 'admissions', label: '1 · Consolidated Admission Requests', name: r.week.admissionFile, rows: r.week.admissionRows },
      { kind: 'approvals', label: '2 · Approval Desk report', name: r.week.approvalFile, rows: r.week.approvalRows },
      { kind: 'cancellations', label: '3 · Same-day cancellations', name: r.week.cancellationFile, rows: r.week.cancellationRows },
    ];
  }

  async save(e: Event): Promise<void> {
    e.preventDefault();
    await this.run(() => {
      const elective = this.eElective === null || String(this.eElective) === '' ? null : Number(this.eElective);
      return firstValueFrom(this.api.patch<KpiWeekResult>(`kpi/weeks/${this.id()}`,
        { title: this.eTitle, electiveCasesPerformed: elective, electiveSet: true, weekStart: this.eWeek || null, weekAutomatic: !this.eWeek }));
    });
  }

  async saveEntries(e: Event): Promise<void> {
    e.preventDefault();
    const num = (v: number | null) => v === null || v === undefined || String(v) === '' ? null : Number(v);
    const opd: Record<string, number> = {};
    for (const [c, v] of Object.entries(this.eOpd)) { const n = num(v); if (n !== null) opd[c] = n; }
    await this.run(() => firstValueFrom(this.api.patch<KpiWeekResult>(`kpi/weeks/${this.id()}`, {
      electiveSet: false, weekAutomatic: false,
      entries: { opdConsultations: opd, anaesthesiaMinutes: num(this.eAnMin), anaesthesiaCases: num(this.eAnCases) },
    })));
  }

  async replace(kind: string, f: File): Promise<void> {
    const body = new FormData();
    body.append('file', f);
    await this.run(() => firstValueFrom(this.api.post<KpiWeekResult>(`kpi/weeks/${this.id()}/files/${kind}`, body)));
  }

  private async run(call: () => Promise<KpiWeekResult>): Promise<void> {
    this.busy.set(true); this.error.set(null); this.errorWeek.set(null); this.saved.set(false);
    try { this.updated.set(await call()); this.saved.set(true); this.store.refresh(); }
    catch (err) { const a = toApiError(err); this.error.set(a.message); this.errorWeek.set(a.weekId ?? null); }
    finally { this.busy.set(false); }
  }

  async remove(): Promise<void> {
    if (!await this.ask.ask({ title: `Delete "${this.week()?.week.title}"?`, message: 'The week, its three files and all their rows are deleted. This cannot be undone.', ok: 'Delete week', danger: true })) return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.delete(`kpi/weeks/${this.id()}`));
      this.store.refresh();
      await this.router.navigate(['/weeks']);
    } catch (err) { this.error.set(toApiError(err).message); this.busy.set(false); }
  }
}
