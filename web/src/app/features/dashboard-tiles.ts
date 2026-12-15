import { Component, Injectable, computed, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { KpiGroups } from '../core/kpi-groups';
import { KpiCompare, KpiValue } from '../core/models';
import { apiResource } from '../core/resource';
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

/**
 * A grid of KPI tiles (or range cards). While arranging, each tile can be dragged, moved with its arrows or removed, and any KPI
 * not on the grid can be added at the end.
 */
@Component({
  selector: 'v-kpi-tiles',
  imports: [KpiCard, KpiRange],
  template: `
    <div class="grid kpis" [class.arranging]="editing()" role="list" [attr.aria-label]="label()">
      @for (k of shown(); track k.code; let i = $index, last = $last) {
        <div class="cell" role="listitem" [class.over]="editing() && over() === i" [class.dragging]="dragFrom() === i"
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
        <div class="cell add" (dragover)="enter($event, shown().length)" (drop)="drop($event, shown().length)" [class.over]="over() === shown().length">
          <label>Add a KPI
            <select (change)="add($any($event.target))" [disabled]="!addable().length">
              <option value="">{{ addable().length ? 'Choose a KPI…' : 'Every KPI is on this page' }}</option>
              @for (g of addableGroups(); track g.key) {
                <optgroup [label]="g.label">
                  @for (k of g.items; track k.code) { <option [value]="k.code">{{ k.code }} · {{ k.name }}</option> }
                </optgroup>
              }
            </select>
          </label>
          @if (!shown().length) { <p class="faint">No KPI widgets: this part of the page is left out until you add one.</p> }
        </div>
      }
    </div>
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
    .add { align-content: center; justify-items: start; gap: 8px; padding: 16px; border: 1px dashed var(--border-strong, var(--border)); border-radius: 14px; min-height: 120px; }
    .add label { display: grid; gap: 6px; font-size: 13px; font-weight: 550; color: var(--text-2); width: 100%; }
    .add select { width: 100%; }
    .add p { margin: 0; font-size: 12.5px; }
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
  codesChange = output<string[]>();

  private byCode = computed(() => new Map(this.kpis().map(k => [k.code, k])));
  /** The tiles to show: a code the week does not have (a KPI since deleted) is left out. */
  shown = computed(() => this.codes().map(c => this.byCode().get(c)).filter((k): k is KpiValue => !!k));
  addable = computed(() => { const on = new Set(this.codes()); return this.kpis().filter(k => !on.has(k.code)); });
  private kpiGroups = inject(KpiGroups);
  addableGroups = computed(() => this.kpiGroups.ordered(this.addable().map(k => k.group))
    .map(key => ({ key, label: this.kpiGroups.label(key), items: this.addable().filter(k => k.group === key) }))
    .filter(g => g.items.length));

  dragFrom = signal<number | null>(null);
  over = signal<number | null>(null);

  private emit(list: KpiValue[]): void { this.codesChange.emit(list.map(k => k.code)); }

  move(i: number, by: number): void {
    const list = [...this.shown()];
    const j = i + by;
    if (j < 0 || j >= list.length) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.emit(list);
  }
  remove(i: number): void { const list = [...this.shown()]; list.splice(i, 1); this.emit(list); }
  add(sel: HTMLSelectElement): void {
    const k = this.byCode().get(sel.value);
    sel.value = '';
    if (k) this.emit([...this.shown(), k]);
  }

  start(e: DragEvent, i: number): void {
    if (!this.editing()) return;
    this.dragFrom.set(i);
    e.dataTransfer?.setData('text/plain', String(i));
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }
  enter(e: DragEvent, i: number): void {
    if (!this.editing() || this.dragFrom() === null) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
    this.over.set(i);
  }
  drop(e: DragEvent, to: number): void {
    const from = this.dragFrom();
    this.end();
    if (!this.editing() || from === null) return;
    e.preventDefault();
    const list = [...this.shown()];
    // The dragged tile takes the place of the tile it is dropped on (or goes last, dropped on "Add a KPI").
    const [k] = list.splice(from, 1);
    list.splice(Math.min(to, list.length), 0, k);
    this.emit(list);
  }
  end(): void { this.dragFrom.set(null); this.over.set(null); }
}
