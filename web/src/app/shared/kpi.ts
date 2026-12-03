import { Component, computed, input, model, output, signal } from '@angular/core';
import { formatDec } from '../core/decimal';
import { KpiValue } from '../core/models';
import { BarRow, CHARTS, ChartSeries } from './charts';
import { Icon } from './icon';

/** A KPI value as shown: percentages ×100 with one decimal, days with two. */
export function kpiText(v: number | null | undefined, unit: string): string {
  if (v === null || v === undefined) return '—';
  return unit === '%' ? `${formatDec(String(v * 100), 1)}%` : `${formatDec(String(v), 2)} d`;
}
export const dmy = (iso: string | null | undefined): string => iso ? iso.slice(0, 10).split('-').reverse().join('/') : '—';
export const weekLabel = (w: { weekStart: string; weekEnd: string }): string => `${dmy(w.weekStart)} – ${dmy(w.weekEnd)}`;
export const chipKind = (s: string): string => s === 'OK' || s === 'READY' ? 'good' : s === 'CHECK' ? 'bad' : s === 'INFO' ? 'info' : 'warn';

// ── KPI card: baseline · this week · target, status line and a three-column chart ──

@Component({
  selector: 'v-kpi-card',
  imports: [...CHARTS],
  template: `
    <section class="card kpi">
      <h3>{{ kpi().code.replace('K', '') }}. {{ kpi().name }}</h3>
      <div class="kpi-nums">
        <div><span class="k">Baseline</span><span class="v num">{{ t(kpi().baseline) }}</span></div>
        <div class="now"><span class="k">This week</span><span class="v num">{{ t(kpi().value) }}</span></div>
        <div><span class="k">Target</span><span class="v num">{{ t(kpi().target) }}</span></div>
      </div>
      <p class="status" [class]="'status ' + kpi().status">{{ statusText() }}</p>
      @if (bars().length) { <v-columns [rows]="bars()" [series]="series" [format]="fmt" [tickFormat]="fmt" /> }
      <p class="faint basis">{{ basis() }}</p>
    </section>
  `,
  styles: `
    .kpi h3 { margin: 0 0 10px; font-size: 15px; }
    .kpi-nums { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-bottom: 6px; }
    .kpi-nums div { display: grid; gap: 2px; }
    .kpi-nums .k { font-size: 11px; text-transform: uppercase; letter-spacing: .04em; color: var(--text-3); }
    .kpi-nums .v { font-size: 20px; font-weight: 600; }
    .kpi-nums .now .v { color: var(--accent-strong); font-size: 24px; }
    .status { margin: 0 0 8px; font-weight: 600; font-size: 13px; }
    .status.on { color: var(--good); } .status.off { color: var(--bad); } .status.none, .status.nodata { color: var(--text-3); }
    .basis { margin: 6px 0 0; font-size: 12px; }
  `,
})
export class KpiCard {
  kpi = input.required<KpiValue>();
  series: ChartSeries[] = [{ name: 'Value', color: 'var(--chart-1)' }];
  t(v: number | null): string { return kpiText(v, this.kpi().unit); }
  fmt = (v: number): string => this.kpi().unit === '%' ? `${formatDec(String(v), 0)}%` : formatDec(String(v), 1);
  bars = computed<BarRow[]>(() => {
    const k = this.kpi(), m = k.unit === '%' ? 100 : 1;
    const rows: BarRow[] = [];
    if (k.baseline !== null) rows.push({ key: 'b', label: 'Baseline', values: [k.baseline * m] });
    if (k.value !== null) rows.push({ key: 'w', label: 'This week', values: [k.value * m] });
    if (k.target !== null) rows.push({ key: 't', label: 'Target', values: [k.target * m] });
    return rows;
  });
  statusText = computed(() => {
    const k = this.kpi();
    if (k.status === 'nodata') return '● No data this week';
    if (k.status === 'none') return 'No target set';
    return k.status === 'on' ? '● On target' : `● Off target — gap ${kpiText(k.gap, k.unit)}`;
  });
  basis = computed(() => {
    const k = this.kpi();
    if (k.numerator !== null && k.denominator !== null) return `${k.numerator} of ${k.denominator} · ${k.method}`;
    return `${k.basis ?? 0} cases · ${k.method}`;
  });
}

// ── File drop zone ────────────────────────────────────────────────────────────

export const ACCEPT = ['.xls', '.xlsx', '.csv'];

export function fileSize(n: number): string {
  return n < 1024 ? `${n} B` : n < 1048576 ? `${(n / 1024).toFixed(0)} KB` : `${(n / 1048576).toFixed(1)} MB`;
}

/**
 * One file to upload: click to browse or drop a file on it. Shows the chosen file with its size and a remove button.
 * In "replace" mode it is a slim row that hands the file straight to (chosen) instead of holding it.
 */
@Component({
  selector: 'v-kpi-drop',
  imports: [Icon],
  template: `
    <div class="drop" [class.over]="over()" [class.has]="!!file()" [class.slim]="mode() === 'replace'" [class.off]="disabled()" [class.bad]="!!problem()"
         (dragover)="dragOver($event)" (dragleave)="over.set(false)" (drop)="dropped($event)">
      <input #picker type="file" [accept]="ACCEPT.join(',')" (change)="picked(picker)" [disabled]="disabled()" [attr.aria-label]="label()" />
      @if (mode() === 'pick') {
        <div class="head">
          @if (step()) { <span class="step">{{ step() }}</span> }
          <div class="t"><strong>{{ label() }}</strong>@if (hint()) { <span class="faint">{{ hint() }}</span> }</div>
          <span class="badge" [class.req]="required()">{{ required() ? 'Required' : 'Optional' }}</span>
        </div>
        @if (file(); as f) {
          <div class="chosen">
            <span class="ok"><v-icon name="check" [size]="14" /></span>
            <div class="name"><strong [title]="f.name">{{ f.name }}</strong><span class="faint">{{ size(f.size) }}</span></div>
            <button type="button" class="link" (click)="picker.click()" [disabled]="disabled()">Change</button>
            <button type="button" class="x" (click)="clear(picker)" [disabled]="disabled()" aria-label="Remove file"><v-icon name="close" [size]="14" /></button>
          </div>
        } @else {
          <button type="button" class="target" (click)="picker.click()" [disabled]="disabled()">
            <v-icon name="data-import" [size]="20" />
            <span><strong>Drop the file here</strong> or <u>browse</u></span>
            <span class="faint">{{ ACCEPT.join(' · ') }}</span>
          </button>
        }
      } @else {
        <div class="t"><strong>{{ label() }}</strong><span class="faint">{{ hint() }}</span></div>
        <button type="button" class="btn" (click)="picker.click()" [disabled]="disabled()">
          <v-icon name="data-import" [size]="14" /> {{ over() ? 'Drop to replace' : 'Replace' }}
        </button>
      }
      @if (problem()) { <div class="problem">{{ problem() }}</div> }
    </div>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    input[type=file] { display: none; }
    .drop { border: 1px solid var(--border); border-radius: var(--radius-sm); background: var(--surface); padding: 12px; display: grid; gap: 10px;
            transition: border-color .15s, background .15s, box-shadow .15s; height: 100%; box-sizing: border-box; }
    .drop.over { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 3px var(--accent-soft); }
    .drop.has { border-color: color-mix(in srgb, var(--good) 45%, var(--border)); }
    .drop.bad { border-color: var(--bad); }
    .drop.off { opacity: .6; }
    .head { display: flex; align-items: flex-start; gap: 10px; }
    .step { flex: none; width: 24px; height: 24px; border-radius: 50%; display: grid; place-items: center; font-size: 12px; font-weight: 700;
            background: var(--accent-soft); color: var(--accent-strong); }
    .t { display: grid; gap: 2px; min-width: 0; flex: 1; font-size: 13px; }
    .t .faint { font-size: 12px; }
    .badge { flex: none; font-size: 11px; font-weight: 600; padding: 2px 8px; border-radius: 999px; background: var(--surface-2); color: var(--text-3); border: 1px solid var(--border); }
    .badge.req { color: var(--accent-strong); background: var(--accent-soft); border-color: transparent; }
    .target { all: unset; box-sizing: border-box; cursor: pointer; display: grid; justify-items: center; gap: 4px; text-align: center; padding: 18px 10px;
              border: 1.5px dashed var(--border-strong); border-radius: var(--radius-sm); color: var(--text-2); font-size: 13px; background: var(--surface-2); }
    .target:hover:not(:disabled), .target:focus-visible { border-color: var(--accent); color: var(--accent-strong); }
    .target:focus-visible { box-shadow: 0 0 0 3px var(--accent-soft); }
    .target:disabled { cursor: not-allowed; }
    .target u { color: var(--accent-strong); text-underline-offset: 2px; }
    .target .faint { font-size: 11px; letter-spacing: .02em; }
    .chosen { display: flex; align-items: center; gap: 10px; padding: 10px; border-radius: var(--radius-sm); background: var(--surface-2); }
    .ok { flex: none; width: 26px; height: 26px; border-radius: 50%; display: grid; place-items: center; color: #fff; background: var(--good); }
    .name { display: grid; min-width: 0; flex: 1; font-size: 13px; }
    .name strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .name .faint { font-size: 12px; }
    .link { all: unset; cursor: pointer; font-size: 12px; font-weight: 600; color: var(--accent-strong); }
    .link:focus-visible, .x:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; border-radius: 4px; }
    .x { all: unset; cursor: pointer; display: grid; place-items: center; width: 26px; height: 26px; border-radius: 6px; color: var(--text-3); }
    .x:hover { background: var(--border); color: var(--text); }
    .slim { display: flex; align-items: center; justify-content: space-between; gap: 10px; flex-wrap: wrap; padding: 10px 12px; }
    .slim .btn { display: inline-flex; align-items: center; gap: 6px; }
    .problem { grid-column: 1 / -1; flex-basis: 100%; font-size: 12px; color: var(--bad); }
  `,
})
export class KpiDrop {
  ACCEPT = ACCEPT;
  label = input.required<string>();
  hint = input<string | null>(null);
  step = input<number | null>(null);
  required = input(false);
  disabled = input(false);
  /** pick: holds the chosen file (two-way [(file)]). replace: emits (chosen) at once. */
  mode = input<'pick' | 'replace'>('pick');
  file = model<File | null>(null);
  chosen = output<File>();
  over = signal(false);
  problem = signal<string | null>(null);
  size = fileSize;

  dragOver(e: DragEvent): void {
    if (this.disabled()) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = 'copy';
    this.over.set(true);
  }

  dropped(e: DragEvent): void {
    e.preventDefault();
    this.over.set(false);
    if (this.disabled()) return;
    const files = e.dataTransfer?.files;
    if (!files?.length) return;
    if (files.length > 1) { this.problem.set('Drop one file.'); return; }
    this.take(files[0]);
  }

  picked(el: HTMLInputElement): void {
    const f = el.files?.[0];
    el.value = '';
    if (f) this.take(f);
  }

  clear(el: HTMLInputElement): void { el.value = ''; this.problem.set(null); this.file.set(null); }

  private take(f: File): void {
    const ext = f.name.slice(f.name.lastIndexOf('.')).toLowerCase();
    if (!ACCEPT.includes(ext)) { this.problem.set(`${f.name} is not an Excel or CSV file (${ACCEPT.join(', ')}).`); return; }
    this.problem.set(null);
    if (this.mode() === 'replace') this.chosen.emit(f); else this.file.set(f);
  }
}
