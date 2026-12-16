import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { API, Api } from '../core/api';
import { toApiError } from '../core/auth';
import { HospitalStore } from '../core/hospital';
import { KpiGroups } from '../core/kpi-groups';
import { apiResource } from '../core/resource';
import { Confirm } from '../shared/confirm';
import { Download } from '../shared/download';
import { Icon } from '../shared/icon';
import { UI } from '../shared/ui';
import { EngineGuide, EngineGuideButton, EngineSource, ExprInput, FormulaPreview } from './kpi-formulas.parts';
import {
  BETTERS, CalculationSource, DatasetDetail, EngineChange, EngineConfig, EngineImportResult, DatasetEdit, DatasetListItem, DefinitionEdit, FORMULA_LABELS, FormulaCatalog, FormulaDetail, FormulaEdit, FormulaListItem, FormulaProblem,
  MODES, OPS, OP_LABELS, ParameterDto, byCode, PreviewRequest, PreviewResult, SOURCES, StepEdit, UNITS, diffFields, emptyStep,
} from './kpi-formulas.models';


export const STYLES = `
  table.tg { width: 100%; border-collapse: collapse; font-size: 13px; }
  table.tg td, table.tg th { padding: 8px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; }
  table.tg th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; }
  table.tg tr.link { cursor: pointer; }
  table.tg tr.link:hover td { background: var(--surface-hover); }
  section.card + section.card { margin-top: 14px; }
  .row { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
  .chk { display: inline-flex; align-items: center; gap: 6px; font-size: 13px; }
  .grid2 { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 10px 14px; margin-bottom: 12px; }
  .grid2 textarea, .grid2 input, .grid2 select { width: 100%; box-sizing: border-box; }
  .wide { grid-column: 1 / -1; }
  .split { display: grid; grid-template-columns: minmax(0, 1.05fr) minmax(0, 1fr); gap: 16px; align-items: start; }
  @media (max-width: 1100px) { .split { grid-template-columns: 1fr; } }
  .card h2 { font-size: 16px; margin: 0 0 12px; display: flex; gap: 8px; align-items: center; }
  .card h2 .faint { font-weight: 500; font-size: 13px; }
  .help { font-size: 12.5px; color: var(--text-2); margin: -4px 0 12px; }
  .range { display: grid; grid-template-columns: 1fr auto; gap: 0 10px; align-items: end; }
  .range .chk { margin-bottom: 18px; }
  .bar { position: sticky; bottom: 0; z-index: 5; display: flex; gap: 8px; flex-wrap: wrap; align-items: center; padding: 10px 12px; margin-top: 14px;
    background: var(--surface-solid); border: 1px solid var(--border); border-radius: 12px; box-shadow: var(--shadow-sm); }
  .bar .sp { flex: 1; }
  .param { display: grid; grid-template-columns: minmax(0, 1fr) 140px auto; gap: 8px; align-items: center; padding: 6px 0; border-bottom: 1px solid var(--border); font-size: 13px; }
  .param input { width: 100%; box-sizing: border-box; }
  .icon { font: inherit; border: 1px solid var(--border); background: var(--surface-solid); border-radius: 8px; width: 30px; height: 30px; cursor: pointer; color: var(--text-2); }
  .icon:hover:not(:disabled) { background: var(--surface-hover); color: var(--text); }
  .icon:disabled { opacity: .35; cursor: default; }
  .diff td { font-family: var(--mono); font-size: 12px; word-break: break-word; }
  .diff .from { color: var(--bad); text-decoration: line-through; }
  .diff .to { color: var(--good); }
  code.k { font-weight: 650; }
  /* Every group is its own table: fixed column widths keep them lined up, whatever a group's rows hold. */
  table.klist { table-layout: fixed; width: 100%; }
  table.klist td { overflow-wrap: anywhere; }
`;

/** On/off rows (a switch with a title and a description), as the definition's 4-week rolling setting. */
export const TOGGLE_STYLES = `
    .toggles { display: flex; flex-direction: column; gap: 8px; margin-top: 4px; }
    .tg-row { display: grid; grid-template-columns: minmax(0, 1fr) auto auto; gap: 14px; align-items: center; padding: 12px 14px; cursor: pointer;
      border: 1px solid var(--border); border-radius: 10px; background: var(--surface-solid); transition: border-color var(--fast), background var(--fast); }
    .tg-row:hover { border-color: var(--border-strong); }
    .tg-row.on { border-color: color-mix(in srgb, var(--accent) 35%, var(--border)); background: color-mix(in srgb, var(--accent) 5%, var(--surface-solid)); }
    .tg-text { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
    .tg-title { font-weight: 650; font-size: 13.5px; color: var(--text); }
    .tg-desc { font-size: 12.5px; color: var(--text-2); line-height: 1.45; }
    .tg-state { font-size: 12px; font-weight: 650; color: var(--text-3); min-width: 22px; text-align: right; }
    .tg-row.on .tg-state { color: var(--accent-strong); }
    .tg-row input.switch { flex: none; box-sizing: border-box; appearance: none; -webkit-appearance: none; width: 38px; height: 22px; min-height: 0; padding: 0; margin: 0; border-radius: 99px; cursor: pointer;
      background: var(--surface-3); border: 1px solid var(--border-strong); position: relative; box-shadow: none; transition: background var(--fast), border-color var(--fast); }
    .tg-row input.switch::after { content: ''; position: absolute; top: 2px; left: 2px; width: 16px; height: 16px; border-radius: 50%; background: #fff;
      box-shadow: 0 1px 2px rgba(0,0,0,.25); transition: transform var(--fast); }
    .tg-row input.switch:checked { background: var(--accent); border-color: var(--accent); }
    .tg-row input.switch:checked::after { transform: translateX(16px); }
    .tg-row input.switch:focus-visible { outline: none; box-shadow: var(--ring); }
    .tg-note { font-size: 12px; margin: 2px 2px 0; }
`;

/** The editors' layout switch (side by side · tabbed), beside the back link. */
const VIEW_SWITCH = `
        <div class="seg viewsw" role="group" aria-label="Page layout">
          <button type="button" [class.on]="view() === 'split'" [attr.aria-pressed]="view() === 'split'" (click)="setView('split')" title="Side by side: the editor and the preview next to each other" aria-label="Side by side">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="4" width="18" height="16" rx="2"/><path d="M12 4v16"/></svg>
          </button>
          <button type="button" [class.on]="view() === 'tabs'" [attr.aria-pressed]="view() === 'tabs'" (click)="setView('tabs')" title="Tabbed: one section at a time, full width" aria-label="Tabbed">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 9V6a2 2 0 0 1 2-2h4l2 3"/><path d="M3 9h18v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/><path d="M11 7h4l1.5 2"/></svg>
          </button>
        </div>
`;
const VIEW_STYLES = `
    .viewsw button { display: inline-grid; place-items: center; padding: 5px 9px; }
    .etabs { display: flex; width: fit-content; max-width: 100%; }
    .etabs button { display: inline-flex; align-items: center; gap: 6px; }
    /* The tab's count: a clear pill on the grey tab bar, in the accent colour on the open tab. */
    .tb { display: inline-grid; place-items: center; min-width: 20px; height: 20px; padding: 0 7px; box-sizing: border-box;
      font-size: 11.5px; font-weight: 700; line-height: 1; font-variant-numeric: tabular-nums; border-radius: 99px;
      background: var(--surface); color: var(--text); border: 1px solid var(--border-strong, var(--border)); }
    .etabs button.active .tb { background: var(--accent-soft); color: var(--accent-strong); border-color: color-mix(in srgb, var(--accent) 35%, transparent); }
    .etabs .tb.bad { background: var(--bad-soft); color: var(--bad); border-color: color-mix(in srgb, var(--bad) 35%, transparent); }
    .etabs .tb.good { background: var(--good-soft); color: var(--good); border-color: color-mix(in srgb, var(--good) 35%, transparent); }
    .etabs .tb.warn { background: var(--warn-soft); color: var(--warn); border-color: color-mix(in srgb, var(--warn) 35%, transparent); }
    .etabs .tb.info { background: var(--accent-soft); color: var(--accent-strong); border-color: color-mix(in srgb, var(--accent) 35%, transparent); }
    .tabbed > div > section.card + section.card, .tabbed > div > section.card + .bar { margin-top: 14px; }
`;

function parityChip(p: { weeks: number; matches: number } | null | undefined): { text: string; kind: string } {
  if (!p) return { text: 'Not checked', kind: '' };
  if (!p.weeks) return { text: 'No weeks', kind: '' };
  return p.matches === p.weeks ? { text: `✓ ${p.matches}/${p.weeks} weeks`, kind: 'good' } : { text: `${p.weeks - p.matches} of ${p.weeks} weeks differ`, kind: 'warn' };
}

// ── KPI list ───────────────────────────────────────────────────────────────────

@Component({
  selector: 'v-kpi-formulas',
  imports: [RouterLink, DatePipe, ...UI, EngineGuide, EngineGuideButton],
  template: `
    <v-page title="KPIs" [purpose]="'How each KPI is calculated, held as editable formulas. ' + (source.live() ? 'The dashboards use these formulas (Engine settings); ' : 'The dashboards use the built-in code (Engine settings); ') + 'the parity check compares the formulas with the built-in code on every stored week.'">
      <ng-container actions>
        <v-engine-guide-btn [(open)]="about" />
        <a class="btn ghost" routerLink="/kpi-engine/groups">KPI groups</a>
        <a class="btn" routerLink="/kpi-engine/kpis/new">New KPI</a>
        <button class="btn primary" type="button" (click)="parity()" [disabled]="busy()">{{ busy() ? 'Checking every week…' : 'Run parity check' }}</button>
      </ng-container>
      <v-engine-guide page="kpis" [(open)]="about" />
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (summary(); as s) { <p class="notice warn" role="status">{{ s.text }}</p> }
      <v-state [loading]="res.isLoading() && !list().length" [error]="res.error()">
        @for (g of groups(); track g.key) {
          <section class="card">
            <h2>{{ g.label }}</h2>
            <table class="tg klist">
              <colgroup><col /><col style="width: 26%" /><col style="width: 110px" /><col style="width: 150px" /><col style="width: 170px" /></colgroup>
              <thead><tr><th>KPI</th><th>Calculation</th><th>Version</th><th>Parity</th><th>Calculated by</th></tr></thead>
              <tbody>
                @for (k of g.items; track k.definition.code) {
                  <tr class="link" (click)="open(k.definition.code)">
                    <td><a [routerLink]="['/kpi-engine/kpis', k.definition.code]" (click)="$event.stopPropagation()"><code class="k">{{ k.definition.code }}</code></a>
                      {{ k.definition.name }}@if (k.definition.custom) { <span class="chip info" title="Created in the KPI Engine: calculated by its formula only">created</span> }</td>
                    <td><span class="faint">{{ k.definition.aggregation }}</span> · {{ k.definition.unit }}
                      @if (k.datasetKey) { <span class="faint"> · </span><code>{{ k.datasetKey }}</code> } @else if (k.mode !== 'rows') { <span class="faint"> · {{ k.mode }}</span> }</td>
                    <td>v{{ k.publishedVersion ?? '—' }}@if (k.hasDraft) { <span class="chip info">draft</span> }</td>
                    <td>@if (k.definition.custom) { <span class="faint" title="A created KPI has no built-in calculation to compare with">—</span> }
                      @else { @let c = chip(k); <span class="chip" [class]="c.kind" [title]="k.parity ? 'Checked ' + (k.parity.checkedAt | date:'d MMM y, HH:mm') : ''">{{ c.text }}</span> }</td>
                    <td class="faint">{{ k.definition.custom && !k.publishedVersion ? 'No value until published' : k.definition.engine === 'code' ? 'Built-in code' : 'KPI Engine formula' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </section>
        }
      </v-state>
    </v-page>`,
  styles: STYLES,
})
export class KpiFormulasPage {
  private api = inject(Api);
  source = inject(EngineSource);
  constructor() { this.source.load(true); }
  private router = inject(Router);
  about = false;
  res = apiResource<FormulaListItem[]>(() => 'kpi/formulas');
  fresh = signal<FormulaListItem[] | null>(null);
  list = computed(() => this.fresh() ?? this.res.value() ?? []);
  private kpiGroups = inject(KpiGroups);
  groups = computed(() => this.kpiGroups.ordered(this.list().map(k => k.definition.group))
    .map(key => ({ key, label: this.kpiGroups.label(key), items: this.list().filter(k => k.definition.group === key) })).filter(g => g.items.length));
  busy = signal(false);
  error = signal<string | null>(null);
  summary = computed(() => {
    const l = this.list().filter(k => k.parity && !k.definition.custom);
    if (!l.length) return null;
    const bad = l.filter(k => k.parity!.matches !== k.parity!.weeks).length;
    // Only a mismatch is worth a notice; each row's chip already shows a match.
    return bad ? { bad, text: `${bad} of ${l.length} KPIs differ from the built-in code on at least one week.` } : null;
  });
  chip = (k: FormulaListItem) => parityChip(k.parity);
  open(code: string): void { void this.router.navigate(['/kpi-engine/kpis', code]); }

  async parity(): Promise<void> {
    this.busy.set(true); this.error.set(null);
    try { this.fresh.set(await firstValueFrom(this.api.post<FormulaListItem[]>('kpi/formulas/parity', {}))); }
    catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
}

// ── Shared by the editors ────────────────────────────────────────────────────────

/** Unsaved edits, the leave prompt, the preview's hospital and week, and the debounced preview call. */
abstract class EditorBase {
  protected api = inject(Api);
  source = inject(EngineSource);
  private readonly sourceRead = (this.source.load(true), true);
  /** What publishing does to the dashboards, for the prompts. */
  protected get dashboards(): string { return this.source.live() ? "The dashboards use the KPI Engine formulas, so every week is recalculated and their figures may change." : "The dashboards use the built-in code, so their figures do not change."; }
  protected ask = inject(Confirm);
  protected hospitals = inject(HospitalStore);
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  hospital = signal<string | null>(null);
  weekId = signal<string | null>(null);
  preview = signal<PreviewResult | null>(null);
  previewing = signal(false);
  /** The page layout, remembered in this browser for both editors: side by side (editor | preview) or one section at a time. */
  view = signal<'split' | 'tabs'>(localStorage.getItem('kpiEngine.view') === 'tabs' ? 'tabs' : 'split');
  setView(v: 'split' | 'tabs'): void { this.view.set(v); localStorage.setItem('kpiEngine.view', v); }
  private timer: ReturnType<typeof setTimeout> | null = null;
  private ticket = 0;

  protected abstract formState(): unknown;
  protected saved = signal<string | null>(null);
  dirty = computed(() => this.saved() !== null && JSON.stringify(this.formState()) !== this.saved());
  protected snapshot(): void { this.saved.set(JSON.stringify(this.formState())); }

  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving?', ok: 'Leave without saving', danger: true,
      message: 'Your changes are not saved yet. Leave and they are lost; stay and press Save draft to keep them.' });
  }

  constructor() {
    const unload = (e: BeforeUnloadEvent) => { if (this.dirty()) e.preventDefault(); };
    window.addEventListener('beforeunload', unload);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', unload));
    effect(() => {
      if (this.hospital()) return;
      const h = this.hospitals.slug() ?? this.hospitals.list.value()?.[0]?.slug ?? null;
      if (h) untracked(() => this.hospital.set(h));
    });
  }

  pickHospital(h: string): void { this.hospital.set(h); this.weekId.set(null); }

  protected schedulePreview(body: PreviewRequest, delay = 450): void {
    if (this.timer) clearTimeout(this.timer);
    const t = ++this.ticket;
    this.timer = setTimeout(async () => {
      this.previewing.set(true);
      try {
        const r = await firstValueFrom(this.api.post<PreviewResult>('kpi/formulas/preview', body));
        if (t === this.ticket) this.preview.set(r);
      } catch (e) {
        if (t === this.ticket) this.error.set(toApiError(e).message);
      } finally { if (t === this.ticket) this.previewing.set(false); }
    }, delay);
  }

  protected async run<T>(fn: () => Promise<T>, done: string | null): Promise<T | null> {
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try { const r = await fn(); if (done) this.notice.set(done); return r; }
    catch (e) { this.error.set(toApiError(e).message); return null; }
    finally { this.busy.set(false); }
  }

  /**
   * Before Restore: it writes the old version into the draft, so a saved draft and any unsaved edits are replaced.
   * Asks once, naming what is lost; true when there is nothing to lose or the user agrees.
   */
  protected async confirmRestore(version: number, draft: number | null): Promise<boolean> {
    const dirty = this.dirty();
    if (draft === null && !dirty) return true;
    const lost = draft !== null && dirty ? `draft v${draft} and your unsaved changes are` : draft !== null ? `draft v${draft} is` : 'your unsaved changes are';
    return this.ask.ask({ title: `Replace ${draft !== null ? `draft v${draft}` : 'your changes'} with version ${version}?`, ok: `Restore version ${version}`, danger: true,
      message: `Restore copies version ${version} into the draft, so the current ${lost} replaced and cannot be recovered. The published version stays as it is.` });
  }

  problemsFor(list: FormulaProblem[] | undefined, where: string): FormulaProblem[] {
    return (list ?? []).filter(p => p.where === where);
  }
}

function paramText(v: unknown): string {
  if (v === null || v === undefined) return '';
  return Array.isArray(v) ? v.join(', ') : String(v);
}
function paramValue(p: ParameterDto, text: string): unknown {
  if (text.trim() === '') return null;
  if (p.type === 'number') { const n = Number(text); return Number.isFinite(n) ? n : text; }
  if (p.type === 'list') return text.split(',').map(s => s.trim()).filter(Boolean);
  return text;
}

// ── KPI editor ─────────────────────────────────────────────────────────────────

@Component({
  selector: 'v-kpi-formula-editor',
  imports: [FormsModule, RouterLink, DatePipe, DecimalPipe, NgTemplateOutlet, ExprInput, FormulaPreview, EngineGuide, EngineGuideButton, ...UI],
  template: `
    @let d = detail();
    <v-page [title]="d ? d.definition.code + ' · ' + d.definition.name : 'KPI formula'"
      [purpose]="d ? kpiGroups.label(d.definition.group) + ' · ' + d.definition.aggregation + ' · ' + d.definition.unit + (d.definition.better !== 'none' ? ' · ' + d.definition.better + ' is better' : '') : null">
      <ng-container actions>
        <v-engine-guide-btn [(open)]="about" />
        <a class="btn ghost" routerLink="/kpi-engine/kpis">← All KPIs</a>
        @if (d) { <a class="btn" routerLink="/kpi-engine/kpis/new" [queryParams]="{ clone: d.definition.code }">Clone</a> }
        ${VIEW_SWITCH}
      </ng-container>
      <v-engine-guide page="kpi" [(open)]="about" />
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }
      <v-state [loading]="res.isLoading() && !d" [error]="res.error()">
        @if (d && f()) {
          @let fx = f()!;
          @if (view() === 'tabs') {
            <nav class="tabs etabs" role="tablist" aria-label="Sections">
              <button type="button" role="tab" [class.active]="tab() === 'calc'" [attr.aria-selected]="tab() === 'calc'" (click)="tab.set('calc')">Calculation
                @if (problems().length) { <span class="tb bad">{{ problems().length }}</span> }</button>
              <button type="button" role="tab" [class.active]="tab() === 'preview'" [attr.aria-selected]="tab() === 'preview'" (click)="tab.set('preview')">Preview
                @if (preview()?.match === true) { <span class="tb good">✓</span> } @else if (preview()?.match === false) { <span class="tb warn">≠</span> }</button>
              <button type="button" role="tab" [class.active]="tab() === 'params'" [attr.aria-selected]="tab() === 'params'" (click)="tab.set('params')">Parameters
                <span class="tb" [class.info]="paramsChanged()">{{ paramsChanged() ? changedCount() + ' trying' : usedParams().length }}</span></button>
              <button type="button" role="tab" [class.active]="tab() === 'def'" [attr.aria-selected]="tab() === 'def'" (click)="tab.set('def')">Definition
                @if (defDirty()) { <span class="tb warn">edited</span> }</button>
              <button type="button" role="tab" [class.active]="tab() === 'history'" [attr.aria-selected]="tab() === 'history'" (click)="tab.set('history')">History
                <span class="tb">{{ d.versions.length }}</span></button>
            </nav>
          }
          <div [class.split]="view() === 'split'" [class.tabbed]="view() === 'tabs'">
            <div>
              @if (shows('calc')) {
              <section class="card">
                <h2>Calculation <span class="faint">· v{{ d.published?.version ?? '—' }} published{{ d.draft ? ', editing draft v' + d.draft.version : '' }}</span></h2>
                <div class="grid2">
                  <label class="field">How it is worked out
                    <select [ngModel]="fx.mode" (ngModelChange)="patch({ mode: $event })">
                      @for (m of MODES; track m.value) { <option [value]="m.value">{{ m.label }}</option> }
                    </select></label>
                  @if (fx.mode === 'rows') {
                    <label class="field">Dataset (the rows)
                      <span class="row"><select style="flex:1" [ngModel]="fx.datasetKey" (ngModelChange)="patch({ datasetKey: $event })">
                        @for (k of catalog()?.datasets ?? []; track k) { <option [value]="k">{{ k }}</option> }
                      </select>
                      @if (fx.datasetKey) { <a class="btn" [routerLink]="['/kpi-engine/datasets', fx.datasetKey]">Open</a> }</span></label>
                  }
                </div>
                <p class="help">{{ modeHelp() }} Aggregation: <strong>{{ d.definition.aggregation }}</strong>
                  ({{ aggHelp(d.definition.aggregation, fx.mode) }})</p>

                @if (fx.mode === 'rows') {
                  <v-expr label="Rows counted" hint="optional: only these rows count (blank = every row)" [value]="fx.filterExpr" (valueChange)="patch({ filterExpr: $event })"
                    kind="row" [dataset]="fx.datasetKey" [catalog]="catalog()" [external]="problemsFor(problems(), 'Rows counted')" multiline />
                  @if (d.definition.aggregation === 'rate') {
                    <v-expr label="Numerator" hint="true for the rows that count as a success" [value]="fx.numeratorExpr" (valueChange)="patch({ numeratorExpr: $event })"
                      kind="row" [dataset]="fx.datasetKey" [catalog]="catalog()" [external]="problemsFor(problems(), 'Numerator')" multiline />
                  } @else if (d.definition.aggregation !== 'count') {
                    <v-expr label="Value of each row" [value]="fx.valueExpr" (valueChange)="patch({ valueExpr: $event })"
                      kind="row" [dataset]="fx.datasetKey" [catalog]="catalog()" [external]="problemsFor(problems(), 'Value')" multiline />
                    <div class="grid2">
                      <div class="range">
                        <v-expr label="Lowest value kept" hint="blank = no limit" [value]="fx.minExpr" (valueChange)="patch({ minExpr: $event })" kind="scalar" [catalog]="catalog()" [external]="problemsFor(problems(), 'Lowest value')" />
                        <label class="chk"><input type="checkbox" [ngModel]="fx.minInclusive" (ngModelChange)="patch({ minInclusive: $event })" /> included</label>
                      </div>
                      <div class="range">
                        <v-expr label="Highest value kept" hint="blank = no limit" [value]="fx.maxExpr" (valueChange)="patch({ maxExpr: $event })" kind="scalar" [catalog]="catalog()" [external]="problemsFor(problems(), 'Highest value')" />
                        <label class="chk"><input type="checkbox" [ngModel]="fx.maxInclusive" (ngModelChange)="patch({ maxInclusive: $event })" /> included</label>
                      </div>
                    </div>
                  }
                } @else if (fx.mode === 'scalar') {
                  @if (d.definition.aggregation === 'rate' || d.definition.aggregation === 'mean') {
                    @let rate = d.definition.aggregation === 'rate';
                    <v-expr [label]="rate ? 'Numerator' : 'Sum'" [value]="fx.numeratorExpr" (valueChange)="patch({ numeratorExpr: $event })"
                      kind="scalar" [catalog]="catalog()" [external]="problemsFor(problems(), rate ? 'Numerator' : 'Sum')" multiline />
                    <v-expr [label]="rate ? 'Denominator' : 'Number of values'" [value]="fx.denominatorExpr" (valueChange)="patch({ denominatorExpr: $event })"
                      kind="scalar" [catalog]="catalog()" [external]="problemsFor(problems(), rate ? 'Denominator' : 'Number of values')" multiline />
                  } @else {
                    @let cnt = d.definition.aggregation === 'count';
                    <v-expr [label]="cnt ? 'Count' : 'Values'" [hint]="cnt ? null : 'a list, e.g. values(cases, minutes(RoomInAt, RoomOutAt))'" [value]="fx.valueExpr"
                      (valueChange)="patch({ valueExpr: $event })" kind="scalar" [catalog]="catalog()" [external]="problemsFor(problems(), cnt ? 'Count' : 'Values')" multiline />
                  }
                }

                <v-expr label="Detail line" hint="text with {expression} or {expression:format}, e.g. {num} of {den} · {value:pct}" [value]="fx.detailTemplate"
                  (valueChange)="patch({ detailTemplate: $event })" kind="template" [dataset]="fx.mode === 'rows' ? fx.datasetKey : null" [catalog]="catalog()"
                  [external]="problemsFor(problems(), 'Detail')" multiline />
                <label class="field">Notes (why the formula is written this way)
                  <textarea rows="2" [ngModel]="fx.notes" (ngModelChange)="patch({ notes: $event || null })"></textarea></label>
              </section>
              }

              @if (shows('params')) {
              <section class="card params">
                <h2>Parameters</h2>
                <p class="help">Thresholds and values the calculation uses. Type a value to try it: the preview uses it at once.
                  Nothing is saved until you press <strong>Save for every KPI</strong>.</p>

                <h3 class="pg">In this formula</h3>
                @if (ownParams().length) {
                  <ng-container *ngTemplateOutlet="paramTable; context: { $implicit: ownParams(), via: false }" />
                } @else { <p class="faint none">This formula's own expressions use no parameters.</p> }

                @if (chainParams().length) {
                  <details class="pg-d" [open]="!ownParams().length || chainChanged()">
                    <summary><h3 class="pg">In the datasets it reads <span class="cnt">{{ chainParams().length }}</span></h3>
                      <span class="faint">{{ chainSets().join(' · ') }}</span></summary>
                    <ng-container *ngTemplateOutlet="paramTable; context: { $implicit: chainParams(), via: true }" />
                  </details>
                }

                @if (paramsChanged()) {
                  <div class="trybar" role="status">
                    <span><strong>{{ changedCount() }} value{{ changedCount() === 1 ? '' : 's' }}</strong> tried in the preview only.</span>
                    <span class="sp"></span>
                    <button class="btn ghost" type="button" (click)="paramDraft.set({})">Undo all</button>
                    <button class="btn primary" type="button" (click)="saveParams()" [disabled]="busy() || paramErrors()">Save for every KPI</button>
                  </div>
                }
              </section>
              }

              <ng-template #paramTable let-list let-via="via">
                <div class="ptable" role="table">
                  <div class="phead" role="row"><span role="columnheader">Parameter</span><span role="columnheader">Value</span><span role="columnheader">Used by</span></div>
                  @for (p of list; track p.key) {
                    @let tried = paramDraft()[p.key] !== undefined;
                    @let err = paramError(p);
                    <div class="pr" role="row" [class.tried]="tried">
                      <div class="pn" role="cell">
                        <div><code>&#64;{{ p.key }}</code></div>
                        <div class="pl">{{ p.label }}</div>
                        @if (p.description) { <div class="faint pd">{{ p.description }}</div> }
                        @if (via) { <div class="faint pd">via @for (k of sourcesOf(p.key); track k) { <a [routerLink]="['/kpi-engine/datasets', k]"><code>{{ k }}</code></a>{{ $last ? '' : ', ' }} }</div> }
                      </div>
                      <div class="pv" role="cell">
                        <div class="inp" [class.bad]="err">
                          <input [attr.aria-label]="p.label" [attr.inputmode]="p.type === 'number' ? 'decimal' : null" [class.list]="p.type === 'list'"
                            [ngModel]="paramDraft()[p.key] ?? paramText(p.value)" (ngModelChange)="setParam(p.key, $event)" />
                          @if (p.unit) { <span class="unit">{{ p.unit }}</span> }
                        </div>
                        @if (err) { <div class="perr">{{ err }}</div> }
                        <div class="pstate">
                          @if (tried) {
                            <span class="chip info">trying</span><span class="faint">saved {{ paramText(p.value) || '—' }}</span>
                            <button class="link" type="button" (click)="setParam(p.key, paramText(p.value))">undo</button>
                          } @else if (paramText(p.value) !== paramText(p.default)) {
                            <span class="chip warn">changed</span><span class="faint">default {{ paramText(p.default) }}</span>
                            <button class="link" type="button" (click)="setParam(p.key, paramText(p.default))">try default</button>
                          } @else { <span class="faint">default</span> }
                          @if (p.type === 'list') { <span class="faint">· separate with commas</span> }
                        </div>
                      </div>
                      <div class="pu" role="cell">
                        @let others = otherKpis(p.usedBy);
                        @if (!others.length) { <span class="faint">only {{ code() }}</span> }
                        @else {
                          <button class="chip used" type="button" [attr.aria-expanded]="openUsed() === p.key" (click)="openUsed.set(openUsed() === p.key ? null : p.key)">
                            {{ others.length }} other KPI{{ others.length === 1 ? '' : 's' }}</button>
                          @if (openUsed() === p.key) {
                            <div class="ulist">@for (c of others; track c) { <a [routerLink]="['/kpi-engine/kpis', c]">{{ c }}</a> }</div>
                          }
                        }
                      </div>
                    </div>
                  }
                </div>
              </ng-template>

              @if (shows('def')) {
              <section class="card">
                <h2>Definition</h2>
                @if (def(); as df) {
                  <div class="grid2">
                    <label class="field wide">Name <input [ngModel]="df.name" (ngModelChange)="patchDef({ name: $event })" /></label>
                    @if (df.group !== undefined) {
                      <label class="field">Group
                        <select [ngModel]="df.group" (ngModelChange)="patchDef({ group: $event })">
                          @for (g of kpiGroups.keys(); track g) { <option [value]="g">{{ kpiGroups.label(g) }}</option> }
                        </select>
                      </label>
                    }
                    <label class="field">Unit <select [ngModel]="df.unit" (ngModelChange)="patchDef({ unit: $event })">@for (u of UNITS; track u) { <option [value]="u">{{ u }}</option> }</select></label>
                    <label class="field">Better <select [ngModel]="df.better" (ngModelChange)="patchDef({ better: $event })">@for (b of BETTERS; track b) { <option [value]="b">{{ b }}</option> }</select></label>
                    <label class="field wide">Method (as the dashboards explain it) <textarea rows="3" [ngModel]="df.method" (ngModelChange)="patchDef({ method: $event })"></textarea></label>
                    <label class="field wide">Source <input [ngModel]="df.sourceText" (ngModelChange)="patchDef({ sourceText: $event })" /></label>
                    <div class="toggles wide">
                      <label class="tg-row" [class.on]="df.rolling">
                        <span class="tg-text">
                          <span class="tg-title">4-week rolling value</span>
                          <span class="tg-desc">Next to the week's figure, also show it combined over the last 4 weeks. Useful for rates with few cases a week, such as cancellations.</span>
                        </span>
                        <span class="tg-state">{{ df.rolling ? 'On' : 'Off' }}</span>
                        <input type="checkbox" role="switch" class="switch" [ngModel]="df.rolling" (ngModelChange)="patchDef({ rolling: $event })" [attr.aria-checked]="df.rolling" />
                      </label>
                      @if (!d.definition.custom) { <p class="tg-note faint">The dashboards use the built-in setting for this, whichever calculation gives the value.</p> }
                    </div>
                  </div>
                  @if (d.definition.custom) {
                    <p class="faint" style="font-size:12.5px">Created in the KPI Engine: the dashboards calculate it with its published formula{{ d.published ? '' : ' (none yet: it has no value until you publish one)' }}, whichever calculation <a routerLink="/kpi-engine/settings">Engine settings</a> chooses for the built-in KPIs.
                      Last changed by {{ d.definition.updatedBy }}, {{ d.definition.updatedAt | date:'d MMM y, HH:mm' }}.</p>
                  } @else {
                  <p class="faint" style="font-size:12.5px">The dashboards calculate it with {{ d.definition.engine === 'code' ? 'the built-in code' : 'this published formula' }} (<a routerLink="/kpi-engine/settings">Engine settings</a>).
                    Last changed by {{ d.definition.updatedBy }}, {{ d.definition.updatedAt | date:'d MMM y, HH:mm' }}.</p>
                  }
                  <div class="row">
                    @if (defDirty()) { <button class="btn primary" type="button" (click)="saveDef()" [disabled]="busy()">Save the definition</button> }
                    @if (d.definition.custom) { <span class="sp"></span><button class="btn danger" type="button" (click)="remove()" [disabled]="busy()">Delete {{ d.definition.code }}</button> }
                  </div>
                }
              </section>
              }

              @if (shows('history')) {
              <section class="card">
                <h2>History</h2>
                <table class="tg">
                  <thead><tr><th>Version</th><th>Status</th><th>By</th><th></th></tr></thead>
                  <tbody>
                    @for (v of d.versions; track v.id) {
                      <tr>
                        <td>v{{ v.version }}@if (v.seeded) { <span class="faint"> · seeded</span> }</td>
                        <td><span class="chip" [class.good]="v.status === 'published'" [class.info]="v.status === 'draft'">{{ v.status }}</span></td>
                        <td class="faint">{{ v.publishedBy ?? v.createdBy }}, {{ (v.publishedAt ?? v.createdAt) | date:'d MMM y, HH:mm' }}</td>
                        <td style="text-align:right; white-space:nowrap">
                          <button class="btn ghost" type="button" (click)="compareWith.set(compareWith() === v.version ? null : v.version)">{{ compareWith() === v.version ? 'Hide' : 'Compare' }}</button>
                          @if (v.status === 'archived') { <button class="btn" type="button" (click)="restore(v.version)" [disabled]="busy()">Restore</button> }
                        </td>
                      </tr>
                      @if (compareWith() === v.version) {
                        <tr><td colspan="4">
                          @let df = diff(v.formula);
                          @if (!df.length) { <span class="faint">Same as the formula above.</span> }
                          @else {
                            <table class="tg diff"><thead><tr><th>Field</th><th>v{{ v.version }}</th><th>Above</th></tr></thead>
                              <tbody>@for (x of df; track x.field) { <tr><td>{{ x.field }}</td><td class="from">{{ x.from }}</td><td class="to">{{ x.to }}</td></tr> }</tbody></table>
                          }
                        </td></tr>
                      }
                    }
                  </tbody>
                </table>
              </section>
              }

              @if (view() === 'tabs' && tab() === 'preview') {
                <ng-container *ngTemplateOutlet="previewCard" />
              }

              <div class="bar">
                @if (dirty()) { <span class="warn">Unsaved changes</span> } @else if (d.draft) { <span class="faint">Draft v{{ d.draft.version }} saved</span> }
                @if (problems().length) { <span class="chip bad">{{ problems().length }} problem{{ problems().length === 1 ? '' : 's' }}</span> }
                <span class="sp"></span>
                @if (d.draft) { <button class="btn ghost" type="button" (click)="discard()" [disabled]="busy()">Discard draft</button> }
                @if (dirty()) { <button class="btn ghost" type="button" (click)="reset()" [disabled]="busy()">Undo changes</button> }
                <button class="btn" type="button" (click)="saveDraft()" [disabled]="busy() || !dirty()">Save draft</button>
                <button class="btn primary" type="button" (click)="publish()" [disabled]="busy() || (!dirty() && !d.draft)">Publish</button>
              </div>
            </div>

            @if (view() === 'split') { <ng-container *ngTemplateOutlet="previewCard" /> }
          </div>

          <ng-template #previewCard>
            <section class="card" aria-label="Preview">
              <h2>Preview</h2>
              <v-formula-preview [showRows]="view() === 'tabs'" [compare]="!d.definition.custom" [result]="preview()" [loading]="previewing()" [hospital]="hospital()" (hospitalChange)="pickHospital($event)" (weekChange)="weekId.set($event)" />
              @if (d.parity; as p) {
                <h3 class="ph">Parity check <span class="faint">({{ p.checkedAt | date:'d MMM y, HH:mm' }})</span></h3>
                <p>@let c = chip(p); <span class="chip" [class]="c.kind">{{ c.text }}</span></p>
                @for (m of p.mismatches.slice(0, 8); track m.weekId) {
                  <div class="faint" style="font-size:12.5px">{{ m.hospital }} · {{ m.week }}: formula {{ m.formula | number:'1.0-4' }} vs dashboards {{ m.coded | number:'1.0-4' }} {{ m.error ?? '' }}</div>
                }
              }
            </section>
          </ng-template>
        }
      </v-state>
    </v-page>`,
  styles: STYLES + `
    .ph { font-size: 13px; text-transform: uppercase; letter-spacing: .05em; color: var(--text-3); margin: 18px 0 8px; }
${VIEW_STYLES}
${TOGGLE_STYLES}
    .btn.danger { color: var(--bad); }
    .row .sp { flex: 1; }
    .params .pg { font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--text-3); margin: 16px 0 6px; display: inline-flex; gap: 8px; align-items: center; }
    .params .pg .cnt { background: var(--surface-3); color: var(--text-2); border-radius: 99px; padding: 1px 8px; font-size: 11px; letter-spacing: 0; }
    .params .none { font-size: 13px; margin: 0 0 4px; }
    .pg-d { margin-top: 6px; border-top: 1px solid var(--border); }
    .pg-d > summary { list-style: none; display: flex; flex-wrap: wrap; gap: 4px 12px; align-items: baseline; padding-top: 2px; }
    .pg-d > summary::-webkit-details-marker { display: none; }
    .pg-d > summary::before { content: '▸'; color: var(--text-3); margin-right: -4px; transition: transform var(--fast); }
    .pg-d[open] > summary::before { transform: rotate(90deg); }
    .pg-d > summary .faint { font-size: 12px; font-family: var(--mono); }
    .ptable { display: grid; grid-template-columns: minmax(0, 1fr) minmax(210px, 34%) 150px; font-size: 13px; }
    .phead, .pr { display: contents; }
    .phead > span { color: var(--text-3); font-weight: 650; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; padding: 6px 8px; border-bottom: 1px solid var(--border); }
    .pr > div { padding: 10px 8px; border-bottom: 1px solid var(--border); min-width: 0; }
    .pr.tried > div { background: color-mix(in srgb, var(--accent) 6%, transparent); }
    .pn code { font-size: 12px; }
    .pl { font-weight: 600; margin-top: 3px; }
    .pd { font-size: 12px; margin-top: 2px; line-height: 1.4; }
    .inp { display: flex; align-items: center; border: 1px solid var(--border-strong); border-radius: var(--radius-sm); background: var(--surface-solid); box-shadow: var(--shadow-sm); }
    .inp:focus-within { border-color: var(--accent); box-shadow: var(--ring); }
    .pr.tried .inp { border-color: var(--accent); }
    .inp.bad { border-color: var(--bad) !important; }
    .inp input { border: 0; box-shadow: none !important; background: transparent; flex: 1; min-width: 0; font-family: var(--mono); font-size: 13px; }
    .inp .unit { padding: 0 10px; color: var(--text-3); font-size: 12px; white-space: nowrap; }
    .perr { color: var(--bad); font-size: 12px; margin-top: 4px; }
    .pstate { display: flex; flex-wrap: wrap; gap: 4px 6px; align-items: center; margin-top: 6px; font-size: 12px; }
    .pstate .chip { font-size: 11px; padding: 1px 7px; }
    button.link { all: unset; cursor: pointer; color: var(--accent-strong); font-size: 12px; text-decoration: underline; text-underline-offset: 2px; }
    button.link:focus-visible { outline: 2px solid var(--focus); }
    button.chip.used { cursor: pointer; font: inherit; font-size: 12px; }
    button.chip.used::before { display: none; }
    button.chip.used[aria-expanded=true] { border-color: var(--accent); color: var(--accent-strong); }
    .ulist { display: flex; flex-wrap: wrap; gap: 4px 8px; margin-top: 8px; font-size: 12px; }
    .trybar { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-top: 14px; padding: 10px 12px; border-radius: 10px;
      background: var(--accent-softer); border: 1px solid color-mix(in srgb, var(--accent) 25%, transparent); font-size: 13px; }
    .trybar .sp { flex: 1; }
    @media (max-width: 640px) {
      .ptable { grid-template-columns: 1fr; }
      .phead { display: none; }
      .pr > div { border-bottom: 0; padding: 4px 8px; }
      .pr > .pu { border-bottom: 1px solid var(--border); padding-bottom: 12px; }
    }`,
})
export class KpiFormulaEditorPage extends EditorBase {
  about = false;
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  readonly kpiGroups = inject(KpiGroups);
  readonly MODES = MODES;
  readonly UNITS = UNITS;
  readonly BETTERS = BETTERS;
  paramText = paramText;
  code = toSignal(this.route.paramMap.pipe(map(p => p.get('code'))), { initialValue: null });
  res = apiResource<FormulaDetail>(() => this.code() ? `kpi/formulas/${this.code()}` : null);
  catalogRes = apiResource<FormulaCatalog>(() => 'kpi/formulas/catalog');
  paramsRes = apiResource<ParameterDto[]>(() => 'kpi/parameters');
  catalog = computed(() => this.catalogRes.value() ?? null);
  detail = signal<FormulaDetail | null>(null);
  f = signal<FormulaEdit | null>(null);
  def = signal<DefinitionEdit | null>(null);
  private defSaved = signal('');
  defDirty = computed(() => !!this.def() && JSON.stringify(this.def()) !== this.defSaved());
  paramDraft = signal<Record<string, string>>({});
  compareWith = signal<number | null>(null);
  tab = signal<'calc' | 'preview' | 'params' | 'def' | 'history'>('calc');
  /** A section shows in the side-by-side view always, in the tabbed view on its own tab. */
  shows(t: 'calc' | 'params' | 'def' | 'history'): boolean { return this.view() === 'split' || this.tab() === t; }
  /** The checks of the formula as it is now: from the preview, else the last load. */
  problems = computed(() => this.preview()?.problems ?? this.detail()?.problems ?? []);

  /** The parameters the formula and the datasets it reads use (the typed expressions count at once, before saving). */
  usedParams = computed(() => {
    const all = this.paramsRes.value() ?? [];
    const keys = new Set([...(this.detail()?.parameters ?? []), ...this.typedParams()]);
    return all.filter(p => keys.has(p.key));
  });
  private typedParams = computed(() => {
    const f = this.f();
    const text = f ? Object.values(f).filter(v => typeof v === 'string').join(' ') : '';
    return new Set([...text.matchAll(/@([A-Za-z_]\w*)/g)].map(m => m[1]));
  });
  sourcesOf(key: string): string[] {
    const src = this.detail()?.parameterSources ?? {};
    return (src[key] ?? Object.entries(src).find(([k]) => k.toLowerCase() === key.toLowerCase())?.[1] ?? []).filter(s => s !== 'formula');
  }
  ownParams = computed(() => this.usedParams().filter(p => this.typedParams().has(p.key)));
  chainParams = computed(() => this.usedParams().filter(p => !this.typedParams().has(p.key)));
  chainSets = computed(() => [...new Set(this.chainParams().flatMap(p => this.sourcesOf(p.key)))]);
  chainChanged = computed(() => this.chainParams().some(p => this.paramDraft()[p.key] !== undefined));
  changedCount = computed(() => Object.keys(this.paramDraft()).length);
  openUsed = signal<string | null>(null);
  otherKpis(list: string[]): string[] { return list.filter(c => c !== this.code()).sort(byCode); }
  paramError(p: ParameterDto): string | null {
    const t = this.paramDraft()[p.key];
    if (t === undefined) return null;
    if (t.trim() === '') return 'Enter a value (or press undo).';
    if (p.type !== 'number') return null;
    const n = Number(t);
    if (!Number.isFinite(n)) return 'Enter a number.';
    if (p.min !== null && n < p.min) return `At least ${p.min}.`;
    if (p.max !== null && n > p.max) return `At most ${p.max}.`;
    return null;
  }
  paramErrors = computed(() => this.usedParams().some(p => this.paramError(p) !== null));
  paramsChanged = computed(() => Object.keys(this.paramDraft()).length > 0);

  protected formState(): unknown { return this.f(); }

  constructor() {
    super();
    // A note from the page that sent us here (New KPI, Clone).
    const sent = this.router.getCurrentNavigation()?.extras.state?.['notice'];
    if (typeof sent === 'string') this.notice.set(sent);
    effect(() => { const d = this.res.value(); if (d) untracked(() => this.load(d)); });
    effect(() => {
      const f = this.f(), code = this.code(), hospital = this.hospital(), weekId = this.weekId(), pd = this.paramDraft();
      if (!f || !code || !hospital) return;
      const all = untracked(() => this.paramsRes.value() ?? []);
      const parameters: Record<string, unknown> = {};
      for (const [k, t] of Object.entries(pd)) { const p = all.find(x => x.key === k); if (p && t.trim() !== '') parameters[k] = paramValue(p, t); }
      untracked(() => this.schedulePreview({ code, formula: f, hospital, weekId, weeks: 8, parameters }));
    });
  }

  private load(d: FormulaDetail): void {
    this.detail.set(d);
    const v = d.draft ?? d.published;
    this.f.set(v ? { ...v.formula } : { mode: 'rows', datasetKey: null, filterExpr: null, numeratorExpr: null, denominatorExpr: null, valueExpr: null,
      minExpr: null, minInclusive: true, maxExpr: null, maxInclusive: true, detailTemplate: null, notes: null });
    this.snapshot();
    const { name, unit, better, method, sourceText, rolling, group } = d.definition;
    this.def.set(d.definition.custom ? { name, unit, better, method, sourceText, rolling, group } : { name, unit, better, method, sourceText, rolling });
    this.defSaved.set(JSON.stringify(this.def()));
  }

  patch(p: Partial<FormulaEdit>): void { this.f.update(f => f ? { ...f, ...p } : f); }
  patchDef(p: Partial<DefinitionEdit>): void { this.def.update(d => d ? { ...d, ...p } : d); }
  setParam(key: string, text: string): void {
    const p = this.usedParams().find(x => x.key === key);
    this.paramDraft.update(d => {
      const next = { ...d };
      if (p && text === paramText(p.value)) delete next[key]; else next[key] = text;
      return next;
    });
  }
  modeHelp(): string { return MODES.find(m => m.value === this.f()?.mode)?.help ?? ''; }
  aggHelp(agg: string, mode: string): string {
    if (mode === 'not-measured') return 'no value';
    switch (agg) {
      case 'rate': return mode === 'rows' ? 'numerator rows ÷ rows counted' : 'numerator ÷ denominator';
      case 'mean': return mode === 'rows' ? 'average of the values in range' : 'sum ÷ number of values';
      case 'median': return 'middle of the values in range';
      default: return 'number of rows counted';
    }
  }
  chip = parityChip;
  diff(other: FormulaEdit) { return diffFields(other, this.f()!, FORMULA_LABELS); }

  reset(): void { const d = this.detail(); if (d) this.load(d); }

  private reload(d: FormulaDetail | null): void { if (d) { this.load(d); this.preview.update(p => p); } }

  async saveDraft(): Promise<boolean> {
    const d = await this.run(() => firstValueFrom(this.api.put<FormulaDetail>(`kpi/formulas/${this.code()}/draft`, this.f())), 'Draft saved. The dashboards are unchanged.');
    this.reload(d);
    return !!d;
  }

  async publish(): Promise<void> {
    if (this.dirty() && !await this.saveDraft()) return;
    const d = this.detail()!;
    const custom = d.definition.custom;
    if (!await this.ask.ask({ title: `Publish ${d.definition.code} v${d.draft?.version}?`, ok: 'Publish',
      message: `The draft becomes the current version of this formula and the earlier version moves to History. `
        + (custom ? 'This KPI is calculated by its formula, so every week is recalculated and the dashboards show its new figures.' : this.dashboards) })) return;
    this.reload(await this.run(() => firstValueFrom(this.api.post<FormulaDetail>(`kpi/formulas/${this.code()}/publish`, {})),
      custom || this.source.live() ? 'Published. The dashboards were recalculated with it.' : 'Published. Run the parity check on the KPI list to compare it on every week.'));
  }

  /** Delete a KPI created in the KPI Engine (built-in KPIs cannot be). */
  async remove(): Promise<void> {
    const d = this.detail();
    if (!d?.definition.custom) return;
    if (!await this.ask.ask({ title: `Delete ${d.definition.code}?`, ok: `Delete ${d.definition.code}`, danger: true, typeToConfirm: d.definition.code,
      message: `${d.definition.name}: its formula and every version of it, its baselines and targets and its tiles on the dashboards are removed, and every week is recalculated without it. This cannot be undone.` })) return;
    const ok = await this.run(() => firstValueFrom(this.api.delete(`kpi/formulas/${d.definition.code}`)).then(() => true), null);
    if (ok) { this.snapshot(); this.defSaved.set(JSON.stringify(this.def())); void this.router.navigate(['/kpi-engine/kpis']); }
  }

  async discard(): Promise<void> {
    if (!await this.ask.ask({ title: 'Discard the draft?', ok: 'Discard draft', danger: true, message: 'The draft and any unsaved changes are removed; the published version stays.' })) return;
    this.reload(await this.run(() => firstValueFrom(this.api.delete<FormulaDetail>(`kpi/formulas/${this.code()}/draft`)), 'Draft discarded.'));
  }

  async restore(version: number): Promise<void> {
    if (!await this.confirmRestore(version, this.detail()?.draft?.version ?? null)) return;
    this.reload(await this.run(() => firstValueFrom(this.api.post<FormulaDetail>(`kpi/formulas/${this.code()}/restore/${version}`, {})),
      `Version ${version} copied into the draft. Publish it to make it current.`));
    this.compareWith.set(null);
  }

  async saveDef(): Promise<void> {
    const d = await this.run(() => firstValueFrom(this.api.put<FormulaDetail>(`kpi/formulas/${this.code()}/definition`, this.def())), 'Definition saved.');
    if (d) { this.detail.set(d); this.defSaved.set(JSON.stringify(this.def())); }
  }

  async saveParams(): Promise<void> {
    const all = this.paramsRes.value() ?? [];
    const body: Record<string, unknown> = {};
    for (const [k, t] of Object.entries(this.paramDraft())) { const p = all.find(x => x.key === k); if (p) body[k] = paramValue(p, t); }
    const names = Object.keys(body).map(k => '@' + k).join(', ');
    if (!await this.ask.ask({ title: 'Save the parameters?', ok: 'Save', message: `${names} change for every formula that uses them. ${this.dashboards}` })) return;
    const r = await this.run(() => firstValueFrom(this.api.put<ParameterDto[]>('kpi/parameters', body)), 'Parameters saved.');
    if (r) { this.paramsRes.set(r); this.paramDraft.set({}); }
  }
}

// ── Datasets ─────────────────────────────────────────────────────────────────────

@Component({
  selector: 'v-kpi-datasets',
  imports: [RouterLink, ...UI, EngineGuide, EngineGuideButton],
  template: `
    <v-page title="Datasets" purpose="The named row sets the formulas count: a source file and the steps that filter, sort, de-duplicate and match its rows.">
      <ng-container actions><v-engine-guide-btn [(open)]="about" /></ng-container>
      <v-engine-guide page="datasets" [(open)]="about" />
      <v-state [loading]="res.isLoading()" [error]="res.error()">
        <section class="card">
          <table class="tg">
            <thead><tr><th>Dataset</th><th>From</th><th>Steps</th><th>Version</th><th>Used by</th></tr></thead>
            <tbody>
              @for (d of res.value() ?? []; track d.key) {
                <tr>
                  <td><a [routerLink]="['/kpi-engine/datasets', d.key]"><code class="k">{{ d.key }}</code></a> {{ d.name }}
                    @if (d.description) { <div class="faint" style="font-size:12.5px">{{ d.description }}</div> }</td>
                  <td><code>{{ d.baseKey }}</code></td>
                  <td>{{ d.steps }}</td>
                  <td>v{{ d.publishedVersion ?? '—' }}@if (d.hasDraft) { <span class="chip info">draft</span> }</td>
                  <td>@for (c of sorted(d.usedBy); track c) { <a [routerLink]="['/kpi-engine/kpis', c]">{{ c }}</a>{{ $last ? '' : ', ' }} } @empty { <span class="faint">—</span> }</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      </v-state>
    </v-page>`,
  styles: STYLES,
})
export class KpiDatasetsPage {
  sorted = (l: string[]) => [...l].sort(byCode);
  about = false;
  res = apiResource<DatasetListItem[]>(() => 'kpi/datasets');
}

@Component({
  selector: 'v-kpi-dataset-editor',
  imports: [FormsModule, RouterLink, DatePipe, DecimalPipe, NgTemplateOutlet, ExprInput, FormulaPreview, EngineGuide, EngineGuideButton, ...UI],
  template: `
    @let d = detail();
    <v-page [title]="'Dataset · ' + (key() ?? '')" [purpose]="form()?.name ?? null">
      <ng-container actions>
        <v-engine-guide-btn [(open)]="about" />
        <a class="btn ghost" routerLink="/kpi-engine/datasets">← All datasets</a>
        ${VIEW_SWITCH}
      </ng-container>
      <v-engine-guide page="dataset" [(open)]="about" />
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }
      <v-state [loading]="res.isLoading() && !d" [error]="res.error()">
        @if (d && form(); as fm) {
          @if (view() === 'tabs') {
            <nav class="tabs etabs" role="tablist" aria-label="Sections">
              <button type="button" role="tab" [class.active]="tab() === 'dataset'" [attr.aria-selected]="tab() === 'dataset'" (click)="tab.set('dataset')">Dataset</button>
              <button type="button" role="tab" [class.active]="tab() === 'steps'" [attr.aria-selected]="tab() === 'steps'" (click)="tab.set('steps')">Steps
                <span class="tb">{{ fm.steps.length }}</span>@if (problems().length) { <span class="tb bad">{{ problems().length }}</span> }</button>
              <button type="button" role="tab" [class.active]="tab() === 'preview'" [attr.aria-selected]="tab() === 'preview'" (click)="tab.set('preview')">Preview
                @if (preview(); as pv) { <span class="tb">{{ pv.rowCount | number }} rows</span> }</button>
              <button type="button" role="tab" [class.active]="tab() === 'history'" [attr.aria-selected]="tab() === 'history'" (click)="tab.set('history')">History
                <span class="tb">{{ d.versions.length }}</span></button>
            </nav>
          }
          <div [class.split]="view() === 'split'" [class.tabbed]="view() === 'tabs'">
            <div>
              @if (shows('dataset')) {
              <section class="card">
                <h2>Dataset <span class="faint">· v{{ d.published?.version ?? '—' }} published{{ d.draft ? ', editing draft v' + d.draft.version : '' }}</span></h2>
                <div class="grid2">
                  <label class="field">Name <input [ngModel]="fm.name" (ngModelChange)="patch({ name: $event })" /></label>
                  <label class="field">Starts from
                    <select [ngModel]="fm.baseKey" (ngModelChange)="patch({ baseKey: $event })">
                      <optgroup label="Source files">@for (s of SOURCES; track s) { <option [value]="s">{{ s }}</option> }</optgroup>
                      <optgroup label="Datasets">@for (s of otherDatasets(); track s) { <option [value]="s">{{ s }}</option> }</optgroup>
                    </select></label>
                  <label class="field wide">Description <textarea rows="2" [ngModel]="fm.description" (ngModelChange)="patch({ description: $event || null })"></textarea></label>
                </div>
                <p class="help">Used by
                  @for (c of sorted(d.usedBy); track c) { <a [routerLink]="['/kpi-engine/kpis', c]">{{ c }}</a>{{ $last ? '' : ', ' }} } @empty { no KPI directly }
                  @if (d.usedByDatasets.length) { · and the datasets @for (k of d.usedByDatasets; track k) { <a [routerLink]="['/kpi-engine/datasets', k]">{{ k }}</a>{{ $last ? '' : ', ' }} } }
                </p>
              </section>
              }

              @if (shows('steps')) {
              <section class="card">
                <h2>Steps <span class="faint">· applied in order, top to bottom</span></h2>
                <ol class="steps">
                  @for (s of fm.steps; track $index; let i = $index) {
                    <li class="step">
                      <div class="sh">
                        <span class="n">{{ i + 1 }}</span>
                        <select aria-label="What the step does" [ngModel]="s.op" (ngModelChange)="patchStep(i, { op: $event })">
                          @for (o of OPS; track o) { <option [value]="o">{{ OP_LABELS[o] }}</option> }
                        </select>
                        @if (funnelStep(i); as fs) { <span class="faint cnt">{{ fs.in }} → <strong>{{ fs.out }}</strong> rows</span> }
                        <span class="sp"></span>
                        <button class="icon" type="button" title="Move up" aria-label="Move up" (click)="move(i, -1)" [disabled]="i === 0">↑</button>
                        <button class="icon" type="button" title="Move down" aria-label="Move down" (click)="move(i, 1)" [disabled]="i === fm.steps.length - 1">↓</button>
                        <button class="icon" type="button" title="Remove" aria-label="Remove the step" (click)="remove(i)">✕</button>
                      </div>
                      <p class="help">{{ catalog()?.ops?.[s.op] }}</p>
                      @switch (s.op) {
                        @case ('filter') { <v-expr label="Keep the rows where" [value]="s.expr" (valueChange)="patchStep(i, { expr: $event })" kind="row" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" /> }
                        @case ('order') { <v-expr label="Sort by" hint="e.g. SourceWeek desc, RowNo" [value]="s.orderExpr" (valueChange)="patchStep(i, { orderExpr: $event })" kind="order" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" /> }
                        @case ('dedupe') { <v-expr label="One row per" [value]="s.keyExpr" (valueChange)="patchStep(i, { keyExpr: $event })" kind="row" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" /> }
                        @case ('derive') {
                          <div class="grid2"><label class="field">Field name <input class="mono" [ngModel]="s.alias" (ngModelChange)="patchStep(i, { alias: $event || null })" /></label></div>
                          <v-expr label="Value" [value]="s.expr" (valueChange)="patchStep(i, { expr: $event })" kind="row" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" multiline />
                        }
                        @case ('lookup') {
                          <div class="grid2">
                            <label class="field">Field name for the row found <input class="mono" [ngModel]="s.alias" (ngModelChange)="patchStep(i, { alias: $event || null })" /></label>
                            <label class="field">Look in
                              <select [ngModel]="s.refDataset" (ngModelChange)="patchStep(i, { refDataset: $event })">@for (k of allKeys(); track k) { <option [value]="k">{{ k }}</option> }</select></label>
                          </div>
                          <v-expr label="This row's key" [value]="s.keyExpr" (valueChange)="patchStep(i, { keyExpr: $event })" kind="row" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" />
                          <v-expr label="Equals this key of the row looked up" [value]="s.refKeyExpr" (valueChange)="patchStep(i, { refKeyExpr: $event })" kind="row" [dataset]="s.refDataset" [datasets]="drafts()" [catalog]="catalog()" />
                        }
                        @case ('sequence') {
                          <v-expr label="Groups" hint="e.g. norm(Room) + '|' + text(Date)" [value]="s.keyExpr" (valueChange)="patchStep(i, { keyExpr: $event })" kind="row" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" />
                          <v-expr label="Order within a group" [value]="s.orderExpr" (valueChange)="patchStep(i, { orderExpr: $event })" kind="order" [dataset]="key()" [datasets]="drafts()" [catalog]="catalog()" />
                        }
                        @case ('fallback') {
                          <v-expr label="When" hint="e.g. count(ssi_week) = 0" [value]="s.expr" (valueChange)="patchStep(i, { expr: $event })" kind="scalar" [datasets]="drafts()" [catalog]="catalog()" />
                          <div class="grid2"><label class="field">Use the rows of
                            <select [ngModel]="s.refDataset" (ngModelChange)="patchStep(i, { refDataset: $event })">@for (k of allKeys(); track k) { <option [value]="k">{{ k }}</option> }</select></label></div>
                        }
                      }
                      @for (p of stepProblems(i); track $index) { <div class="xerr">{{ p.message }}</div> }
                      <input class="note" placeholder="Note (optional): why this step is here" [ngModel]="s.notes" (ngModelChange)="patchStep(i, { notes: $event || null })" />
                    </li>
                  }
                </ol>
                <div class="row">
                  <select aria-label="New step" [(ngModel)]="newOp">@for (o of OPS; track o) { <option [value]="o">{{ OP_LABELS[o] }}</option> }</select>
                  <button class="btn" type="button" (click)="add()">Add step</button>
                </div>
              </section>
              }

              @if (shows('history')) {
              <section class="card">
                <h2>History</h2>
                <table class="tg">
                  <tbody>
                    @for (v of d.versions; track v.id) {
                      <tr>
                        <td>v{{ v.version }}@if (v.seeded) { <span class="faint"> · seeded</span> }</td>
                        <td><span class="chip" [class.good]="v.status === 'published'" [class.info]="v.status === 'draft'">{{ v.status }}</span></td>
                        <td class="faint">{{ v.dataset.steps.length }} steps · {{ v.publishedBy ?? v.createdBy }}, {{ (v.publishedAt ?? v.createdAt) | date:'d MMM y, HH:mm' }}</td>
                        <td style="text-align:right">@if (v.status === 'archived') { <button class="btn" type="button" (click)="restore(v.version)" [disabled]="busy()">Restore</button> }</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </section>
              }

              @if (view() === 'tabs' && tab() === 'preview') {
                <ng-container *ngTemplateOutlet="previewCard" />
              }

              <div class="bar">
                @if (dirty()) { <span class="warn">Unsaved changes</span> } @else if (d.draft) { <span class="faint">Draft v{{ d.draft.version }} saved</span> }
                @if (problems().length) { <span class="chip bad">{{ problems().length }} problem{{ problems().length === 1 ? '' : 's' }}</span> }
                <span class="sp"></span>
                @if (d.draft) { <button class="btn ghost" type="button" (click)="discard()" [disabled]="busy()">Discard draft</button> }
                @if (dirty()) { <button class="btn ghost" type="button" (click)="reset()" [disabled]="busy()">Undo changes</button> }
                <button class="btn" type="button" (click)="saveDraft()" [disabled]="busy() || !dirty()">Save draft</button>
                <button class="btn primary" type="button" (click)="publish()" [disabled]="busy() || (!dirty() && !d.draft)">Publish</button>
              </div>
            </div>

            @if (view() === 'split') { <ng-container *ngTemplateOutlet="previewCard" /> }
          </div>

          <ng-template #previewCard>
            <section class="card" aria-label="Preview">
              <h2>Preview</h2>
              <v-formula-preview datasetOnly [result]="preview()" [loading]="previewing()" [hospital]="hospital()" (hospitalChange)="pickHospital($event)" (weekChange)="weekId.set($event)" />
            </section>
          </ng-template>
        }
      </v-state>
    </v-page>`,
  styles: STYLES + `
    .steps { list-style: none; margin: 0 0 12px; padding: 0; }
    .step { border: 1px solid var(--border); border-radius: 10px; padding: 10px 12px; margin-bottom: 10px; background: var(--surface-2); }
    .sh { display: flex; gap: 8px; align-items: center; margin-bottom: 6px; }
    .sh .n { width: 22px; height: 22px; border-radius: 50%; background: var(--accent-soft); color: var(--accent-strong); display: inline-grid; place-items: center; font-size: 12px; font-weight: 700; }
    .sh .sp { flex: 1; }
    .cnt { font-size: 12.5px; }
    .note { width: 100%; box-sizing: border-box; font-size: 12.5px; min-height: 30px; }
    .xerr { color: var(--bad); font-size: 12.5px; margin: -6px 0 8px; }
${VIEW_STYLES}`,
})
export class KpiDatasetEditorPage extends EditorBase {
  about = false;
  sorted = (l: string[]) => [...l].sort(byCode);
  private route = inject(ActivatedRoute);
  readonly SOURCES = SOURCES;
  readonly OPS = OPS;
  readonly OP_LABELS = OP_LABELS;
  key = toSignal(this.route.paramMap.pipe(map(p => p.get('key'))), { initialValue: null });
  res = apiResource<DatasetDetail>(() => this.key() ? `kpi/datasets/${this.key()}` : null);
  catalogRes = apiResource<FormulaCatalog>(() => 'kpi/formulas/catalog');
  catalog = computed(() => this.catalogRes.value() ?? null);
  detail = signal<DatasetDetail | null>(null);
  form = signal<DatasetEdit | null>(null);
  newOp = 'filter';
  tab = signal<'dataset' | 'steps' | 'preview' | 'history'>('steps');
  /** A section shows in the side-by-side view always, in the tabbed view on its own tab. */
  shows(t: 'dataset' | 'steps' | 'history'): boolean { return this.view() === 'split' || this.tab() === t; }
  drafts = computed<Record<string, DatasetEdit> | null>(() => { const k = this.key(), f = this.form(); return k && f ? { [k]: f } : null; });
  otherDatasets = computed(() => (this.catalog()?.datasets ?? []).filter(k => k !== this.key()));
  allKeys = computed(() => [...SOURCES, ...this.otherDatasets()]);
  problems = computed(() => this.preview()?.problems ?? this.detail()?.problems ?? []);

  protected formState(): unknown { return this.form(); }

  constructor() {
    super();
    effect(() => { const d = this.res.value(); if (d) untracked(() => this.load(d)); });
    effect(() => {
      const f = this.form(), key = this.key(), hospital = this.hospital(), weekId = this.weekId();
      if (!f || !key || !hospital) return;
      untracked(() => this.schedulePreview({ datasetKey: key, datasets: { [key]: f }, hospital, weekId, weeks: 1 }));
    });
  }

  private load(d: DatasetDetail): void {
    this.detail.set(d);
    const v = d.draft ?? d.published;
    this.form.set(v ? structuredClone(v.dataset) : { name: d.key, description: null, baseKey: 'admissions', steps: [] });
    this.snapshot();
  }

  /** This dataset's step in the preview's funnel (the last dataset there is this one). */
  funnelStep(i: number) {
    const ds = this.preview()?.funnel.find(x => x.key === this.key());
    return ds?.steps[i] ?? null;
  }
  stepProblems(i: number): FormulaProblem[] {
    return this.problems().filter(p => p.where.startsWith(`Step ${i + 1} (`) || p.where.includes(` · Step ${i + 1} (`));
  }

  patch(p: Partial<DatasetEdit>): void { this.form.update(f => f ? { ...f, ...p } : f); }
  patchStep(i: number, p: Partial<StepEdit>): void {
    this.form.update(f => f ? { ...f, steps: f.steps.map((s, j) => j === i ? { ...s, ...p } : s) } : f);
  }
  move(i: number, by: number): void {
    this.form.update(f => {
      if (!f) return f;
      const steps = [...f.steps], j = i + by;
      if (j < 0 || j >= steps.length) return f;
      [steps[i], steps[j]] = [steps[j], steps[i]];
      return { ...f, steps };
    });
  }
  remove(i: number): void { this.form.update(f => f ? { ...f, steps: f.steps.filter((_, j) => j !== i) } : f); }
  add(): void { this.form.update(f => f ? { ...f, steps: [...f.steps, emptyStep(this.newOp)] } : f); }
  reset(): void { const d = this.detail(); if (d) this.load(d); }

  async saveDraft(): Promise<boolean> {
    const d = await this.run(() => firstValueFrom(this.api.put<DatasetDetail>(`kpi/datasets/${this.key()}/draft`, this.form())), 'Draft saved. The dashboards are unchanged.');
    if (d) this.load(d);
    return !!d;
  }

  async publish(): Promise<void> {
    if (this.dirty() && !await this.saveDraft()) return;
    const d = this.detail()!;
    const used = d.usedBy.length ? `The formulas of ${d.usedBy.join(', ')}` : 'No KPI reads this dataset directly, but datasets built on it';
    if (!await this.ask.ask({ title: `Publish ${d.key} v${d.draft?.version}?`, ok: 'Publish',
      message: `${used} will count the new rows. ${this.dashboards} Run the parity check afterwards.` })) return;
    const r = await this.run(() => firstValueFrom(this.api.post<DatasetDetail>(`kpi/datasets/${this.key()}/publish`, {})), 'Published.');
    if (r) this.load(r);
  }

  async discard(): Promise<void> {
    if (!await this.ask.ask({ title: 'Discard the draft?', ok: 'Discard draft', danger: true, message: 'The draft and any unsaved changes are removed; the published version stays.' })) return;
    const r = await this.run(() => firstValueFrom(this.api.delete<DatasetDetail | null>(`kpi/datasets/${this.key()}/draft`)), 'Draft discarded.');
    if (r) this.load(r); else this.res.reload();
  }

  async restore(version: number): Promise<void> {
    if (!await this.confirmRestore(version, this.detail()?.draft?.version ?? null)) return;
    const r = await this.run(() => firstValueFrom(this.api.post<DatasetDetail>(`kpi/datasets/${this.key()}/restore/${version}`, {})), `Version ${version} copied into the draft.`);
    if (r) this.load(r);
  }
}

// ── Parameters ─────────────────────────────────────────────────────────────────

@Component({
  selector: 'v-kpi-parameters',
  imports: [FormsModule, RouterLink, DatePipe, ...UI, EngineGuide, EngineGuideButton],
  template: `
    <v-page title="Parameters" [purpose]="'The thresholds and lists the formulas use. A change applies to every formula that uses the parameter' + (source.live() ? ', and so to the dashboards.' : '; the dashboards use the built-in code.')">
      <ng-container actions><v-engine-guide-btn [(open)]="about" />
        <button class="btn primary" type="button" (click)="save()" [disabled]="busy() || !dirty()">{{ busy() ? 'Saving…' : 'Save' }}</button></ng-container>
      <v-engine-guide page="parameters" [(open)]="about" />
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }
      <v-state [loading]="res.isLoading() && !rows().length" [error]="res.error()">
        <section class="card">
          <table class="tg">
            <thead><tr><th>Parameter</th><th>Value</th><th>Default</th><th>Used by</th><th></th></tr></thead>
            <tbody>
              @for (p of rows(); track p.key) {
                <tr>
                  <td><code class="k">&#64;{{ p.key }}</code> {{ p.label }}@if (p.unit) { <span class="faint"> ({{ p.unit }})</span> }
                    @if (p.description) { <div class="faint" style="font-size:12.5px">{{ p.description }}</div> }
                    @if (p.edited) { <div class="faint" style="font-size:12px">Changed by {{ p.updatedBy }}, {{ p.updatedAt | date:'d MMM y' }}</div> }</td>
                  <td><input [attr.aria-label]="p.label" [style.width]="p.type === 'list' ? '280px' : '110px'" [ngModel]="text()[p.key]" (ngModelChange)="set(p.key, $event)" />
                    @if (p.type === 'list') { <div class="faint" style="font-size:12px">separate with commas</div> }</td>
                  <td class="faint">{{ paramText(p.default) }}</td>
                  <td>@for (c of sorted(p.usedBy); track c) { <a [routerLink]="['/kpi-engine/kpis', c]">{{ c }}</a>{{ $last ? '' : ', ' }} } @empty { <span class="faint">—</span> }</td>
                  <td>@if (text()[p.key] !== paramText(p.default)) { <button class="btn ghost" type="button" (click)="set(p.key, paramText(p.default))">Reset</button> }</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      </v-state>
    </v-page>`,
  styles: STYLES,
})
export class KpiParametersPage {
  sorted = (l: string[]) => [...l].sort(byCode);
  private api = inject(Api);
  source = inject(EngineSource);
  private ask = inject(Confirm);
  about = false;
  paramText = paramText;
  res = apiResource<ParameterDto[]>(() => 'kpi/parameters');
  rows = signal<ParameterDto[]>([]);
  text = signal<Record<string, string>>({});
  private savedText = signal('');
  dirty = computed(() => JSON.stringify(this.text()) !== this.savedText());
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);

  constructor() {
    this.source.load(true);
    effect(() => { const r = this.res.value(); if (r) untracked(() => this.load(r)); });
    const unload = (e: BeforeUnloadEvent) => { if (this.dirty()) e.preventDefault(); };
    window.addEventListener('beforeunload', unload);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', unload));
  }

  private load(r: ParameterDto[]): void {
    this.rows.set(r);
    this.text.set(Object.fromEntries(r.map(p => [p.key, paramText(p.value)])));
    this.savedText.set(JSON.stringify(this.text()));
  }
  set(key: string, v: string): void { this.text.update(t => ({ ...t, [key]: v })); }

  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving?', ok: 'Leave without saving', danger: true, message: 'Your changes on this page are not saved yet.' });
  }

  async save(): Promise<void> {
    const saved = JSON.parse(this.savedText()) as Record<string, string>;
    const body: Record<string, unknown> = {};
    for (const p of this.rows()) if (this.text()[p.key] !== saved[p.key]) body[p.key] = paramValue(p, this.text()[p.key]);
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try { this.load(await firstValueFrom(this.api.put<ParameterDto[]>('kpi/parameters', body))); this.notice.set(this.source.live() ? 'Saved. The dashboards were recalculated with the new values.' : 'Saved. The dashboards are unchanged; run the parity check to compare.'); }
    catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
}

// ── Engine settings ─────────────────────────────────────────────────────────────

const SOURCE_TEXT: Record<CalculationSource, { title: string; text: string }> = {
  code: { title: 'Built-in code', text: 'The KPIs are calculated by the calculation written into the app.' },
  engine: { title: 'KPI Engine formulas', text: 'The KPIs are calculated by the published formulas, datasets and parameters held in the KPI Engine.' },
};

const KIND_LABELS: Record<string, string> = {
  source: 'Source', formula: 'Formula', dataset: 'Dataset', parameters: 'Parameters', parameter: 'Parameter', definition: 'Definition', import: 'Import', kpi: 'KPI', dashboard: 'Dashboard', group: 'KPI group', page: 'Custom dashboard', trends: 'Trends',
};

/** The KPI Engine's settings: which calculation the dashboards use for the KPI values. Switching recalculates every stored week. */
@Component({
  selector: 'v-kpi-engine-config',
  imports: [RouterLink, DatePipe, ...UI, EngineGuide, EngineGuideButton, Download, Icon],
  template: `
    <v-page title="Engine settings" purpose="Which calculation the dashboards use for the KPI values.">
      <ng-container actions><v-engine-guide-btn [(open)]="about" />
        <button class="btn primary" type="button" (click)="parity()" [disabled]="busy() || checking()">{{ checking() ? 'Checking every week…' : 'Run parity check' }}</button></ng-container>
      <v-engine-guide page="config" [(open)]="about" />
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }
      <v-state [loading]="res.isLoading() && !cfg()" [error]="res.error()">
        @if (cfg(); as c) {
          <section class="card">
            <h2>Calculation source</h2>
            <p class="help">Choose where the KPI figures on every page come from. Switching recalculates every stored week.</p>
            <div class="srcs" role="radiogroup" aria-label="Calculation source">
              @for (k of sources; track k) {
                <button type="button" class="src" role="radio" [class.on]="c.calculationSource === k" [attr.aria-checked]="c.calculationSource === k"
                  [disabled]="busy() || checking()" (click)="choose(k)">
                  <span class="radio" aria-hidden="true"></span>
                  <span class="src-body">
                    <span class="src-title">{{ SOURCE_TEXT[k].title }} @if (c.calculationSource === k) { <span class="chip info">selected</span> }</span>
                    <span class="src-text">{{ SOURCE_TEXT[k].text }}</span>
                    @if (k === 'engine') {
                      <span class="ready">
                        @if (!c.checked) { <span class="chip">parity not checked yet</span> }
                        @else if (c.matching === c.kpis) { <span class="chip good">✓ {{ c.matching }} of {{ c.kpis }} KPIs match on every stored week</span> }
                        @else { <span class="chip warn">{{ c.matching }} of {{ c.kpis }} KPIs match on every stored week</span> }
                        @if (c.lastCheckedAt) { <span class="faint">checked {{ c.lastCheckedAt | date:'d MMM y, HH:mm' }}</span> }
                        <a routerLink="/kpi-engine/kpis" (click)="$event.stopPropagation()">See the KPIs</a>
                      </span>
                    }
                  </span>
                </button>
              }
            </div>
            <p class="faint who">
              @if (c.updatedBy) { Last changed by {{ c.updatedBy }}, {{ c.updatedAt | date:'d MMM y, HH:mm' }}. }
              @else { Not changed yet: built-in code is the starting choice. }
            </p>
          </section>
          <section class="card flagnote" role="note">
            <h2>What it changes</h2>
            <ul>
              <li>The KPI values on the dashboards, the group overview, trends and the Excel export, with their targets, status and 4-week rolling values.</li>
              <li>With <b>KPI Engine formulas</b>, publishing a formula or dataset, or saving parameters, recalculates every week.</li>
              <li>The tables by clinic, doctor and room, and the data checks, always come from the built-in code.</li>
              <li>Weeks imported from a workbook keep their imported values.</li>
              <li>A formula that fails on a week gives way to the built-in value for that week, and the week's data checks say so.</li>
              <li>The parity check and the previews always compare the formulas with the built-in code.</li>
            </ul>
          </section>

          <section class="card">
            <h2>Export and import setup</h2>
            <p class="help"><b>Export as JSON</b> saves the engine's setup as a file to import into another app (say staging into production) or keep as a backup:
              every KPI's definition and published formula, the published datasets, the parameter values, the KPI groups and the dashboards.
              <b>Export as Excel</b> is the same setup as a workbook to read or review. Drafts and earlier versions are in neither.</p>
            <p class="help"><b>Import JSON</b> takes a file exported here. The file is checked strictly first: an unknown field, a value of the wrong type
              or a missing value is named and nothing changes. Then you see every change it makes before you import it.</p>
            <div class="setup-actions">
              <v-download [url]="API + '/kpi/engine-config/export'" label="Export as JSON" preparing="Preparing the file…" fallbackName="KPI Engine setup.json" />
              <v-download [url]="API + '/kpi/engine-config/export/excel'" label="Export as Excel" preparing="Preparing the workbook…" fallbackName="KPI Engine setup.xlsx" />
              @if (SHOW_IMPORT) {
              <label class="btn" [class.disabled]="busy() || importing()">
                <input type="file" accept=".json,application/json" (change)="pick($event)" [disabled]="busy() || importing()" hidden />
                <v-icon name="upload" [size]="16" /> {{ importing() && !plan() ? 'Checking the file…' : 'Import JSON' }}
              </label>
              }
            </div>
            @if (plan(); as p) {
              <div class="plan" role="region" aria-label="What the import changes">
                <p class="plan-head"><b>{{ p.fileName }}</b>
                  @if (p.exportedBy) { <span class="faint">exported by {{ p.exportedBy }}, {{ p.exportedAt | date:'d MMM y, HH:mm' }}</span> }</p>
                @for (w of p.warnings; track w) { <p class="notice warn">{{ w }}</p> }
                @if (!p.changes.length) { <p class="faint">Nothing to import: this app already has the same setup.</p> }
                @else {
                  <table class="log">
                    <thead><tr><th>Type</th><th>What</th><th>Change</th></tr></thead>
                    <tbody>
                      @for (ch of p.changes; track ch.kind + ch.subject) {
                        <tr><td><span class="chip">{{ KIND_LABELS[ch.kind] ?? ch.kind }}</span></td><td class="mono">{{ ch.subject }}</td><td>{{ ch.summary }}</td></tr>
                      }
                    </tbody>
                  </table>
                  <p class="help">Each formula and dataset is published as a new version; the earlier versions stay in their history and can be restored.
                    @if (c.calculationSource === 'engine') { The KPI Engine is the calculation source, so every stored week is recalculated. }</p>
                }
                <div class="setup-actions">
                  @if (p.changes.length) {
                    <button class="btn primary" type="button" (click)="applyImport()" [disabled]="importing()">
                      {{ importing() ? 'Importing…' : 'Import ' + p.changes.length + (p.changes.length === 1 ? ' change' : ' changes') }}</button>
                  }
                  <button class="btn" type="button" (click)="cancelImport()" [disabled]="importing()">{{ p.changes.length ? 'Cancel' : 'Close' }}</button>
                </div>
              </div>
            }
          </section>

          <section class="card">
            <h2>Change log</h2>
            <p class="help">What changed the KPI values, newest first: the calculation source, published formulas and datasets, parameters, definitions and imports.</p>
            @if (changes.isLoading() && !log().length) { <p class="faint">Loading…</p> }
            @else if (!log().length) { <p class="faint">No changes yet.</p> }
            @else {
              <table class="log">
                <thead><tr><th>When</th><th>Who</th><th>Change</th></tr></thead>
                <tbody>
                  @for (e of shownLog(); track e.id) {
                    <tr>
                      <td class="nowrap">{{ e.at | date:'d MMM y, HH:mm' }}</td>
                      <td>{{ e.by }}</td>
                      <td>@if (e.subject) {
                          @if (e.kind === 'formula' || e.kind === 'definition' || e.kind === 'kpi') { <a class="mono" [routerLink]="['/kpi-engine/kpis', e.subject]">{{ e.subject }}</a>: } @else if (e.kind === 'group') { <a routerLink="/kpi-engine/groups">{{ e.subject || 'Groups' }}</a>: }
                          @else if (e.kind === 'trends') { <a routerLink="/dashboards/trends">Trends</a>: }
                          @else if (e.kind === 'page' && e.subject) { <a class="mono" [routerLink]="['/dashboards', e.subject]">{{ e.subject }}</a>: }
                          @else if (e.kind === 'dataset') { <a class="mono" [routerLink]="['/kpi-engine/datasets', e.subject]">{{ e.subject }}</a>: }
                          @else { <span class="mono">{{ e.subject }}</span>: }
                        }
                        @if (e.kind === 'source' && switched(e.summary); as sw) {
                          Switched the calculation source from <span class="chip">{{ sw.from }}</span> to <span class="chip good">{{ sw.to }}</span>{{ sw.rest }}
                        } @else { {{ e.summary }} }
                        @if (e.details.length) {
                          <details><summary>{{ e.details.length }} {{ e.details.length === 1 ? 'item' : 'items' }}</summary>
                            <ul>@for (d of e.details; track $index) { <li>{{ d }}</li> }</ul></details>
                        }</td>
                    </tr>
                  }
                </tbody>
              </table>
              @if (log().length > LOG_PAGE) {
                <button class="btn ghost" style="margin-top:8px" type="button" (click)="allLog.set(!allLog())">{{ allLog() ? 'Show fewer' : 'Show all ' + log().length }}</button>
              }
            }
          </section>
        }
      </v-state>
    </v-page>`,
  styles: `
    .srcs { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-top: 12px; }
    .src { display: flex; gap: 12px; align-items: flex-start; text-align: left; padding: 14px 16px; border: 1px solid var(--border); border-radius: 12px;
      background: var(--surface); color: inherit; font: inherit; cursor: pointer; }
    .src:hover:not(:disabled) { border-color: var(--accent); }
    .src.on { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); background: linear-gradient(180deg, var(--accent-softer), transparent 90px), var(--surface); }
    .src:disabled { cursor: progress; }
    .radio { flex: none; width: 18px; height: 18px; margin-top: 2px; border-radius: 50%; border: 2px solid var(--border-strong); }
    .src.on .radio { border-color: var(--accent); background: radial-gradient(circle, var(--accent) 0 4px, transparent 5px); }
    .src-body { display: grid; gap: 4px; }
    .src-title { font-weight: 650; color: var(--text); display: flex; align-items: center; gap: 8px; }
    .src-text { font-size: 13px; color: var(--text-2); line-height: 1.5; }
    .ready { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; margin-top: 4px; font-size: 12.5px; }
    .help { color: var(--text-3); margin: 2px 0 0; font-size: 13px; }
    .who { margin: 12px 0 0; font-size: 12.5px; }
    .faint { color: var(--text-3); }
    .card + .card { margin-top: 14px; }
    .flagnote { background: var(--surface-2); }
    .flagnote ul { margin: 6px 0 0; padding-left: 20px; font-size: 13.5px; line-height: 1.55; color: var(--text-2); display: grid; gap: 2px; }
    .setup-actions { display: flex; flex-wrap: wrap; gap: 10px; align-items: flex-start; margin-top: 12px; }
    label.btn { cursor: pointer; }
    label.btn.disabled { opacity: .6; cursor: progress; }
    .plan { margin-top: 14px; padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface-2); }
    .plan-head { margin: 0 0 8px; display: flex; gap: 8px; flex-wrap: wrap; align-items: baseline; }
    table.log { width: 100%; border-collapse: collapse; font-size: 13px; margin-top: 10px; }
    .log td, .log th { padding: 7px 8px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; }
    .log th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; }
    .log details { margin-top: 4px; color: var(--text-2); }
    .log ul { margin: 4px 0 0; padding-left: 18px; }
    .mono { font-family: ui-monospace, monospace; }
    .nowrap { white-space: nowrap; }
    @media (max-width: 900px) { .srcs { grid-template-columns: 1fr; } }`,
})
export class KpiEngineConfigPage {
  private api = inject(Api);
  private ask = inject(Confirm);
  private source = inject(EngineSource);
  readonly SOURCE_TEXT = SOURCE_TEXT;
  readonly KIND_LABELS = KIND_LABELS;
  readonly API = API;
  readonly LOG_PAGE = 15;
  /** Importing a setup file (exported as JSON by GET kpi/engine-config/export). */
  readonly SHOW_IMPORT = true;
  readonly sources: CalculationSource[] = ['code', 'engine'];
  changes = apiResource<EngineChange[]>(() => 'kpi/engine-config/changes', () => ({ take: 200 }));
  log = computed(() => this.changes.value() ?? []);
  allLog = signal(false);
  shownLog = computed(() => this.allLog() ? this.log() : this.log().slice(0, this.LOG_PAGE));
  importing = signal(false);
  plan = signal<EngineImportResult | null>(null);
  private planBody: unknown = null;
  about = false;
  res = apiResource<EngineConfig>(() => 'kpi/engine-config');
  saved = signal<EngineConfig | null>(null);
  cfg = computed(() => this.saved() ?? this.res.value() ?? null);
  busy = signal(false);
  checking = signal(false);

  /** Run the parity check on every stored week, then read the setting again for the new readiness figures. */
  async parity(): Promise<void> {
    this.checking.set(true); this.error.set(null); this.notice.set(null);
    try {
      const list = await firstValueFrom(this.api.post<FormulaListItem[]>('kpi/formulas/parity', {}));
      const c = await firstValueFrom(this.api.get<EngineConfig>('kpi/engine-config'));
      this.saved.set(c);
      this.source.set(c);
      const bad = list.filter(k => k.parity && k.parity.matches !== k.parity.weeks).length;
      this.notice.set(bad ? `Parity checked: ${bad} of ${c.kpis} KPIs differ from the built-in code on at least one week.`
        : `Parity checked: all ${c.matching} KPIs match the built-in code on every stored week.`);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.checking.set(false); }
  }
  error = signal<string | null>(null);
  notice = signal<string | null>(null);

  async choose(k: CalculationSource): Promise<void> {
    const c = this.cfg();
    if (!c || c.calculationSource === k) return;
    const notAll = k === 'engine' && c.matching < c.kpis;
    if (!await this.ask.ask({
      title: `Switch to ${SOURCE_TEXT[k].title}?`, ok: `Switch to ${SOURCE_TEXT[k].title}`, danger: notAll,
      message: (notAll ? `Only ${c.matching} of ${c.kpis} KPIs have matched the built-in code on every stored week, so some figures will change. ` : '')
        + `Every stored week is recalculated, and the dashboards, group overview, trends and Excel export show the KPIs from ${k === 'engine' ? 'the KPI Engine formulas' : 'the built-in code'}. This can take a few seconds.`,
    })) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      this.saved.set(await firstValueFrom(this.api.put<EngineConfig>('kpi/engine-config', { calculationSource: k })));
      this.source.set(this.saved()!);
      this.notice.set(`Saved: ${SOURCE_TEXT[k].title}. Every stored week was recalculated.`);
      this.changes.reload();
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }

  /** Read the chosen setup file and ask the server what importing it would change. */
  async pick(ev: Event): Promise<void> {
    const input = ev.target as HTMLInputElement;
    const f = input.files?.[0];
    input.value = '';
    if (!f) return;
    this.error.set(null); this.notice.set(null); this.plan.set(null);
    let body: unknown;
    try { body = JSON.parse(await f.text()); }
    catch { this.error.set(`${f.name} is not a JSON file: choose a setup file exported from Engine settings.`); return; }
    if (!isSetupFile(body)) { this.error.set(`${f.name} is not a KPI Engine setup file: choose a file exported here with Export as JSON.`); return; }
    this.importing.set(true);
    try {
      this.plan.set(await firstValueFrom(this.api.post<EngineImportResult>(`kpi/engine-config/import?fileName=${encodeURIComponent(f.name)}`, body)));
      this.planBody = body;
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.importing.set(false); }
  }

  async applyImport(): Promise<void> {
    const p = this.plan();
    if (!p || !this.planBody) return;
    this.importing.set(true); this.error.set(null); this.notice.set(null);
    try {
      const r = await firstValueFrom(this.api.post<EngineImportResult>(
        `kpi/engine-config/import?apply=true&fileName=${encodeURIComponent(p.fileName ?? '')}`, this.planBody));
      this.cancelImport();
      const c = await firstValueFrom(this.api.get<EngineConfig>('kpi/engine-config'));
      this.saved.set(c);
      this.source.set(c);
      this.changes.reload();
      this.notice.set(`Imported ${r.changes.length} ${r.changes.length === 1 ? 'change' : 'changes'}${r.recalculated ? '. Every stored week was recalculated' : ''}. Run the parity check to compare the formulas with the built-in code.`);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.importing.set(false); }
  }

  /** A source switch's summary in its parts, so the previous and the new source can be shown as tags. */
  switched(summary: string): { from: string; to: string; rest: string } | null {
    const m = /^Switched the calculation source from (.+?) to (.+?)(;.*)?$/.exec(summary);
    return m ? { from: m[1], to: m[2], rest: m[3] ?? '' } : null;
  }

  cancelImport(): void { this.plan.set(null); this.planBody = null; }
}

/** The quick check before the server's strict one: a JSON object exported by Engine settings, format 1. */
function isSetupFile(x: unknown): x is { app: 'kpi-engine'; format: 1 } {
  return typeof x === 'object' && x !== null && !Array.isArray(x)
    && (x as Record<string, unknown>)['app'] === 'kpi-engine' && (x as Record<string, unknown>)['format'] === 1;
}
