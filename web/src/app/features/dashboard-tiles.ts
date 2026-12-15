import { Component, ElementRef, Injectable, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { KpiGroups } from '../core/kpi-groups';
import { KpiCompare, KpiValue } from '../core/models';
import { apiResource } from '../core/resource';
import { Icon } from '../shared/icon';
import { KpiCard, KpiRange } from '../shared/kpi';

/** The dashboard sections with KPI tiles. "quality" is the Data quality tiles of the Supporting KPIs page. */
export type TileSection = 'overview' | 'opd' | 'er' | 'booking' | 'intraop' | 'supporting' | 'quality';

/** A section's tiles when no layout is saved: what the dashboards showed before layouts could be arranged. */
export function defaultTiles(section: TileSection, kpis: KpiValue[]): string[] {
  const group = (g: string) => kpis.filter(k => k.group === g).map(k => k.code);
  switch (section) {
    case 'overview': return group('A');
    case 'opd': return ['A2', 'A3', 'A4', 'A5', 'A9'];
    case 'er': return ['A8'];
    case 'booking': return ['A6', 'A7', 'D6'];
    case 'intraop': return group('C');
    case 'supporting': return group('D');
    case 'quality': return group('B');
  }
}

export interface DashboardLayout { section: TileSection; codes: string[]; updatedBy: string; updatedAt: string; }

/** The saved tile layouts (one per section, for the whole group): read by every dashboard, written by group admins. */
@Injectable({ providedIn: 'root' })
export class DashboardLayouts {
  private api = inject(Api);
  res = apiResource<DashboardLayout[]>(() => 'kpi/dashboards');
  private saved = computed(() => new Map((this.res.value() ?? []).map(l => [l.section, l])));
  /** The layout saved for a section, or undefined when it shows its default tiles. */
  layout(section: TileSection): DashboardLayout | undefined { return this.saved().get(section); }
  /** The section's tile codes: the saved layout, else the default. */
  codes(section: TileSection, kpis: KpiValue[]): string[] { return this.layout(section)?.codes ?? defaultTiles(section, kpis); }

  /** Save the sections' tiles; a section arranged as its default is reset instead, so it keeps following the default. */
  async save(changes: { section: TileSection; codes: string[]; isDefault: boolean }[]): Promise<void> {
    for (const c of changes) {
      if (c.isDefault) await firstValueFrom(this.api.delete(`kpi/dashboards/${c.section}`));
      else await firstValueFrom(this.api.put<DashboardLayout>(`kpi/dashboards/${c.section}`, { codes: c.codes }));
    }
    this.res.reload();
  }
}

/** A KPI widget being dragged, for grids that share a dragGroup: dropped on another grid of the group, it moves there. */
@Injectable({ providedIn: 'root' })
export class TileDrag {
  drag = signal<{ code: string; group: string; from: KpiTiles } | null>(null);
}

/**
 * A grid of KPI tiles (or range cards). While arranging, each tile can be dragged, moved with its arrows or removed, and any KPI
 * not on the grid can be added at the end.
 */
@Component({
  selector: 'v-kpi-tiles',
  imports: [KpiCard, KpiRange, Icon],
  template: `
    <div class="grid kpis" [class.arranging]="editing()" role="list" [attr.aria-label]="label()">
      @for (k of shown(); track k.code; let i = $index, last = $last) {
        <div class="cell" role="listitem" [class.over]="editing() && dragging() && over() === i" [class.dragging]="dragFrom() === i"
             [attr.draggable]="editing() ? 'true' : null"
             (dragstart)="start($event, i)" (dragend)="end()" (dragover)="enter($event, i)" (drop)="drop($event, i)">
          @if (mode() === 'range') { <v-kpi-range [kpi]="k" [cmp]="cmp()(k.code)" /> } @else { <v-kpi-card [kpi]="k" [cmp]="cmp()(k.code)" /> }
          @if (editing()) {
            <div class="tools">
              <span class="grip" aria-hidden="true" title="Drag to move">⠿</span>
              <span class="pos">{{ i + 1 }}</span>
              <span class="sp"></span>
              <button type="button" class="ic" (click)="move(i, -1)" [disabled]="i === 0" [attr.aria-label]="'Move ' + k.code + ' earlier'" title="Move earlier">←</button>
              <button type="button" class="ic" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + k.code + ' later'" title="Move later">→</button>
              <button type="button" class="ic x" (click)="remove(i)" [attr.aria-label]="'Remove ' + k.code + ' from this page'" title="Remove from this page">×</button>
            </div>
          }
        </div>
      }
      @if (editing()) {
        <div class="cell add" (dragover)="enter($event, shown().length)" (drop)="drop($event, shown().length)" [class.over]="dragging() && over() === shown().length">
          <button type="button" class="plus" (click)="openPicker()" [disabled]="!addable().length" aria-haspopup="dialog">
            <span class="ring"><v-icon name="plus" [size]="34" [stroke]="2.2" /></span>
            <span class="plus-text">{{ addable().length ? 'Add a KPI' : 'Every KPI is on this page' }}</span>
          </button>
          @if (!shown().length) { <p class="faint">No KPI widgets: this part of the page is left out until you add one.</p> }
        </div>
      }
    </div>

    <dialog #picker class="picker" [attr.aria-label]="'Add a KPI to ' + label()" (close)="pickerOpen.set(false)" (click)="outside($event)">
      @if (pickerOpen()) {
        <div class="p-head">
          <div class="p-title">
            <h2>Add a KPI <span class="faint">to {{ label() }}</span></h2>
            <button type="button" class="ic close" (click)="closePicker()" aria-label="Close">×</button>
          </div>
          <input #search type="search" class="p-search" placeholder="Search KPIs by code, name or group" aria-label="Search KPIs"
                 [value]="query()" (input)="query.set($any($event.target).value)" autocomplete="off" spellcheck="false" />
          <p class="p-status" role="status">{{ found().length + ' of ' + addable().length + ' KPIs · click one to add it' }}</p>
        </div>
        <div class="p-body">
          @for (g of foundGroups(); track g.key) {
            <h3 class="p-group">{{ g.label }}</h3>
            <div class="grid kpis p-grid">
              @for (k of g.items; track k.code) {
                <div class="pick">
                  <div class="pick-card" inert>
                    @if (mode() === 'range') { <v-kpi-range [kpi]="k" [cmp]="cmp()(k.code)" /> } @else { <v-kpi-card [kpi]="k" [cmp]="cmp()(k.code)" /> }
                  </div>
                  <button type="button" class="pick-btn" (click)="pick(k)" [attr.aria-label]="'Add ' + k.code + ' · ' + k.name">
                    <span class="pick-badge"><v-icon name="plus" [size]="16" [stroke]="2.4" /> Add to page</span>
                  </button>
                </div>
              }
            </div>
          } @empty {
            <p class="p-empty">{{ addable().length ? 'No KPI matches “' + query().trim() + '”.' : 'Every KPI is on this page.' }}</p>
          }
        </div>
        <div class="p-foot"><button type="button" class="btn" (click)="closePicker()">Cancel</button></div>
      }
    </dialog>
  `,
  styles: `
    .grid.kpis { display: grid; gap: 14px; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); grid-auto-rows: 1fr; align-items: stretch; }
    .cell { position: relative; display: grid; min-width: 0; }
    .cell > * { min-width: 0; }
    .arranging .cell:not(.add) { padding-top: 34px; border: 1px dashed var(--border-strong, var(--border)); border-radius: 14px; background: var(--surface-2); cursor: grab; }
    .arranging .cell.dragging { opacity: .45; }
    .arranging .cell.over { outline: 2px solid var(--accent); outline-offset: 2px; }
    .tools { position: absolute; top: 4px; left: 6px; right: 6px; display: flex; align-items: center; gap: 4px; font-size: 12px; color: var(--text-3); }
    .tools .sp { flex: 1; }
    .grip { font-size: 16px; cursor: grab; padding: 0 2px; }
    .pos { font-weight: 650; font-variant-numeric: tabular-nums; }
    .ic { font: inherit; font-size: 14px; line-height: 1; width: 26px; height: 26px; border-radius: 7px; border: 1px solid var(--border); background: var(--surface-solid); color: var(--text-2); cursor: pointer; }
    .ic:hover:not(:disabled) { color: var(--text); background: var(--surface-hover); }
    .ic:disabled { opacity: .35; cursor: default; }
    .ic.x:hover:not(:disabled) { color: var(--bad); }
    .ic:focus-visible { outline: none; box-shadow: var(--ring); }
    .add { align-content: center; justify-items: center; gap: 8px; padding: 16px; border: 1px dashed var(--border-strong, var(--border)); border-radius: 14px; min-height: 160px; }
    .add p { margin: 0; font-size: 12.5px; text-align: center; }
    .plus { all: unset; box-sizing: border-box; display: grid; justify-items: center; gap: 10px; padding: 12px; border-radius: 14px; cursor: pointer; color: var(--text-2); }
    .plus .ring { display: grid; place-items: center; width: 76px; height: 76px; border-radius: 50%; border: 2px solid var(--accent); color: var(--accent);
      background: var(--accent-soft); transition: transform var(--fast), background var(--fast), color var(--fast); }
    .plus:hover:not(:disabled) .ring { transform: scale(1.06); background: var(--accent); color: var(--on-accent, #fff); }
    .plus:focus-visible { box-shadow: var(--ring); }
    .plus .plus-text { font-size: 13.5px; font-weight: 600; }
    .plus:disabled { cursor: default; opacity: .5; }

    dialog.picker { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg, 16px); background: var(--bg, var(--surface-solid)); color: var(--text);
      box-shadow: var(--shadow-lg); width: min(1240px, calc(100vw - 48px)); height: min(860px, calc(100vh - 48px)); max-width: none; max-height: none; overflow: hidden; }
    dialog.picker[open] { display: flex; flex-direction: column; animation: pop .18s var(--ease); }
    dialog.picker::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    @keyframes pop { from { opacity: 0; transform: translateY(8px) scale(.985); } }
    .p-head { padding: 18px 22px 10px; background: var(--surface-solid); border-bottom: 1px solid var(--border); }
    .p-title { display: flex; align-items: center; gap: 10px; }
    .p-title h2 { margin: 0; font-size: 18px; flex: 1; }
    .p-title h2 .faint { font-weight: 500; font-size: 14px; }
    .ic.close { width: 32px; height: 32px; font-size: 20px; }
    .p-search { width: 100%; box-sizing: border-box; margin-top: 12px; font-size: 16px; padding: 12px 14px; border-radius: 12px; }
    .p-status { margin: 8px 2px 0; font-size: 12.5px; color: var(--text-3); }
    .p-body { flex: 1; overflow: auto; padding: 6px 22px 22px; }
    .p-group { margin: 18px 2px 10px; font-size: 13px; font-weight: 650; color: var(--text-2); text-transform: uppercase; letter-spacing: .05em; }
    .p-empty { margin: 40px 0; text-align: center; color: var(--text-3); }
    .p-foot { display: flex; justify-content: flex-end; padding: 12px 22px; background: var(--surface-solid); border-top: 1px solid var(--border); }
    .pick { position: relative; display: grid; min-width: 0; }
    .pick-card { display: grid; min-width: 0; }
    .pick-btn { all: unset; position: absolute; inset: 0; border-radius: 14px; cursor: pointer; display: grid; place-items: center; padding: 10px;
      transition: box-shadow var(--fast), background var(--fast); }
    .pick-btn:hover, .pick-btn:focus-visible { box-shadow: 0 0 0 2px var(--accent); background: color-mix(in srgb, var(--surface-solid) 55%, transparent); }
    .pick-badge { display: inline-flex; align-items: center; gap: 6px; padding: 9px 18px; border-radius: 999px; font-size: 14px; font-weight: 650; box-shadow: var(--shadow-lg);
      background: var(--accent); color: var(--on-accent, #fff); opacity: 0; transform: scale(.94); transition: opacity var(--fast), transform var(--fast); }
    .pick-btn:hover .pick-badge, .pick-btn:focus-visible .pick-badge { opacity: 1; transform: none; }
  `,
})
export class KpiTiles {
  /** Every KPI of the week (the result's), to show and to add from. */
  kpis = input.required<KpiValue[]>();
  /** The tiles, in order. */
  codes = input.required<string[]>();
  cmp = input.required<(code: string) => KpiCompare | null>();
  mode = input<'tiles' | 'range'>('tiles');
  editing = input(false);
  label = input('KPIs');
  /** Grids with the same group (the sections of one page) take each other's widgets by drag and drop. */
  dragGroup = input<string | null>(null);
  /** KPIs already elsewhere on the page: not offered in Add a KPI. */
  taken = input<string[]>([]);
  codesChange = output<string[]>();
  private tileDrag = inject(TileDrag);

  private byCode = computed(() => new Map(this.kpis().map(k => [k.code, k])));
  /** The tiles to show: a code the week does not have (a KPI since deleted) is left out. */
  shown = computed(() => this.codes().map(c => this.byCode().get(c)).filter((k): k is KpiValue => !!k));
  addable = computed(() => { const on = new Set([...this.codes(), ...this.taken()]); return this.kpis().filter(k => !on.has(k.code)); });
  private kpiGroups = inject(KpiGroups);

  dragFrom = signal<number | null>(null);
  over = signal<number | null>(null);
  /** A widget is being dragged: from this grid, or from another of its group. */
  dragging = computed(() => this.dragFrom() !== null || this.remote() !== null);
  private remote = computed(() => { const d = this.tileDrag.drag(); return d && d.from !== this && d.group === this.dragGroup() ? d : null; });
  /** Take a widget off this grid (it was dropped on another grid of the group). */
  removeCode(code: string): void { this.emit(this.shown().filter(k => k.code !== code)); }

  private emit(list: KpiValue[]): void { this.codesChange.emit(list.map(k => k.code)); }

  move(i: number, by: number): void {
    const list = [...this.shown()];
    const j = i + by;
    if (j < 0 || j >= list.length) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.emit(list);
  }
  remove(i: number): void { const list = [...this.shown()]; list.splice(i, 1); this.emit(list); }
  // ── The KPI picker: a popup of the KPIs not on the grid, as cards with this week's values, filtered as you type. ──
  private picker = viewChild.required<ElementRef<HTMLDialogElement>>('picker');
  private search = viewChild<ElementRef<HTMLInputElement>>('search');
  pickerOpen = signal(false);
  query = signal('');
  /** The KPIs to add that match every word of the search (code, name or group name). */
  found = computed(() => {
    const words = this.query().toLowerCase().split(/\s+/).filter(Boolean);
    return this.addable().filter(k => {
      const text = `${k.code} ${k.name} ${this.kpiGroups.name(k.group)}`.toLowerCase();
      return words.every(w => text.includes(w));
    });
  });
  foundGroups = computed(() => this.kpiGroups.ordered(this.found().map(k => k.group))
    .map(key => ({ key, label: this.kpiGroups.label(key), items: this.found().filter(k => k.group === key) }))
    .filter(g => g.items.length));

  openPicker(): void {
    this.query.set(''); this.pickerOpen.set(true);
    this.picker().nativeElement.showModal();
    setTimeout(() => this.search()?.nativeElement.focus());
  }
  closePicker(): void { this.picker().nativeElement.close(); }
  /** A click on the backdrop lands on the dialog element itself. */
  outside(e: MouseEvent): void { if (e.target === this.picker().nativeElement) this.closePicker(); }
  /** Add the KPI at the end of the grid and close the popup. */
  pick(k: KpiValue): void {
    this.emit([...this.shown(), k]);
    this.closePicker();
  }

  start(e: DragEvent, i: number): void {
    if (!this.editing()) return;
    this.dragFrom.set(i);
    const g = this.dragGroup();
    if (g) this.tileDrag.drag.set({ code: this.shown()[i].code, group: g, from: this });
    e.dataTransfer?.setData('text/plain', String(i));
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }
  enter(e: DragEvent, i: number): void {
    if (!this.editing() || !this.dragging()) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
    this.over.set(i);
  }
  drop(e: DragEvent, to: number): void {
    const from = this.dragFrom(), remote = this.remote();
    this.end();
    if (!this.editing()) return;
    if (from === null && remote) {
      // From another section of the page: it moves here, in the place it is dropped on.
      e.preventDefault();
      const k = this.byCode().get(remote.code);
      // The dragged tile leaves the DOM with its grid's change, so its dragend may never come: end the drag here.
      this.tileDrag.drag.set(null);
      remote.from.end();
      remote.from.removeCode(remote.code);
      if (!k) return;
      const list = this.shown().filter(x => x.code !== k.code);
      list.splice(Math.min(to, list.length), 0, k);
      this.emit(list);
      return;
    }
    if (from === null) return;
    e.preventDefault();
    const list = [...this.shown()];
    // The dragged tile takes the place of the tile it is dropped on (or goes last, dropped on "Add a KPI").
    const [k] = list.splice(from, 1);
    list.splice(Math.min(to, list.length), 0, k);
    this.emit(list);
  }
  end(): void {
    this.dragFrom.set(null); this.over.set(null);
    if (this.tileDrag.drag()?.from === this) this.tileDrag.drag.set(null);
  }
}
