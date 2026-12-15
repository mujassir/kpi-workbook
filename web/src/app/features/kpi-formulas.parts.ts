import { Component, ElementRef, booleanAttribute, computed, effect, inject, input, model, output, signal, untracked, viewChild } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { EngineSource } from '../core/engine-source';
import { HospitalStore } from '../core/hospital';

export { EngineSource };
import { DatasetEdit, ExprKind, FormulaCatalog, FormulaProblem, PreviewResult, ValidateResult, fmtValue } from './kpi-formulas.models';

interface Suggestion { text: string; insert: string; hint: string; }

/**
 * An expression box: checks the expression as you type (unknown fields, parameters, functions, with the character they are about)
 * and suggests fields, @parameters, functions and datasets. Kind says where it runs: row (on the dataset's rows), scalar
 * (no row: aggregates across datasets), order (a sort list) or template (a detail line with {expressions}).
 */
@Component({
  selector: 'v-expr',
  imports: [FormsModule],
  template: `
    <label class="xl" [attr.for]="id">{{ label() }}@if (hint()) { <span class="faint"> · {{ hint() }}</span> }</label>
    <div class="xwrap">
      @if (multiline()) {
        <textarea #box [id]="id" rows="2" spellcheck="false" autocomplete="off" [placeholder]="placeholder()" [ngModel]="value() ?? ''"
          (ngModelChange)="onInput($event)" (keydown)="onKey($event)" (blur)="open.set(false)" [class.bad]="problems().length > 0"
          [attr.aria-invalid]="problems().length > 0"></textarea>
      } @else {
        <input #box [id]="id" type="text" spellcheck="false" autocomplete="off" [placeholder]="placeholder()" [ngModel]="value() ?? ''"
          (ngModelChange)="onInput($event)" (keydown)="onKey($event)" (blur)="open.set(false)" [class.bad]="problems().length > 0"
          [attr.aria-invalid]="problems().length > 0" />
      }
      @if (open() && suggestions().length) {
        <ul class="sugg" role="listbox">
          @for (s of suggestions(); track s.text; let i = $index) {
            <li role="option" [attr.aria-selected]="i === active()" [class.on]="i === active()" (mousedown)="$event.preventDefault(); accept(s)">
              <code>{{ s.text }}</code><span class="faint">{{ s.hint }}</span>
            </li>
          }
        </ul>
      }
    </div>
    @for (p of problems(); track $index) {
      <div class="xerr" role="alert">
        {{ p.message }}@if (p.position >= 0) { <span class="faint"> (character {{ p.position + 1 }})</span> }
        @if (p.position >= 0 && (value() ?? '').length < 400) { <pre class="xmark">{{ value() }}
{{ marker(p.position) }}</pre> }
      </div>
    }
  `,
  styles: `
    :host { display: block; margin-bottom: 12px; }
    .xl { display: block; font-size: 12.5px; font-weight: 600; color: var(--text-2); margin-bottom: 5px; }
    .xwrap { position: relative; }
    input, textarea { width: 100%; box-sizing: border-box; font-family: var(--mono); font-size: 13px; }
    textarea { resize: vertical; min-height: 58px; }
    .bad { border-color: var(--bad) !important; }
    .sugg { position: absolute; z-index: 30; left: 0; right: 0; top: 100%; margin: 4px 0 0; padding: 4px; list-style: none; background: var(--surface-solid);
      border: 1px solid var(--border-strong); border-radius: 10px; box-shadow: var(--shadow-md, 0 8px 24px rgba(0,0,0,.14)); max-height: 260px; overflow: auto; }
    .sugg li { display: flex; gap: 10px; align-items: baseline; padding: 6px 8px; border-radius: 7px; cursor: pointer; font-size: 12.5px; }
    .sugg li code { background: none; border: 0; padding: 0; }
    .sugg li.on, .sugg li:hover { background: var(--accent-soft); }
    .sugg li span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .xerr { color: var(--bad); font-size: 12.5px; margin-top: 5px; }
    .xmark { margin: 4px 0 0; font-family: var(--mono); font-size: 12px; color: var(--text-2); white-space: pre; overflow-x: auto; background: var(--surface-2);
      border: 1px solid var(--border); border-radius: 6px; padding: 6px 8px; }
  `,
})
export class ExprInput {
  private api = inject(Api);
  private static seq = 0;
  readonly id = `expr-${++ExprInput.seq}`;

  value = model<string | null>(null);
  label = input('');
  hint = input<string | null>(null);
  placeholder = input('');
  kind = input<ExprKind>('row');
  /** The dataset whose rows the expression reads (row, order, template). */
  dataset = input<string | null>(null);
  /** Draft datasets to check against (the dataset editor's unsaved steps). */
  datasets = input<Record<string, DatasetEdit> | null>(null);
  catalog = input<FormulaCatalog | null>(null);
  multiline = input(false, { transform: booleanAttribute });
  /** Problems found by the server for this box (shown with the ones found while typing). */
  external = input<FormulaProblem[]>([]);

  private box = viewChild<ElementRef<HTMLInputElement | HTMLTextAreaElement>>('box');
  private checked = signal<FormulaProblem[]>([]);
  private fields = signal<string[]>([]);
  problems = computed(() => [...this.checked(), ...this.external().filter(e => !this.checked().some(c => c.message === e.message))]);
  open = signal(false);
  active = signal(0);
  suggestions = signal<Suggestion[]>([]);
  private timer: ReturnType<typeof setTimeout> | null = null;
  private ticket = 0;

  constructor() {
    effect(() => {
      const body = { expr: this.value(), kind: this.kind(), datasetKey: this.dataset(), datasets: this.datasets() };
      untracked(() => this.schedule(body));
    });
  }

  private schedule(body: unknown): void {
    if (this.timer) clearTimeout(this.timer);
    const t = ++this.ticket;
    this.timer = setTimeout(async () => {
      try {
        const r = await firstValueFrom(this.api.post<ValidateResult>('kpi/formulas/validate', body));
        if (t === this.ticket) { this.checked.set(r.problems); this.fields.set(r.fields); }
      } catch { /* the page shows API errors */ }
    }, 350);
  }

  marker(pos: number): string { return ' '.repeat(Math.max(0, pos)) + '^'; }

  onInput(v: string): void {
    this.value.set(v === '' ? null : v);
    this.suggest();
  }

  private token(): { text: string; start: number; end: number } | null {
    const el = this.box()?.nativeElement;
    const text = this.value() ?? '';
    const end = el?.selectionStart ?? text.length;
    const m = /[@A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z0-9_]*)?$/.exec(text.slice(0, end));
    return m ? { text: m[0], start: end - m[0].length, end } : null;
  }

  private suggest(): void {
    const tok = this.token();
    const cat = this.catalog();
    if (!tok || !cat) { this.open.set(false); return; }
    const low = tok.text.toLowerCase();
    let list: Suggestion[] = [];
    if (tok.text.startsWith('@')) {
      list = cat.parameters.filter(p => ('@' + p).toLowerCase().startsWith(low)).map(p => ({ text: '@' + p, insert: '@' + p, hint: p === 'ListA' || p === 'ListB' ? 'clinic list (Settings → Clinics)' : 'parameter' }));
    } else if (tok.text.includes('.')) {
      const [head, tail] = tok.text.split('.');
      list = cat.context.filter(c => c.name.toLowerCase().startsWith(head.toLowerCase() + '.') && c.name.split('.')[1].toLowerCase().startsWith(tail.toLowerCase()))
        .map(c => ({ text: c.name, insert: c.name, hint: c.description ?? '' }));
    } else {
      const vars = this.kind() === 'template' ? cat.templateVariables.map(v => ({ text: v.name, insert: v.name, hint: v.description })) : [];
      const fields = this.kind() === 'scalar' ? [] : this.fields().map(f => ({ text: f, insert: f, hint: 'field' }));
      const fns = cat.functions.map(f => ({ text: f.name, insert: f.name + '(', hint: f.signature + ' · ' + f.description }));
      const sets = cat.datasets.map(d => ({ text: d, insert: d, hint: 'dataset (inside count, sum, …)' }));
      const ctx = ['Week', 'Hospital', 'Entries'].map(o => ({ text: o, insert: o + '.', hint: 'context' }));
      list = [...vars, ...fields, ...fns, ...sets, ...ctx].filter(s => s.text.toLowerCase().startsWith(low) && s.text.toLowerCase() !== low);
    }
    this.suggestions.set(list.slice(0, 10));
    this.active.set(0);
    this.open.set(list.length > 0);
  }

  onKey(e: KeyboardEvent): void {
    if (!this.open()) return;
    const n = this.suggestions().length;
    if (e.key === 'ArrowDown') { e.preventDefault(); this.active.set((this.active() + 1) % n); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); this.active.set((this.active() - 1 + n) % n); }
    else if (e.key === 'Enter' || e.key === 'Tab') { e.preventDefault(); this.accept(this.suggestions()[this.active()]); }
    else if (e.key === 'Escape') { e.preventDefault(); this.open.set(false); }
  }

  accept(s: Suggestion): void {
    const tok = this.token();
    if (!tok) return;
    const text = this.value() ?? '';
    // Replace the whole word around the caret, not only the part before it (the caret may sit inside "hou|rs").
    const end = tok.end + (/^[A-Za-z0-9_]*/.exec(text.slice(tok.end))?.[0].length ?? 0);
    // A function's "(" is added only when the text does not already have one there: "minutes(a, b)" → "hours(a, b)".
    let insert = s.insert;
    let pos = tok.start + insert.length;
    if (insert.endsWith('(') && /^\s*\(/.test(text.slice(end))) {
      insert = insert.slice(0, -1);
      pos = tok.start + insert.length + (/^\s*\(/.exec(text.slice(end))![0].length);
    }
    this.value.set(text.slice(0, tok.start) + insert + text.slice(end));
    this.open.set(false);
    setTimeout(() => { const el = this.box()?.nativeElement; if (el) { el.focus(); el.setSelectionRange(pos, pos); } });
  }
}

/**
 * The preview beside an editor: the hospital and week, the draft's value next to the coded one, the last weeks of both,
 * how each dataset was built step by step (rows in → out, with rows a step left out) and the rows counted.
 */
@Component({
  selector: 'v-formula-preview',
  imports: [FormsModule, RouterLink, DecimalPipe],
  template: `
    <div class="pv-head">
      <select aria-label="Hospital" [ngModel]="hospital()" (ngModelChange)="hospitalChange.emit($event)">
        @for (h of hospitals.list.value() ?? []; track h.slug) { <option [value]="h.slug">{{ h.name }}</option> }
      </select>
      <select aria-label="Week" [ngModel]="result()?.week?.id ?? null" (ngModelChange)="weekChange.emit($event)">
        @for (w of result()?.weeks ?? []; track w.id) { <option [value]="w.id" [disabled]="w.imported">{{ w.title }} · {{ w.weekStart }}{{ w.imported ? ' (imported)' : '' }}</option> }
      </select>
      @if (loading()) { <span class="faint pv-busy"><span class="v-spin" aria-hidden="true"></span>Calculating…</span> }
    </div>

    @if (result(); as r) {
      @if (r.error) { <p class="notice bad" role="alert">{{ r.error }}</p> }
      @if (r.problems.length) {
        <div class="notice warn"><strong>{{ r.problems.length }} problem{{ r.problems.length === 1 ? '' : 's' }} to fix before publishing</strong>
          <ul>@for (p of r.problems; track $index) { <li><strong>{{ p.where }}</strong>: {{ p.message }}</li> }</ul></div>
      }

      @if (!datasetOnly()) {
        <div class="pv-values">
          <div class="pv-v"><span class="faint">This formula</span><strong>{{ fmt(r.value) }}</strong>
            @if (r.numerator !== null) { <span class="faint">{{ r.numerator | number:'1.0-2' }} ÷ {{ r.denominator | number:'1.0-2' }}</span> }
            @else if (r.basis !== null) { <span class="faint">n = {{ r.basis }}</span> }</div>
          @if (compare()) {
          <div class="pv-v"><span class="faint">Built-in code</span><strong>{{ fmt(r.coded?.value) }}</strong>
            @if (r.coded?.numerator !== null && r.coded?.numerator !== undefined) { <span class="faint">{{ r.coded!.numerator }} ÷ {{ r.coded!.denominator }}</span> }
            @else if (r.coded?.basis !== null && r.coded?.basis !== undefined) { <span class="faint">n = {{ r.coded!.basis }}</span> }</div>
          } @else {
          <div class="pv-v"><span class="faint">Built-in code</span><span class="faint">None: a KPI created in the KPI Engine is calculated by its formula only.</span></div>
          }
          <div class="pv-m">
            @if (r.match === true) { <span class="chip good">Same as the built-in code</span> }
            @else if (r.match === false) { <span class="chip warn">Differs from the built-in code</span> }
          </div>
        </div>
        @if (r.detail) { <p class="pv-detail"><span class="faint">Detail:</span> {{ r.detail }}</p> }
        @if (r.coded?.detail && r.coded?.detail !== r.detail) { <p class="pv-detail faint">Built-in code: {{ r.coded!.detail }}</p> }

        @if (r.series.length > 1) {
          <h3>Last {{ r.series.length }} weeks</h3>
          <svg class="pv-chart" [attr.viewBox]="'0 0 ' + W + ' ' + H" role="img" [attr.aria-label]="compare() ? 'This formula and the built-in code, week by week' : 'This formula, week by week'">
            @if (compare()) { <polyline class="coded" [attr.points]="line(r.series, 'coded')" /> }
            <polyline class="draft" [attr.points]="line(r.series, 'value')" />
            @for (p of r.series; track p.weekId; let i = $index) {
              <circle [attr.cx]="x(i, r.series.length)" [attr.cy]="y(p.value, r.series)" r="3" [class.off]="!p.match" />
            }
          </svg>
          <p class="legend"><span class="sw draft"></span>This formula @if (compare()) { <span class="sw coded"></span>Built-in code }</p>
          <table class="pv-t">
            <thead><tr><th>Week</th><th class="n">Formula</th>@if (compare()) { <th class="n">Built-in code</th> }<th></th></tr></thead>
            <tbody>@for (p of r.series; track p.weekId) {
              <tr><td>{{ p.title }}</td><td class="n">{{ fmt(p.value) }}</td>@if (compare()) { <td class="n">{{ fmt(p.coded) }}</td> }
                <td>@if (p.error) { <span class="chip bad" [title]="p.error">error</span> } @else if (!compare()) { } @else if (p.match) { <span class="good">✓</span> } @else { <span class="warn">≠</span> }</td></tr>
            }</tbody>
          </table>
        }
      }

      @if (r.funnel.length) {
        <h3>How the rows are built</h3>
        @for (d of r.funnel; track d.key) {
          <details class="pv-ds" [open]="$last">
            <summary><a [routerLink]="['/kpi-engine/datasets', d.key]" (click)="$event.stopPropagation()"><code>{{ d.key }}</code></a> {{ d.name }}
              <span class="faint">· from <code>{{ d.baseKey }}</code> {{ d.baseRows | number }} rows → {{ d.rows | number }}</span></summary>
            <ol class="steps">
              @for (s of d.steps; track s.order) {
                <li>
                  <div class="st">
                    <span class="op">{{ s.op }}</span><code class="lbl">{{ s.label }}</code>
                    <span class="cnt">{{ s.in | number }} → <strong>{{ s.out | number }}</strong></span>
                  </div>
                  <div class="bar"><span [style.width.%]="s.in ? 100 * s.out / s.in : 0"></span></div>
                  @if (s.note) { <div class="faint note">{{ s.note }}</div> }
                  @if (s.dropped.length) {
                    <details class="drop"><summary>{{ s.in - s.out | number }} rows left out · see {{ s.dropped.length }}</summary>
                      <div class="scroll"><table class="pv-t rows">
                        <thead><tr>@for (k of cols(s.dropped); track k) { <th>{{ k }}</th> }</tr></thead>
                        <tbody>@for (row of s.dropped; track $index) { <tr>@for (k of cols(s.dropped); track k) { <td>{{ cell(row[k]) }}</td> }</tr> }</tbody>
                      </table></div>
                    </details>
                  }
                </li>
              }
            </ol>
          </details>
        }
      }

      @if (showRows() && r.rows.length) {
        @let flag = datasetOnly() ? null : r.rowFlag;
        <h3>{{ datasetOnly() ? 'Rows' : 'Rows counted' }} <span class="faint">({{ r.rowCount | number }}{{ r.rowCount > r.rows.length ? ', first ' + r.rows.length + ' shown' : '' }})</span>
          @let total = allColCount(r);
          @if (total > shortCols(r).length) {
            <label class="chk" [title]="'The table shows ' + shortCols(r).length + ' of ' + total + ' fields. Tick to see them all.'">
              <input type="checkbox" [(ngModel)]="allCols" /> Show all {{ total }} columns</label>
          }</h3>
        @if (flag) {
          <p class="flagnote">
            @if (flag === 'numerator') {
              Every row listed is in the denominator. <span class="tick">✓</span> marks the rows that also meet the numerator
              <code>{{ r.rowFlagExpr }}</code>: <strong>{{ r.flaggedCount | number }} of {{ r.rowCount | number }}</strong>.
            } @else {
              <span class="tick">✓</span> marks the rows whose value counts (<code>{{ r.rowFlagExpr }}</code>): <strong>{{ r.flaggedCount | number }} of {{ r.rowCount | number }}</strong>.
              Greyed rows have no value or one out of range.
            }
          </p>
        }
        <div class="scroll"><table class="pv-t rows">
          <thead><tr>
            @if (flag === 'numerator') { <th>In numerator</th> }
            @if (flag === 'range') { <th>Counts</th><th class="n">Value</th> }
            @for (k of rowCols(r); track k) { <th>{{ k }}</th> }</tr></thead>
          <tbody>@for (row of r.rows; track $index) {
            <tr [class.dim]="flag === 'range' && !row.counted" [class.hit]="flag === 'numerator' && row.counted">
              @if (flag === 'numerator') { <td class="tk">{{ row.counted ? '✓' : '' }}</td> }
              @if (flag === 'range') { <td class="tk">{{ row.counted ? '✓' : '' }}</td><td class="n">{{ row.value === null ? '' : (row.value | number:'1.0-2') }}</td> }
              @for (k of rowCols(r); track k) { <td>{{ cell(row.fields[k]) }}</td> }
            </tr>
          }</tbody>
        </table></div>
      }
    } @else if (!loading()) { <p class="faint">Change the formula to see it calculated.</p> }
  `,
  styles: `
    :host { display: block; }
    .pv-head { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; margin-bottom: 12px; }
    .pv-head select { min-width: 140px; max-width: 100%; }
    .pv-busy { display: inline-flex; gap: 6px; align-items: center; font-size: 12.5px; }
    .pv-values { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-bottom: 8px; }
    .pv-v { display: flex; flex-direction: column; gap: 2px; padding: 10px 12px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface-2); }
    .pv-v strong { font-size: 24px; letter-spacing: -0.02em; }
    .pv-v span { font-size: 12px; }
    .pv-m { grid-column: 1 / -1; }
    .pv-detail { font-size: 13px; margin: 4px 0; }
    h3 { font-size: 13px; text-transform: uppercase; letter-spacing: .05em; color: var(--text-3); margin: 18px 0 8px; display: flex; gap: 10px; align-items: center; }
    h3 .chk { text-transform: none; letter-spacing: 0; margin-left: auto; font-weight: 500; display: inline-flex; gap: 5px; align-items: center; }
    .pv-chart { width: 100%; max-width: 640px; height: auto; max-height: 180px; display: block; }
    .pv-chart polyline { fill: none; stroke-width: 2; }
    .pv-chart .draft { stroke: var(--accent); }
    .pv-chart .coded { stroke: var(--text-3); stroke-dasharray: 4 3; }
    .pv-chart circle { fill: var(--accent); }
    .pv-chart circle.off { fill: var(--warn); }
    .legend { font-size: 12px; color: var(--text-2); display: flex; gap: 6px; align-items: center; margin: 2px 0 6px; }
    .sw { display: inline-block; width: 16px; height: 0; border-top: 2px solid var(--accent); margin-left: 8px; }
    .sw.coded { border-top: 2px dashed var(--text-3); }
    table.pv-t { width: 100%; border-collapse: collapse; font-size: 12.5px; }
    table.pv-t th, table.pv-t td { padding: 5px 7px; border-bottom: 1px solid var(--border); text-align: left; white-space: nowrap; }
    table.pv-t th { color: var(--text-3); font-weight: 650; font-size: 11px; text-transform: uppercase; letter-spacing: .04em; }
    table.pv-t .n { text-align: right; font-variant-numeric: tabular-nums; }
    table.rows td { max-width: 220px; overflow: hidden; text-overflow: ellipsis; }
    tr.dim td { color: var(--text-3); }
    tr.hit td { background: color-mix(in srgb, var(--accent) 7%, transparent); }
    td.tk { color: var(--accent-strong); font-weight: 700; text-align: center; }
    .flagnote { font-size: 12.5px; color: var(--text-2); margin: -2px 0 8px; line-height: 1.5; }
    .flagnote .tick { color: var(--accent-strong); font-weight: 700; }
    .flagnote code { font-size: 12px; }
    .scroll { overflow-x: auto; border: 1px solid var(--border); border-radius: 8px; }
    .pv-ds { border: 1px solid var(--border); border-radius: 10px; padding: 8px 10px; margin-bottom: 8px; }
    .pv-ds > summary { font-size: 13px; }
    .steps { margin: 8px 0 0; padding-left: 20px; }
    .steps li { margin-bottom: 8px; font-size: 12.5px; }
    .st { display: flex; gap: 8px; align-items: baseline; flex-wrap: wrap; }
    .op { font-weight: 650; color: var(--text-2); min-width: 60px; }
    .lbl { white-space: normal; word-break: break-word; flex: 1; min-width: 160px; }
    .cnt { font-variant-numeric: tabular-nums; white-space: nowrap; }
    .bar { height: 4px; background: var(--surface-3); border-radius: 99px; margin-top: 4px; overflow: hidden; }
    .bar span { display: block; height: 100%; background: var(--accent); }
    .note { margin-top: 2px; }
    .drop { margin-top: 4px; }
    .drop summary { font-size: 12px; color: var(--text-2); }
    .notice ul { margin: 6px 0 0; padding-left: 18px; }
  `,
})
export class FormulaPreview {
  hospitals = inject(HospitalStore);
  result = input<PreviewResult | null>(null);
  loading = input(false);
  hospital = input<string | null>(null);
  datasetOnly = input(false, { transform: booleanAttribute });
  /** Show the table of rows (the KPI editor hides it in side-by-side view). */
  showRows = input(true);
  /** Compare with the built-in code (false for a KPI created in the KPI Engine, which has none). */
  compare = input(true);
  hospitalChange = output<string>();
  weekChange = output<string>();
  allCols = false;
  readonly W = 320;
  readonly H = 90;

  fmt(v: number | null | undefined): string { return fmtValue(v, this.result()?.unit ?? 'count'); }

  cell(v: unknown): string {
    if (v === null || v === undefined) return '';
    if (typeof v === 'number') return Number.isInteger(v) ? String(v) : v.toFixed(2);
    if (typeof v === 'boolean') return v ? 'yes' : 'no';
    return String(v);
  }

  cols(rows: Record<string, unknown>[]): string[] {
    const keys = new Set<string>();
    for (const r of rows) for (const k of Object.keys(r)) keys.add(k);
    return [...keys];
  }

  /** The row fields to show: every field, or the row number, the fields the steps added and the first few source fields. */
  rowCols(r: PreviewResult): string[] { return this.allCols ? this.cols(r.rows.map(x => x.fields)) : this.shortCols(r); }
  allColCount(r: PreviewResult): number { return this.cols(r.rows.map(x => x.fields)).length; }
  /** The shorter set shown by default: the first source fields and the fields the steps added, at most 16. */
  shortCols(r: PreviewResult): string[] {
    const all = this.cols(r.rows.map(x => x.fields));
    if (all.length <= 14) return all;
    const source = all.slice(0, Math.max(0, all.length - 12));
    const derived = all.slice(source.length);
    return [...source.slice(0, Math.max(2, 14 - derived.length)), ...derived].slice(0, 16);
  }

  private range(s: { value: number | null; coded: number | null }[]): [number, number] {
    const vs = s.flatMap(p => [p.value, p.coded]).filter((v): v is number => v !== null && !Number.isNaN(v));
    if (!vs.length) return [0, 1];
    const lo = Math.min(...vs), hi = Math.max(...vs);
    return lo === hi ? [lo - 1, hi + 1] : [lo, hi];
  }
  x(i: number, n: number): number { return 8 + (n <= 1 ? 0 : i * (this.W - 16) / (n - 1)); }
  y(v: number | null, s: { value: number | null; coded: number | null }[]): number {
    if (v === null) return -10;
    const [lo, hi] = this.range(s);
    return this.H - 8 - (v - lo) / (hi - lo) * (this.H - 16);
  }
  line(s: { value: number | null; coded: number | null }[], key: 'value' | 'coded'): string {
    return s.map((p, i) => p[key] === null ? null : `${this.x(i, s.length)},${this.y(p[key], s)}`).filter(Boolean).join(' ');
  }
}

// ── The KPI Engine guide: one button and panel for every KPI Engine page ─────────────────

export type EnginePage = 'kpis' | 'kpi' | 'datasets' | 'dataset' | 'parameters' | 'config';

/** The "How it works" button of a KPI Engine page; it opens and closes <v-engine-guide>. */
@Component({
  selector: 'v-engine-guide-btn',
  template: `
    <button class="btn gbtn" type="button" (click)="open.set(!open())" [class.on]="open()" [attr.aria-expanded]="open()" aria-controls="engine-guide"
      title="How the KPI Engine works">
      <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M9.6 9.3a2.5 2.5 0 0 1 4.8 1c0 1.7-2.4 2.2-2.4 3.7"/><path d="M12 17.2h.01"/></svg>
      <span>How it works</span>
      <svg class="chev" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg>
    </button>`,
  styles: `
    :host { display: inline-flex; }
    .gbtn { display: inline-flex; align-items: center; gap: 7px; }
    .gbtn .chev { color: var(--text-3); transition: transform .15s; }
    .gbtn.on { border-color: var(--accent); color: var(--accent-strong); background: var(--accent-soft); }
    .gbtn.on .chev { transform: rotate(180deg); color: inherit; }`,
})
export class EngineGuideButton {
  open = model(false);
}

/**
 * How the KPI Engine works: the three pieces and how they connect (the current page marked), what it changes today,
 * the editing steps, and tips for the page it is on.
 */
@Component({
  selector: 'v-engine-guide',
  imports: [RouterLink],
  template: `
    @if (open()) {
      <section class="card eg" id="engine-guide" aria-label="How the KPI Engine works">
        <div class="eg-head">
          <div><h2>How the KPI Engine works</h2>
            <p class="eg-sub">Every KPI's calculation, written out as data you can read, test and edit.</p></div>
          <button class="x" type="button" (click)="open.set(false)" aria-label="Close" title="Close">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M6 6l12 12M18 6 6 18"/></svg></button>
        </div>

        <div class="flow" role="list" aria-label="The pieces of a KPI">
          <div class="node src" role="listitem"><span class="n-k">Uploaded files</span><span class="n-d">The weekly admissions, SSI, approvals and cancellations reports</span></div>
          <span class="arr" aria-hidden="true">→</span>
          <a class="node" role="listitem" routerLink="/kpi-engine/datasets" [class.here]="area() === 'datasets'">
            <span class="n-k">Datasets @if (area() === 'datasets') { <em>you are here</em> }</span>
            <span class="n-d">Which rows: steps that filter, sort, remove duplicates and match rows</span></a>
          <span class="arr" aria-hidden="true">→</span>
          <a class="node" role="listitem" routerLink="/kpi-engine/kpis" [class.here]="area() === 'kpis'">
            <span class="n-k">KPIs @if (area() === 'kpis') { <em>you are here</em> }</span>
            <span class="n-d">How those rows become the figure: a rate, mean, median or count</span></a>
          <span class="arr" aria-hidden="true">→</span>
          <div class="node out" role="listitem"><span class="n-k">The figure</span><span class="n-d">Checked against the built-in code's value</span></div>
        </div>
        <a class="param" routerLink="/kpi-engine/parameters" [class.here]="area() === 'parameters'">
          <span class="n-k">Parameters @if (area() === 'parameters') { <em>you are here</em> }</span>
          <span class="n-d">Thresholds and lists both use, such as the 15-minute grace for an on-time start. Written <code>&#64;name</code> in a formula.</span></a>

        <div class="cols">
          <div class="today">
            @if (source.live()) {
              <h3><span class="dot" aria-hidden="true"></span> The dashboards use these formulas</h3>
              <p><a routerLink="/kpi-engine/settings">Engine settings</a> has the KPI Engine as the calculation source: the dashboards show what the
                published formulas give, and publishing a change recalculates every week. The <strong>parity check</strong> still compares each formula
                with the app's built-in code: <span class="chip good">✓ 10/10 weeks</span> means they agreed every time.</p>
            } @else {
              <h3><span class="dot" aria-hidden="true"></span> The dashboards are not affected</h3>
              <p>They use the app's built-in code (<a routerLink="/kpi-engine/settings">Engine settings</a>). These formulas are a full copy of it. The
                <strong>parity check</strong> runs each formula on every stored week and compares it with the built-in figure: <span class="chip good">✓ 10/10 weeks</span>
                means they agreed every time. Switch to the formulas in Engine settings once their parity holds.</p>
            }
          </div>
          <div>
            <h3>Making a change</h3>
            <ol class="steps">
              <li><b>Edit</b><span>Fields, <code>&#64;parameters</code> and functions autocomplete; errors show where they are.</span></li>
              <li><b>Preview</b><span>Any hospital and stored week, next to the built-in code's value.</span></li>
              <li><b>Save draft</b><span>Kept for later; nothing else changes.</span></li>
              <li><b>Publish</b><span>Becomes the current version{{ source.live() ? ' and the dashboards are recalculated' : '' }}. Earlier ones stay in History to restore.</span></li>
            </ol>
          </div>
        </div>

        <div class="tips">
          <h3>On this page</h3>
          <ul>
            @switch (page()) {
              @case ('kpis') {
                <li>Open a KPI to see and edit its calculation, its preview and its history.</li>
                <li><b>Parity</b> shows the last check for each KPI. <b>Run parity check</b> runs it again on every stored week, for example after publishing a change.</li>
                <li><b>Calculated by</b> says what the dashboards use for that KPI: {{ source.live() ? 'its KPI Engine formula' : 'the built-in code' }}, as set in Engine settings.</li>
              }
              @case ('kpi') {
                <li><b>Calculation</b>: choose how it is worked out, the dataset it reads and the expressions for each part.</li>
                <li><b>Parameters</b>: type a value to try it. The preview uses it at once; nothing is saved until you choose to.</li>
                <li><b>Preview</b>: the funnel shows how many rows each dataset step keeps. In the tabbed view it also lists the rows counted.</li>
                <li>The icons beside "All KPIs" switch between side by side and one section at a time.</li>
              }
              @case ('datasets') {
                <li>Each dataset starts from an uploaded file or another dataset, and runs its steps in order.</li>
                <li><b>Used by</b> lists the KPIs that read it. Changing a dataset changes every one of them.</li>
              }
              @case ('dataset') {
                <li>Steps run from top to bottom. Use the arrows to reorder them.</li>
                <li>The preview shows how many rows go in and out of each step, and the rows that come out.</li>
                <li>Publishing changes every KPI listed under "Used by".</li>
              }
              @case ('config') {
                <li><b>Calculation source</b> sets what the dashboards, group overview, trends and Excel export calculate the KPIs with.</li>
                <li>Switching recalculates every stored week. Run the parity check first: every KPI should match the built-in code.</li>
                <li>The tables by clinic, doctor and room, and the data checks, always come from the built-in code.</li>
              }
              @case ('parameters') {
                <li>A change applies to every formula that uses the parameter. <b>Used by</b> lists them.</li>
                <li>The default is the value built into the app; reset a parameter to go back to it.</li>
              }
            }
            <li class="faint">Only group admins see the KPI Engine. Patient numbers in previews are masked and names are left out.</li>
          </ul>
        </div>
      </section>
    }`,
  styles: `
    :host { display: block; }
    .eg { margin-bottom: 16px; font-size: 13.5px; line-height: 1.55; color: var(--text-2);
      background: linear-gradient(180deg, var(--accent-softer), transparent 140px), var(--surface); border-color: color-mix(in srgb, var(--accent) 25%, var(--border)); }
    .eg-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .eg h2 { margin: 0; color: var(--text); }
    .eg-sub { margin: 2px 0 0; color: var(--text-3); }
    .x { display: grid; place-items: center; width: 30px; height: 30px; border-radius: 8px; border: 1px solid transparent; background: none; color: var(--text-3); cursor: pointer; }
    .x:hover { background: var(--surface-hover); color: var(--text); border-color: var(--border); }
    .eg h3 { margin: 0 0 6px; font-size: 13.5px; color: var(--text); display: flex; align-items: center; gap: 8px; }
    .eg code { font-size: 12px; }

    .flow { display: grid; grid-template-columns: 1fr auto 1fr auto 1fr auto 1fr; align-items: stretch; gap: 8px; margin-top: 16px; }
    .node, .param { display: flex; flex-direction: column; gap: 3px; padding: 10px 12px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); text-decoration: none; color: inherit; }
    a.node:hover, a.param:hover { border-color: var(--accent); }
    .node.src, .node.out { background: var(--surface-2); border-style: dashed; }
    .here { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
    .n-k { font-weight: 650; color: var(--text); display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .n-k em { font-style: normal; font-size: 11px; font-weight: 650; padding: 2px 7px; border-radius: 99px; background: var(--accent-soft); color: var(--accent-strong); }
    .n-d { font-size: 12.5px; color: var(--text-3); line-height: 1.45; }
    .arr { align-self: center; color: var(--text-3); font-size: 18px; }
    .param { margin: 8px 0 0; flex-direction: row; align-items: baseline; gap: 10px; flex-wrap: wrap; border-left: 3px solid var(--accent); }

    .cols { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-top: 16px; }
    .today { padding: 12px 14px; border-radius: 10px; background: var(--good-soft); }
    .today p { margin: 0; }
    .dot { width: 8px; height: 8px; border-radius: 50%; background: var(--good); }
    .steps { list-style: none; counter-reset: s; margin: 0; padding: 0; display: grid; gap: 6px; }
    .steps li { counter-increment: s; display: grid; grid-template-columns: 22px 92px 1fr; gap: 8px; align-items: baseline; }
    .steps li::before { content: counter(s); display: grid; place-items: center; width: 20px; height: 20px; border-radius: 50%; background: var(--accent-soft); color: var(--accent-strong); font-size: 11.5px; font-weight: 700; }
    .steps b { color: var(--text); }

    .tips { margin-top: 16px; padding-top: 12px; border-top: 1px solid var(--border); }
    .tips ul { margin: 0; padding-left: 20px; display: grid; gap: 3px; }
    .tips .faint { color: var(--text-3); margin-top: 4px; }
    .tips b { color: var(--text); }

    @media (max-width: 1100px) {
      .flow { grid-template-columns: 1fr; } .arr { transform: rotate(90deg); justify-self: center; }
      .cols { grid-template-columns: 1fr; }
    }`,
})
export class EngineGuide {
  page = input.required<EnginePage>();
  open = model(false);
  source = inject(EngineSource);
  constructor() { effect(() => { if (this.open()) untracked(() => this.source.load()); }); }
  area = computed(() => ({ kpis: 'kpis', kpi: 'kpis', datasets: 'datasets', dataset: 'datasets', parameters: 'parameters', config: null } as const)[this.page()]);
}
