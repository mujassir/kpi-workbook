import { Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { Auth, toApiError } from '../core/auth';
import { formatDec } from '../core/decimal';
import { HospitalStore } from '../core/hospital';
import { KpiGroups } from '../core/kpi-groups';
import { Trends, TrendSeries } from '../core/models';
import { apiResource } from '../core/resource';
import { BarRow, CHARTS, ChartSeries } from '../shared/charts';
import { Confirm } from '../shared/confirm';
import { Icon } from '../shared/icon';
import { betterText, kpiText } from '../shared/kpi';
import { UI } from '../shared/ui';

type Width = 'half' | 'full';
interface TrendsChart { code: string; width: Width; }
interface TrendsTab { title: string; charts: TrendsChart[]; }
interface TrendsLayout { title: string | null; tabs: TrendsTab[]; }
interface TrendsLayoutDto { layout: TrendsLayout | null; updatedBy: string | null; updatedAt: string | null; }
/** A tab while editing: an id to track it by. */
interface EditTab extends TrendsTab { id: number; }
interface Draft { title: string; tabs: EditTab[]; }

const DEFAULT_TITLE = 'Trends';

/**
 * Every week of the hospital, oldest first: the weekly value against the baseline and the target, one chart per KPI, in tabs.
 * Group admins edit the page (Edit page): its title, its tabs (name, order, add, remove) and the charts of each tab (add, remove,
 * order, half or full width), saved for every hospital. With no layout saved, the page has a tab per KPI group.
 */
@Component({
  selector: 'v-trends',
  imports: [FormsModule, Icon, ...CHARTS, ...UI],
  template: `
    <v-page [title]="heading()" [wide]="true" purpose="Every week of the hospital, oldest first: the weekly value against the baseline and the target. Click a point to open that week.">
      <ng-container actions>
        @if (auth.isGroupAdmin() && res.value() && layoutRes.value() !== undefined && !editing()) {
          <button class="btn" type="button" (click)="startEdit()">Edit page</button>
        }
      </ng-container>
      @if (editing()) {
        <section class="card title-edit">
          <label class="field">Page title
            <input [ngModel]="draft()!.title" (ngModelChange)="setTitle($event)" maxlength="80" autocomplete="off" [placeholder]="defaultTitle" />
          </label>
        </section>
      }
      <div class="trend-bar">
        <div class="seg tabs" role="group" aria-label="Tab">
          @for (t of tabs(); track $index; let i = $index) {
            <button type="button" [class.on]="tabIndex() === i" [attr.aria-pressed]="tabIndex() === i" (click)="tab.set(i)">{{ t.title || 'Unnamed tab' }}</button>
          }
          @if (editing()) { <button type="button" class="add-tab" (click)="addTab()" [disabled]="tabs().length >= 12"><v-icon name="plus" [size]="14" /> Add a tab</button> }
        </div>
        <div class="seg" role="group" aria-label="Time range">
          @for (r of ranges; track r.months) { <button type="button" [class.on]="months() === r.months" [attr.aria-pressed]="months() === r.months" (click)="months.set(r.months)">{{ r.label }}</button> }
        </div>
      </div>
      @if (editing() && current(); as t) {
        <div class="tab-edit" role="group" aria-label="This tab">
          <label>Tab name <input [ngModel]="t.title" (ngModelChange)="renameTab($event)" maxlength="60" autocomplete="off" [class.bad]="tabProblem(t)" /></label>
          <button type="button" class="ic" (click)="moveTab(-1)" [disabled]="tabIndex() === 0" aria-label="Move this tab earlier" title="Move earlier">←</button>
          <button type="button" class="ic" (click)="moveTab(1)" [disabled]="tabIndex() === tabs().length - 1" aria-label="Move this tab later" title="Move later">→</button>
          <button type="button" class="ic x" (click)="removeTab()" [disabled]="tabs().length === 1" aria-label="Remove this tab" title="Remove this tab">×</button>
          @if (tabProblem(t); as p) { <span class="bad">{{ p }}</span> }
        </div>
      }
      <v-state [loading]="(res.isLoading() && !res.value()) || (layoutRes.isLoading() && !layoutRes.value())" [error]="res.error() || layoutRes.error()">
        @if (res.value(); as data) {
          @if (!data.weeks.length) { <p class="faint">No week yet.</p> }
          @else if (!weeks(data).length) { <p class="faint">No week in this range.</p> }
          @else {
            <div class="charts" [class.arranging]="editing()">
              @for (c of charts(data); track c.k.code; let i = $index, last = $last) {
                <section class="card chart" [class.full]="c.width === 'full'" [class.over]="editing() && dragFrom() !== null && over() === i" [class.dragging]="dragFrom() === i"
                         [attr.draggable]="editing() ? 'true' : null" (dragstart)="start($event, i)" (dragend)="end()" (dragover)="enter($event, i)" (drop)="drop($event, i)">
                  @if (editing()) {
                    <div class="tools">
                      <span class="grip" aria-hidden="true" title="Drag to move">⠿</span>
                      <span class="sp"></span>
                      <div class="seg sm" role="group" [attr.aria-label]="'Width of ' + c.k.code">
                        <button type="button" [class.on]="c.width === 'half'" [attr.aria-pressed]="c.width === 'half'" (click)="setWidth(i, 'half')">Half</button>
                        <button type="button" [class.on]="c.width === 'full'" [attr.aria-pressed]="c.width === 'full'" (click)="setWidth(i, 'full')">Full</button>
                      </div>
                      <button type="button" class="ic" (click)="moveChart(i, -1)" [disabled]="i === 0" [attr.aria-label]="'Move ' + c.k.code + ' earlier'" title="Move earlier">←</button>
                      <button type="button" class="ic" (click)="moveChart(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + c.k.code + ' later'" title="Move later">→</button>
                      <button type="button" class="ic x" (click)="removeChart(i)" [attr.aria-label]="'Remove ' + c.k.code + ' from this tab'" title="Remove from this tab">×</button>
                    </div>
                  }
                  <h2>{{ c.k.code }} · {{ c.k.name }}</h2>
                  <p class="muted">Baseline {{ kt(c.k.baseline, c.k.unit) }} · target {{ kt(c.k.target, c.k.unit) }} · {{ better(c.k.better) }}</p>
                  <v-line [rows]="rows(data, c.k)" [series]="series(c.k)" [format]="fmt(c.k)" [tickFormat]="fmt(c.k)" />
                </section>
              } @empty {
                @if (!editing()) { <p class="faint">No chart on this tab.</p> }
              }
              @if (editing()) {
                <div class="chart add" (dragover)="enter($event, chartCount())" (drop)="drop($event, chartCount())" [class.over]="dragFrom() !== null && over() === chartCount()">
                  <button type="button" class="plus" (click)="openPicker()" [disabled]="!addable(data).length" aria-haspopup="dialog">
                    <span class="ring"><v-icon name="plus" [size]="30" [stroke]="2.2" /></span>
                    <span>{{ addable(data).length ? 'Add a KPI chart' : 'Every KPI is on this tab' }}</span>
                  </button>
                </div>
              }
            </div>
          }
        }
      </v-state>
      @if (editing()) {
        <div class="arrange-bar" role="region" aria-label="Edit page">
          <span><strong>Editing the Trends page</strong> <span class="faint">for every hospital. Drag a chart onto another's place, or use its arrows. {{ note() }}</span></span>
          <span class="sp"></span>
          @if (error()) { <span class="bad" role="alert">{{ error() }}</span> }
          <button class="btn ghost" type="button" (click)="resetPage()" [disabled]="busy()">Default widgets</button>
          <button class="btn" type="button" (click)="cancel()" [disabled]="busy()">Cancel</button>
          <button class="btn primary" type="button" (click)="save()" [disabled]="busy() || !dirty() || hasProblem()">{{ busy() ? 'Saving…' : 'Save' }}</button>
        </div>
      }
    </v-page>

    <dialog #picker class="picker" aria-label="Add a KPI chart" (close)="pickerOpen.set(false)" (click)="outside($event)">
      @if (pickerOpen() && res.value(); as data) {
        <div class="p-head">
          <h2>Add a KPI chart <span class="faint">to {{ current()?.title }}</span></h2>
          <button type="button" class="ic" (click)="closePicker()" aria-label="Close">×</button>
        </div>
        <input #search type="search" class="p-search" placeholder="Search KPIs by code or name" aria-label="Search KPIs" [value]="query()"
               (input)="query.set($any($event.target).value)" autocomplete="off" spellcheck="false" />
        <div class="p-body">
          @for (g of pickGroups(data); track g.key) {
            <h3>{{ g.label }}</h3>
            @for (k of g.items; track k.code) {
              <button type="button" class="p-item" (click)="addChart(k.code)"><strong>{{ k.code }}</strong> {{ k.name }}</button>
            }
          } @empty { <p class="faint">No KPI matches.</p> }
        </div>
        <div class="p-foot"><button type="button" class="btn" (click)="closePicker()">Cancel</button></div>
      }
    </dialog>
  `,
  styles: `
    .trend-bar { display: flex; justify-content: space-between; align-items: center; gap: 8px 16px; flex-wrap: wrap; margin-bottom: 16px; }
    .seg.tabs { flex-wrap: wrap; }
    .add-tab { display: inline-flex; align-items: center; gap: 4px; color: var(--accent-strong); }
    .title-edit { margin-bottom: 16px; }
    .title-edit .field { display: grid; gap: 6px; font-size: 13px; font-weight: 600; max-width: 560px; }
    .title-edit input { font-size: 16px; }
    .tab-edit { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin: -6px 0 14px; padding: 8px 10px; border: 1px dashed var(--accent); border-radius: 12px; background: var(--accent-soft); font-size: 13px; }
    .tab-edit label { display: flex; align-items: center; gap: 8px; font-weight: 600; color: var(--accent-strong); }
    .tab-edit input { min-width: 220px; }
    input.bad { border-color: var(--bad); }
    .bad { color: var(--bad); }
    .ic { display: inline-grid; place-items: center; width: 28px; height: 28px; padding: 0; border: 1px solid var(--border); border-radius: 8px; background: var(--surface-solid);
      color: var(--text-2); cursor: pointer; font-size: 14px; line-height: 1; flex: none; }
    .ic:hover:not(:disabled) { color: var(--text); border-color: var(--accent); }
    .ic:disabled { opacity: .35; cursor: default; }
    .ic.x:hover:not(:disabled) { color: var(--bad); }
    .charts { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; align-items: start; }
    @media (max-width: 900px) { .charts { grid-template-columns: minmax(0, 1fr); } }
    .chart { min-width: 0; }
    .chart.full { grid-column: 1 / -1; }
    .arranging .chart[draggable="true"] { cursor: grab; outline: 1px dashed var(--border-strong, var(--border)); outline-offset: 2px; }
    .chart.over { outline: 2px solid var(--accent) !important; }
    .chart.dragging { opacity: .45; }
    .tools { display: flex; align-items: center; gap: 6px; margin-bottom: 10px; }
    .tools .sp { flex: 1; }
    .grip { color: var(--text-3); font-size: 16px; }
    .seg.sm button { padding: 4px 10px; font-size: 12px; }
    .chart.add { display: grid; place-items: center; min-height: 200px; border: 1px dashed var(--border-strong, var(--border)); border-radius: 14px; }
    .plus { all: unset; box-sizing: border-box; display: grid; justify-items: center; gap: 8px; padding: 12px; border-radius: 14px; cursor: pointer; color: var(--text-2); font-size: 13.5px; font-weight: 600; }
    .plus .ring { display: grid; place-items: center; width: 64px; height: 64px; border-radius: 50%; border: 2px solid var(--accent); color: var(--accent); background: var(--accent-soft);
      transition: transform var(--fast), background var(--fast), color var(--fast); }
    .plus:hover:not(:disabled) .ring { transform: scale(1.06); background: var(--accent); color: var(--on-accent, #fff); }
    .plus:focus-visible { box-shadow: var(--ring); }
    .plus:disabled { cursor: default; opacity: .5; }
    .arrange-bar { position: sticky; bottom: 0; z-index: 5; display: flex; gap: 8px 10px; flex-wrap: wrap; align-items: center; padding: 10px 12px; margin-top: 16px;
      background: var(--surface-solid); border: 1px solid var(--accent); border-radius: 12px; box-shadow: var(--shadow-sm); font-size: 13px; }
    .arrange-bar .sp { flex: 1; }
    dialog.picker { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg, 16px); background: var(--bg, var(--surface-solid)); color: var(--text);
      box-shadow: var(--shadow-lg); width: min(640px, calc(100vw - 48px)); max-height: min(760px, calc(100vh - 48px)); overflow: hidden; }
    dialog.picker[open] { display: flex; flex-direction: column; }
    dialog.picker::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    .p-head { display: flex; align-items: center; gap: 10px; padding: 16px 20px 8px; background: var(--surface-solid); }
    .p-head h2 { margin: 0; flex: 1; font-size: 18px; }
    .p-head h2 .faint { font-weight: 500; font-size: 14px; }
    .p-search { margin: 0 20px 10px; padding: 10px 12px; border-radius: 10px; font-size: 15px; }
    .p-body { overflow: auto; padding: 4px 20px 14px; display: grid; gap: 6px; border-top: 1px solid var(--border); }
    .p-body h3 { margin: 10px 0 2px; font-size: 12px; font-weight: 650; color: var(--text-2); text-transform: uppercase; letter-spacing: .05em; }
    .p-item { all: unset; box-sizing: border-box; padding: 9px 12px; border: 1px solid var(--border); border-radius: 10px; cursor: pointer; background: var(--surface-solid); font-size: 13.5px; }
    .p-item:hover, .p-item:focus-visible { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent); }
    .p-foot { display: flex; justify-content: flex-end; padding: 12px 20px; border-top: 1px solid var(--border); background: var(--surface-solid); }
  `,
})
export class TrendsPage {
  hospitals = inject(HospitalStore);
  auth = inject(Auth);
  private api = inject(Api);
  private ask = inject(Confirm);
  private kpiGroups = inject(KpiGroups);
  kt = kpiText; better = betterText;
  defaultTitle = DEFAULT_TITLE;
  res = apiResource<Trends>(() => this.hospitals.slug() ? 'kpi/trends' : null, () => ({ hospital: this.hospitals.slug() }));
  layoutRes = apiResource<TrendsLayoutDto>(() => 'kpi/dashboards/trends-layout');

  /** The built-in page: a tab per KPI group, every KPI of the group, half width. */
  private builtIn(t: Trends): TrendsLayout {
    return {
      title: null,
      tabs: this.kpiGroups.ordered(t.kpis.map(k => k.group)).map(g => ({
        title: this.kpiGroups.name(g), charts: t.kpis.filter(k => k.group === g).map(k => ({ code: k.code, width: 'half' as Width })),
      })).filter(x => x.charts.length),
    };
  }
  /** The saved layout, else the built-in one (once the KPIs are known). */
  private saved = computed<TrendsLayout | null>(() => {
    const l = this.layoutRes.value()?.layout;
    if (l) return l;
    const t = this.res.value();
    return t ? this.builtIn(t) : null;
  });

  // ── The page as shown, or as being edited ──
  editing = signal(false);
  draft = signal<Draft | null>(null);
  busy = signal(false);
  error = signal<string | null>(null);
  private nextId = 1;
  tabs = computed<TrendsTab[]>(() => (this.editing() ? this.draft()?.tabs : this.saved()?.tabs) ?? []);
  tab = signal(0);
  tabIndex = computed(() => Math.min(this.tab(), Math.max(0, this.tabs().length - 1)));
  current = computed(() => this.tabs()[this.tabIndex()] ?? null);
  heading = computed(() => {
    const t = (this.editing() ? this.draft()?.title.trim() : this.saved()?.title) || DEFAULT_TITLE;
    const h = this.hospitals.current()?.name;
    return h ? `${h} · ${t}` : t;
  });
  /** The charts of the open tab, with their KPI (a KPI the hospital's trends do not have is left out). */
  charts(t: Trends): { k: TrendSeries; width: Width }[] {
    const by = new Map(t.kpis.map(k => [k.code, k]));
    return (this.current()?.charts ?? []).flatMap(c => { const k = by.get(c.code); return k ? [{ k, width: c.width }] : []; });
  }
  chartCount = computed(() => this.current()?.charts.length ?? 0);
  addable(t: Trends): TrendSeries[] { const on = new Set(this.current()?.charts.map(c => c.code)); return t.kpis.filter(k => !on.has(k.code)); }
  note = computed(() => {
    const d = this.layoutRes.value();
    return d?.updatedBy && d.updatedAt
      ? `Last edited by ${d.updatedBy}, ${new Date(d.updatedAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}.`
      : 'The page shows its default tabs.';
  });

  private toDraft(l: TrendsLayout): Draft {
    return { title: l.title ?? '', tabs: l.tabs.map(x => ({ id: this.nextId++, title: x.title, charts: x.charts.map(c => ({ ...c })) })) };
  }
  private layoutOf(d: Draft): TrendsLayout {
    return { title: d.title.trim() || null, tabs: d.tabs.map(x => ({ title: x.title.trim(), charts: x.charts.map(c => ({ code: c.code, width: c.width })) })) };
  }
  dirty = computed(() => {
    const d = this.draft(), s = this.saved();
    return this.editing() && !!d && !!s && JSON.stringify(this.layoutOf(d)) !== JSON.stringify(this.layoutOf(this.toDraft(s)));
  });
  tabProblem(t: TrendsTab): string | null {
    const n = t.title.trim();
    if (!n) return 'Give the tab a name.';
    if (this.tabs().filter(x => x.title.trim().toLowerCase() === n.toLowerCase()).length > 1) return `Two tabs are called ${n}.`;
    return null;
  }
  hasProblem = computed(() => this.tabs().some(t => this.tabProblem(t)));

  startEdit(): void {
    const s = this.saved();
    if (!s) return;
    this.draft.set(this.toDraft(s));
    this.error.set(null);
    this.editing.set(true);
  }
  async cancel(): Promise<void> {
    if (this.dirty() && !await this.ask.ask({ title: 'Discard the page changes?', ok: 'Discard', danger: true, message: 'The Trends page goes back to how it was saved.' })) return;
    this.editing.set(false); this.draft.set(null); this.error.set(null);
  }
  async save(): Promise<void> {
    const d = this.draft();
    if (!d) return;
    this.busy.set(true); this.error.set(null);
    try {
      await firstValueFrom(this.api.put('kpi/dashboards/trends-layout', this.layoutOf(d)));
      this.layoutRes.reload();
      this.editing.set(false); this.draft.set(null);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
  async resetPage(): Promise<void> {
    if (!await this.ask.ask({ title: 'Back to the default widgets?', ok: 'Use the default widgets', danger: true,
      message: 'The Trends page goes back to a tab per KPI group with every KPI of the group, for every hospital. Any change not saved is lost.' })) return;
    this.busy.set(true); this.error.set(null);
    try {
      await firstValueFrom(this.api.delete('kpi/dashboards/trends-layout'));
      this.layoutRes.reload();
      this.editing.set(false); this.draft.set(null); this.tab.set(0);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving the Trends page?', ok: 'Leave without saving', danger: true, message: 'The changes to the Trends page are not saved yet.' });
  }

  private edit(f: (d: Draft) => Draft): void { this.draft.update(d => (d ? f(d) : d)); }
  setTitle(title: string): void { this.edit(d => ({ ...d, title })); }
  /** Change the open tab. */
  private editTab(f: (t: EditTab) => EditTab): void {
    const i = this.tabIndex();
    this.edit(d => ({ ...d, tabs: d.tabs.map((t, j) => (j === i ? f(t) : t)) }));
  }
  renameTab(title: string): void { this.editTab(t => ({ ...t, title })); }
  addTab(): void {
    this.edit(d => ({ ...d, tabs: [...d.tabs, { id: this.nextId++, title: `Tab ${d.tabs.length + 1}`, charts: [] }] }));
    this.tab.set(this.tabs().length - 1);
  }
  moveTab(by: number): void {
    const i = this.tabIndex();
    this.edit(d => { const out = [...d.tabs]; const [t] = out.splice(i, 1); out.splice(i + by, 0, t); return { ...d, tabs: out }; });
    this.tab.set(i + by);
  }
  async removeTab(): Promise<void> {
    const t = this.current();
    if (!t) return;
    if (t.charts.length && !await this.ask.ask({ title: `Remove the tab ${t.title || ''}?`, ok: 'Remove', danger: true,
      message: `The tab and its ${t.charts.length} chart(s) come off the Trends page (saved with Save).` })) return;
    const i = this.tabIndex();
    this.edit(d => ({ ...d, tabs: d.tabs.filter((_, j) => j !== i) }));
    this.tab.set(Math.max(0, i - 1));
  }
  private setCharts(f: (c: TrendsChart[]) => TrendsChart[]): void { this.editTab(t => ({ ...t, charts: f([...t.charts]) })); }
  setWidth(i: number, width: Width): void { this.setCharts(c => c.map((x, j) => (j === i ? { ...x, width } : x))); }
  moveChart(i: number, by: number): void { this.setCharts(c => { const [x] = c.splice(i, 1); c.splice(i + by, 0, x); return c; }); }
  removeChart(i: number): void { this.setCharts(c => c.filter((_, j) => j !== i)); }
  addChart(code: string): void { this.setCharts(c => [...c, { code, width: 'half' }]); this.closePicker(); }

  dragFrom = signal<number | null>(null);
  over = signal<number | null>(null);
  start(e: DragEvent, i: number): void {
    if (!this.editing()) return;
    this.dragFrom.set(i);
    e.dataTransfer?.setData('text/plain', String(i));
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }
  enter(e: DragEvent, i: number): void {
    if (!this.editing() || this.dragFrom() === null) return;
    e.preventDefault();
    this.over.set(i);
  }
  drop(e: DragEvent, to: number): void {
    const from = this.dragFrom();
    this.end();
    if (!this.editing() || from === null) return;
    e.preventDefault();
    // The dragged chart takes the place of the one it is dropped on (or goes last, dropped on "Add a KPI chart").
    this.setCharts(c => { const [x] = c.splice(from, 1); c.splice(Math.min(to, c.length), 0, x); return c; });
  }
  end(): void { this.dragFrom.set(null); this.over.set(null); }

  private picker = viewChild.required<ElementRef<HTMLDialogElement>>('picker');
  private search = viewChild<ElementRef<HTMLInputElement>>('search');
  pickerOpen = signal(false);
  query = signal('');
  pickGroups(t: Trends): { key: string; label: string; items: TrendSeries[] }[] {
    const words = this.query().toLowerCase().split(/\s+/).filter(Boolean);
    const found = this.addable(t).filter(k => words.every(w => `${k.code} ${k.name}`.toLowerCase().includes(w)));
    return this.kpiGroups.ordered(found.map(k => k.group))
      .map(key => ({ key, label: this.kpiGroups.label(key), items: found.filter(k => k.group === key) }))
      .filter(g => g.items.length);
  }
  openPicker(): void {
    this.query.set(''); this.pickerOpen.set(true);
    this.picker().nativeElement.showModal();
    setTimeout(() => this.search()?.nativeElement.focus());
  }
  closePicker(): void { this.picker().nativeElement.close(); }
  outside(e: MouseEvent): void { if (e.target === this.picker().nativeElement) this.closePicker(); }

  // ── The charts ──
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
