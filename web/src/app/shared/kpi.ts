import { Component, ElementRef, OnDestroy, computed, effect, inject, input, model, output, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Auth } from '../core/auth';
import { EngineSource } from '../core/engine-source';
import { formatDec } from '../core/decimal';
import { KpiCompare, KpiValue } from '../core/models';
import { Icon } from './icon';

/** A KPI value as shown: percentages ×100 with one decimal, days with two, minutes and counts whole. */
export function kpiText(v: number | null | undefined, unit: string): string {
  if (v === null || v === undefined) return '—';
  switch (unit) {
    case '%': return `${formatDec(String(v * 100), 1)}%`;
    case 'days': return `${formatDec(String(v), 2)} d`;
    case 'hours': return `${formatDec(String(v), 1)} h`;
    case 'min': return `${formatDec(String(Math.round(v)), 0)} min`;
    default: return Math.round(v).toLocaleString('en-US');
  }
}
/** A change between two weeks: percentage points for %, signed. */
export function changeText(v: number | null | undefined, unit: string): string {
  if (v === null || v === undefined) return '—';
  const sign = v > 0 ? '+' : v < 0 ? '−' : '±';
  const a = Math.abs(v);
  switch (unit) {
    case '%': return `${sign}${formatDec(String(a * 100), 1)} pp`;
    case 'days': return `${sign}${formatDec(String(a), 2)} d`;
    case 'hours': return `${sign}${formatDec(String(a), 1)} h`;
    case 'min': return `${sign}${formatDec(String(Math.round(a)), 0)} min`;
    default: return `${sign}${Math.round(a).toLocaleString('en-US')}`;
  }
}
export const dirArrow = (d: string | null | undefined, change: number | null | undefined): string =>
  change === null || change === undefined ? '' : change > 0 ? '▲' : change < 0 ? '▼' : '■';
export const betterText = (b: string): string => b === 'higher' ? 'Higher is better' : b === 'lower' ? 'Lower is better' : 'No direction';
export const dmy = (iso: string | null | undefined): string => iso ? iso.slice(0, 10).split('-').reverse().join('/') : '—';
export const weekLabel = (w: { weekStart: string; weekEnd: string }): string => `${dmy(w.weekStart)} – ${dmy(w.weekEnd)}`;
export const chipKind = (s: string): string => s === 'OK' || s === 'READY' ? 'good' : s === 'CHECK' ? 'bad' : s === 'INFO' || s === 'IMPORTED' ? 'info' : 'warn';

// ── Sparkline: the last weeks of a KPI, ending in an arrow that points the way the latest week moved ──

let sparkId = 0;

@Component({
  selector: 'v-spark',
  template: `
    @if (path(); as p) {
      <svg [attr.viewBox]="'-2 -6 ' + (w + 10) + ' ' + (h + 12)" [attr.width]="w + 10" [attr.height]="h + 12" role="img" [attr.aria-label]="aria()">
        <defs>
          <marker [attr.id]="id" viewBox="0 0 10 10" refX="5" refY="5" markerWidth="5" markerHeight="5" orient="auto-start-reverse">
            <path d="M0,0 L10,5 L0,10 z" [attr.fill]="color()" />
          </marker>
        </defs>
        <path [attr.d]="p" fill="none" [attr.stroke]="color()" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round" [attr.marker-end]="'url(#' + id + ')'" />
      </svg>
    } @else { <span class="faint">—</span> }
  `,
  styles: `:host { display: inline-flex; align-items: center; } svg { overflow: visible; }`,
})
export class Spark {
  values = input<(number | null)[]>([]);
  label = input('Trend');
  /** better · worse · same: colours the line green, red or grey. */
  direction = input<string | null | undefined>(null);
  id = `spark-arrow-${++sparkId}`;
  w = 44; h = 18;
  color = computed(() => this.direction() === 'better' ? 'var(--good)' : this.direction() === 'worse' ? 'var(--bad)' : 'var(--chart-1)');
  private points = computed(() => {
    const v = this.values();
    const nums = v.filter((x): x is number => x !== null);
    if (nums.length < 2) return [];
    const lo = Math.min(...nums), hi = Math.max(...nums), span = hi - lo || 1;
    const step = v.length > 1 ? this.w / (v.length - 1) : 0;
    return v.map((x, i) => x === null ? null : { x: i * step, y: this.h - ((x - lo) / span) * this.h });
  });
  path = computed(() => {
    let d = '', pen = false;
    for (const p of this.points()) {
      if (!p) { pen = false; continue; }
      d += `${pen ? 'L' : 'M'}${p.x.toFixed(1)},${p.y.toFixed(1)}`; pen = true;
    }
    return d || null;
  });
  aria = computed(() => {
    const n = this.values().filter((x): x is number => x !== null);
    if (n.length < 2) return this.label();
    const a = n[n.length - 2], b = n[n.length - 1];
    return `${this.label()}: ${b > a ? 'up' : b < a ? 'down' : 'flat'} on the previous week`;
  });
}

// ── KPI formula: an (i) button that opens how the KPI is calculated ──

/** What the popup shows: the KPI and, when known, this week's figures. */
export interface KpiFormula {
  code: string; name: string; unit: string; better: string; method: string; source: string;
  value?: number | null; numerator?: number | null; denominator?: number | null; basis?: number | null; detail?: string | null;
}

@Component({
  selector: 'v-kpi-info',
  imports: [Icon, RouterLink],
  host: { '(document:click)': 'outside($event)', '(document:keydown.escape)': 'close()', '(window:scroll)': 'close()', '(window:resize)': 'close()' },
  template: `
    <button #btn type="button" class="info-btn" [class.on]="open()" (click)="toggle(btn, $event)"
            [attr.aria-label]="'How ' + kpi().name + ' is calculated'" [attr.aria-expanded]="open()"><v-icon name="info" [size]="14" /></button>
    @if (open()) {
      <div #pop class="pop" role="dialog" [attr.aria-label]="kpi().name + ' formula'" [style.top.px]="pos().top" [style.left.px]="pos().left" (click)="$event.stopPropagation()">
        <div class="h"><span class="h-t"><span class="code">{{ kpi().code }}</span> {{ kpi().name }}</span>
          @if (canEdit()) {
            <a class="edit" [routerLink]="['/kpi-engine/kpis', kpi().code]" (click)="close()" [attr.aria-label]="'Edit ' + kpi().code + ' in the KPI Engine'" title="Edit in the KPI Engine">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z"/></svg>
            </a>
          }
        </div>
        <div class="lbl">Formula</div>
        <div class="f">{{ kpi().method }}</div>
        @if (thisWeek(); as w) { <div class="lbl">This week</div><div class="w">{{ w }}</div> }
        <dl>
          <dt>Source</dt><dd>{{ kpi().source }}</dd>
          <dt>Unit</dt><dd>{{ unitText() }}</dd>
          <dt>Direction</dt><dd>{{ better(kpi().better) }}</dd>
        </dl>
      </div>
    }
  `,
  styles: `
    :host { display: inline-flex; vertical-align: middle; }
    .info-btn { display: inline-flex; align-items: center; justify-content: center; padding: 2px; border: 0; border-radius: 50%; background: none; color: var(--text-3); cursor: pointer; }
    .info-btn:hover, .info-btn.on { color: var(--accent-strong); background: color-mix(in srgb, var(--accent) 12%, transparent); }
    .info-btn:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    .pop { position: fixed; z-index: 100; width: min(420px, calc(100vw - 24px)); max-height: 70vh; overflow: auto; box-sizing: border-box;
           background: var(--surface-raised); border: 1px solid var(--border-strong);
           border-radius: var(--radius); box-shadow: var(--shadow-lg); padding: 14px 16px;
           font-size: 13px; font-weight: 400; color: var(--text-2); text-align: left; white-space: normal; line-height: 1.45; text-transform: none; letter-spacing: 0; }
    .h { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; font-weight: 700; color: var(--text); font-size: 14px; margin-bottom: 8px; }
    .edit { flex: none; display: grid; place-items: center; width: 28px; height: 28px; margin: -4px -6px 0 0; border-radius: 8px; border: 1px solid var(--border);
            color: var(--text-2); background: var(--surface); }
    .edit:hover { color: var(--accent-strong); border-color: var(--accent); background: var(--accent-soft); }
    .edit:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; }
    .lbl { font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: .06em; color: var(--accent-strong); margin-top: 6px; }
    .f, .w { margin: 4px 0 6px; padding: 8px 10px; border-radius: 8px; background: var(--accent-softer); border: 1px solid color-mix(in srgb, var(--accent) 22%, transparent);
             color: var(--text); font-family: var(--mono); font-size: 12.5px; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 4px 10px; margin: 8px 0 0; }
    dt { font-weight: 600; color: var(--text); } dd { margin: 0; }
  `,
})
export class KpiInfo implements OnDestroy {
  private host = inject(ElementRef<HTMLElement>);
  private auth = inject(Auth);
  private source = inject(EngineSource);
  /** A link to the KPI's editor in the KPI Engine: for group admins, when the dashboards use the KPI Engine formulas. */
  canEdit = computed(() => this.auth.isGroupAdmin() && this.source.live());
  kpi = input.required<KpiFormula>();
  open = signal(false);
  private popRef = viewChild<ElementRef<HTMLElement>>('pop');
  /**
   * The popup lives on the page body while open: a card's blur effect would otherwise make "fixed" relative to the
   * card and a table's scroll box would clip it. It is put back before Angular removes it.
   */
  constructor() {
    effect(() => { const el = this.popRef()?.nativeElement; if (el && el.parentNode !== document.body) document.body.appendChild(el); });
    this.source.load(); // once for the app; a group admin only
  }
  close(): void {
    const el = this.popRef()?.nativeElement;
    if (el && el.parentNode === document.body) this.host.nativeElement.appendChild(el);
    this.open.set(false);
  }
  ngOnDestroy(): void { this.popRef()?.nativeElement.remove(); }
  pos = signal({ top: 0, left: 0 });
  better = betterText;
  unitText = computed(() => ({ '%': 'Percentage', days: 'Days', hours: 'Hours', min: 'Minutes', count: 'Count' } as Record<string, string>)[this.kpi().unit] ?? this.kpi().unit);
  thisWeek = computed(() => {
    const k = this.kpi();
    if (k.value === undefined) return null;
    if (k.value === null) return 'No data this week';
    const v = kpiText(k.value, k.unit);
    if (k.numerator !== null && k.numerator !== undefined && k.denominator) return `${k.numerator.toLocaleString()} ÷ ${k.denominator.toLocaleString()} = ${v}`;
    return `${v}${k.basis ? ` (n = ${k.basis.toLocaleString()})` : ''}${k.detail ? ` · ${k.detail}` : ''}`;
  });

  toggle(btn: HTMLElement, e: Event): void {
    e.stopPropagation();
    if (this.open()) { this.close(); return; }
    const r = btn.getBoundingClientRect(), w = Math.min(420, window.innerWidth - 24);
    const left = Math.max(12, Math.min(r.left - 12, window.innerWidth - w - 12));
    const below = r.bottom + 6, room = window.innerHeight - below;
    this.pos.set({ top: room > 260 ? below : Math.max(12, r.top - 6 - Math.min(320, window.innerHeight * 0.7)), left });
    this.open.set(true);
  }
  outside(e: Event): void {
    const t = e.target as Node;
    if (this.open() && !this.host.nativeElement.contains(t) && !this.popRef()?.nativeElement.contains(t)) this.close();
  }
}

/** An info button like <v-kpi-info>, whose popup shows the projected content (a section's notes). */
@Component({
  selector: 'v-info',
  imports: [Icon],
  host: { '(document:click)': 'outside($event)', '(document:keydown.escape)': 'close()', '(window:scroll)': 'close()', '(window:resize)': 'close()' },
  template: `
    <button #btn type="button" class="info-btn" [class.on]="open()" (click)="toggle(btn, $event)"
            [attr.aria-label]="label()" [attr.aria-expanded]="open()"><v-icon name="info" [size]="14" /></button>
    @if (open()) {
      <div #pop class="pop" role="dialog" [attr.aria-label]="label()" [style.top.px]="pos().top" [style.left.px]="pos().left" (click)="$event.stopPropagation()">
        <ng-content />
      </div>
    }
  `,
  styles: `
    :host { display: inline-flex; vertical-align: middle; }
    .info-btn { display: inline-flex; align-items: center; justify-content: center; padding: 2px; border: 0; border-radius: 50%; background: none; color: var(--text-3); cursor: pointer; }
    .info-btn:hover, .info-btn.on { color: var(--accent-strong); background: color-mix(in srgb, var(--accent) 12%, transparent); }
    .info-btn:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    .pop { position: fixed; z-index: 100; width: min(380px, calc(100vw - 24px)); max-height: 70vh; overflow: auto; box-sizing: border-box;
           background: var(--surface-raised); border: 1px solid var(--border-strong);
           border-radius: var(--radius); box-shadow: var(--shadow-lg); padding: 12px 14px;
           font-size: 13px; font-weight: 400; color: var(--text-2); text-align: left; white-space: normal; line-height: 1.45; text-transform: none; letter-spacing: 0; }
  `,
})
export class Info implements OnDestroy {
  private host = inject(ElementRef<HTMLElement>);
  label = input('More information');
  open = signal(false);
  pos = signal({ top: 0, left: 0 });
  private popRef = viewChild<ElementRef<HTMLElement>>('pop');
  /** Lives on the page body while open, as <v-kpi-info> does, so a card or a scroll box cannot clip it. */
  constructor() { effect(() => { const el = this.popRef()?.nativeElement; if (el && el.parentNode !== document.body) document.body.appendChild(el); }); }
  close(): void {
    const el = this.popRef()?.nativeElement;
    if (el && el.parentNode === document.body) this.host.nativeElement.appendChild(el);
    this.open.set(false);
  }
  ngOnDestroy(): void { this.popRef()?.nativeElement.remove(); }
  toggle(btn: HTMLElement, e: Event): void {
    e.stopPropagation();
    if (this.open()) { this.close(); return; }
    const r = btn.getBoundingClientRect(), w = Math.min(380, window.innerWidth - 24);
    const left = Math.max(12, Math.min(r.left - 12, window.innerWidth - w - 12));
    const below = r.bottom + 6, room = window.innerHeight - below;
    this.pos.set({ top: room > 200 ? below : Math.max(12, r.top - 6 - 160), left });
    this.open.set(true);
  }
  outside(e: Event): void {
    const t = e.target as Node;
    if (this.open() && !this.host.nativeElement.contains(t) && !this.popRef()?.nativeElement.contains(t)) this.close();
  }
}

// ── KPI card: this week against the previous week, baseline and target ──

@Component({
  selector: 'v-kpi-card',
  imports: [Spark, KpiInfo],
  template: `
    <section class="card kpi">
      <h3><span class="code">{{ kpi().code }}</span> {{ kpi().name }} <v-kpi-info [kpi]="kpi()" /></h3>
      <div class="now">
        <span class="v num">{{ t(kpi().value) }}</span>
        @if (cmp(); as c) {
          @if (c.change !== null) {
            <span class="chg" [class]="'chg ' + (c.direction ?? 'same')" [title]="'Previous week ' + t(c.previous)">
              {{ arrow(c.direction, c.change) }} {{ chg(c.change) }}</span>
          }
        }
      </div>
      <dl class="kpi-nums">
        <div><dt title="Previous week">Last week</dt><dd class="num">{{ t(cmp()?.previous ?? null) }}</dd></div>
        <div><dt>Baseline</dt><dd class="num">{{ t(kpi().baseline) }}</dd></div>
        <div class="tgt"><dt>Target</dt><dd class="num">{{ t(kpi().target) }}</dd></div>
        @if (cmp()?.rolling4 !== null && cmp()?.rolling4 !== undefined) { <div><dt title="4-week rolling value">4 weeks</dt><dd class="num">{{ t(cmp()!.rolling4) }}</dd></div> }
      </dl>
      <div class="foot">
        <p class="status" [class]="'status ' + kpi().status">{{ statusText() }}</p>
        @if (cmp()?.trend; as tr) { <v-spark [values]="tr" [direction]="cmp()?.direction" [label]="kpi().name + ', last weeks'" /> }
      </div>
      <p class="faint basis">{{ basis() }}</p>
    </section>
  `,
  styles: `
    :host { display: block; height: 100%; }
    .kpi { display: flex; flex-direction: column; height: 100%; box-sizing: border-box; }
    .kpi h3 { margin: 0 0 8px; font-size: 14.5px; line-height: 1.3; min-height: 2.6em; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; vertical-align: 1px; }
    .now { display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; margin-bottom: 8px; }
    .now .v { font-size: 28px; font-weight: 700; letter-spacing: -0.03em; color: var(--text); }
    .chg { font-size: 13px; font-weight: 600; }
    .chg.better { color: var(--good); } .chg.worse { color: var(--bad); } .chg.same { color: var(--text-3); }
    .kpi-nums { display: grid; grid-auto-flow: column; grid-auto-columns: 1fr; margin: 0 0 10px; border: 1px solid var(--border);
                border-radius: var(--radius-sm); background: var(--surface-2); overflow: hidden; }
    .kpi-nums div { display: grid; gap: 2px; padding: 7px 10px; min-width: 0; }
    .kpi-nums div + div { border-left: 1px solid var(--border); }
    .kpi-nums dt { font-size: 11.5px; font-weight: 500; color: var(--text-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .kpi-nums dd { margin: 0; font-size: 15px; font-weight: 600; color: var(--text); text-align: left; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .kpi-nums .tgt { background: color-mix(in srgb, var(--accent) 7%, transparent); }
    .kpi-nums .tgt dd { color: var(--accent-strong); }
    .foot { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-top: auto; }
    .status { margin: 0; font-weight: 600; font-size: 13px; }
    .status.on { color: var(--good); } .status.off { color: var(--bad); } .status.none, .status.nodata { color: var(--text-3); }
    .basis { margin: 6px 0 0; font-size: 12px; min-height: 2.8em; }
  `,
})
export class KpiCard {
  kpi = input.required<KpiValue>();
  cmp = input<KpiCompare | null | undefined>(null);
  t(v: number | null): string { return kpiText(v, this.kpi().unit); }
  chg(v: number | null): string { return changeText(v, this.kpi().unit); }
  arrow = dirArrow;
  statusText = computed(() => {
    const k = this.kpi();
    if (k.status === 'nodata') return '● No data this week';
    if (k.status === 'none') return k.better === 'none' ? 'Monitored' : 'No target set';
    return k.status === 'on' ? '● On target' : `● Off target (${kpiText(k.gap, k.unit)})`;
  });
  basis = computed(() => {
    const k = this.kpi();
    const n = k.numerator !== null && k.denominator !== null ? `${k.numerator} of ${k.denominator}` : `n = ${k.basis ?? 0}`;
    return k.detail ? `${n} · ${k.detail}` : n;
  });
}

// ── KPI range card: this week and last week on a bar from the baseline to the target ──

const isNum = (v: number | null | undefined): v is number => v !== null && v !== undefined;

interface RangeTick { label: string; value: number; pos: number; }
/** A label under the bar: one tick, or two that sit too close to be read apart. */
interface RangeLabel { pos: number; ticks: RangeTick[]; }
interface RangeScale {
  /** The shaded zones, in % of the bar: short of the target (worse), from the baseline up to it, and past it. */
  zones: { cls: string; from: number; to: number }[];
  ticks: RangeTick[];
  labels: RangeLabel[];
  now: number | null; prev: number | null;
}

/**
 * The same KPI as <v-kpi-card>, drawn as a range: a bar spanning the baseline, the target, this week and last week,
 * laid out so that right is always better (reversed for lower-is-better KPIs). Past the target is shaded green, short
 * of it red. This week is a filled dot (green on target, red off), last week a hollow one, with an arrow between them.
 */
@Component({
  selector: 'v-kpi-range',
  imports: [KpiInfo],
  template: `
    <section class="card kpi">
      <h3><span class="code">{{ kpi().code }}</span> {{ kpi().name }} <v-kpi-info [kpi]="kpi()" /></h3>
      <div class="now">
        <span class="v num">{{ t(kpi().value) }}</span>
        @if (cmp(); as c) {
          @if (c.change !== null) {
            <span class="chg" [class]="'chg ' + (c.direction ?? 'same')" [title]="'Previous week ' + t(c.previous)">
              {{ arrow(c.direction, c.change) }} {{ chg(c.change) }}</span>
          }
        }
      </div>
      @if (scale(); as s) {
        <div class="rng" role="img" [attr.aria-label]="aria()">
          <div class="track">
            @for (z of s.zones; track z.cls) { <span class="zone" [class]="'zone ' + z.cls" [style.left.%]="z.from" [style.width.%]="z.to - z.from"></span> }
          </div>
          @for (k of s.ticks; track k.label) { <span class="tick" [class.tgt]="k.label !== 'Baseline'" [style.left.%]="k.pos"></span> }
          @if (s.now !== null && s.prev !== null && Math.abs(s.now - s.prev) >= 4) {
            <span class="arrow" [class]="'arrow ' + (cmp()?.direction ?? 'same') + (s.now < s.prev ? ' back' : '')"
                  [style.left.%]="Math.min(s.now, s.prev)" [style.width.%]="Math.abs(s.now - s.prev)"></span>
          }
          @if (s.prev !== null) {
            <span class="mark prev" [style.left.%]="s.prev" [title]="'Last week ' + t(cmp()?.previous ?? null)"></span>
          }
          @if (s.now !== null) {
            <span class="mark this" [class]="'mark this ' + kpi().status" [style.left.%]="s.now" [title]="'This week ' + t(kpi().value)"></span>
          }
        </div>
        <div class="ends" [class.none]="!s.ticks.length">
          @for (l of s.labels; track l.pos) {
            <span class="end" [style.left.%]="l.pos" [style.transform]="'translateX(-' + l.pos + '%)'">
              @for (k of l.ticks; track k.label) { <span [class.tgt]="k.label !== 'Baseline'">{{ k.label }} <strong class="num">{{ t(k.value) }}</strong></span> }
            </span>
          }
        </div>
      }
      <p class="legend">
        <span><i class="dot this" [class]="'dot this ' + kpi().status"></i> This week <strong class="num">{{ t(kpi().value) }}</strong></span>
        <span><i class="dot prev"></i> Last week <strong class="num">{{ t(cmp()?.previous ?? null) }}</strong></span>
      </p>
      <div class="foot"><p class="status" [class]="'status ' + kpi().status">{{ statusText() }}</p></div>
      <p class="faint basis">{{ basis() }}</p>
    </section>
  `,
  styles: `
    :host { display: block; height: 100%; }
    .kpi { display: flex; flex-direction: column; height: 100%; box-sizing: border-box; }
    .kpi h3 { margin: 0 0 8px; font-size: 14.5px; line-height: 1.3; min-height: 2.6em; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; vertical-align: 1px; }
    .now { display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; margin-bottom: 4px; }
    .now .v { font-size: 28px; font-weight: 700; letter-spacing: -0.03em; color: var(--text); }
    .chg { font-size: 13px; font-weight: 600; }
    .chg.better { color: var(--good); } .chg.worse { color: var(--bad); } .chg.same { color: var(--text-3); }

    .rng { position: relative; height: 40px; margin: 0 8px; }
    .track { position: absolute; left: 0; right: 0; top: 22px; height: 8px; border-radius: 999px; background: var(--surface-2);
             box-shadow: inset 0 0 0 1px var(--border); overflow: hidden; }
    .zone { position: absolute; top: 0; bottom: 0; }
    .zone.worse { background: color-mix(in srgb, var(--bad) 22%, transparent); }
    .zone.core { background: linear-gradient(90deg, color-mix(in srgb, var(--bad) 14%, transparent), color-mix(in srgb, var(--good) 22%, transparent)); }
    .zone.beyond { background: color-mix(in srgb, var(--good) 30%, transparent); }
    .tick { position: absolute; top: 17px; width: 2px; height: 18px; margin-left: -1px; background: var(--text-3); border-radius: 1px; }
    .tick.tgt { background: var(--accent-strong); }
    .mark { position: absolute; top: 26px; width: 14px; height: 14px; margin: -7px 0 0 -7px; border-radius: 50%; box-sizing: border-box; cursor: default; }
    .mark.prev { border: 2px solid var(--text-3); background: var(--surface-solid); }
    .mark.this { background: var(--chart-1); border: 2px solid var(--surface-solid); box-shadow: 0 0 0 1px var(--border-strong); width: 16px; height: 16px; margin: -8px 0 0 -8px; }
    .mark.this.on { background: var(--good); } .mark.this.off { background: var(--bad); }
    .arrow { position: absolute; top: 8px; height: 2px; background: currentColor; color: var(--text-3); }
    .arrow::after { content: ''; position: absolute; right: -1px; top: -4px; border: 5px solid transparent; border-right: 0; border-left: 7px solid currentColor; }
    .arrow.back::after { right: auto; left: -1px; border-left: 0; border-right: 7px solid currentColor; }
    .arrow.better { color: var(--good); } .arrow.worse { color: var(--bad); }

    .ends { position: relative; height: 32px; margin: 2px 8px 6px; }
    .ends.none { height: 0; margin-bottom: 10px; }
    .end { position: absolute; top: 0; display: flex; gap: 14px; font-size: 11.5px; color: var(--text-3); white-space: nowrap; line-height: 1.3; }
    .end > span { display: grid; }
    .end strong { font-size: 13px; color: var(--text); }
    .end .tgt strong { color: var(--accent-strong); }

    .legend { display: flex; flex-wrap: wrap; gap: 4px 16px; margin: 0 0 10px; font-size: 12.5px; color: var(--text-2); }
    .legend span { display: inline-flex; align-items: center; gap: 6px; }
    .legend strong { color: var(--text); font-variant-numeric: tabular-nums; }
    .dot { display: inline-block; width: 10px; height: 10px; border-radius: 50%; box-sizing: border-box; }
    .dot.this { background: var(--chart-1); } .dot.this.on { background: var(--good); } .dot.this.off { background: var(--bad); }
    .dot.prev { border: 2px solid var(--text-3); }

    .foot { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-top: auto; }
    .status { margin: 0; font-weight: 600; font-size: 13px; }
    .status.on { color: var(--good); } .status.off { color: var(--bad); } .status.none, .status.nodata { color: var(--text-3); }
    .basis { margin: 6px 0 0; font-size: 12px; min-height: 2.8em; }
  `,
})
export class KpiRange extends KpiCard {
  Math = Math;

  scale = computed<RangeScale | null>(() => {
    const k = this.kpi();
    const now = k.value, prev = this.cmp()?.previous ?? null, b = k.baseline, tg = k.target;
    const all = [now, prev, b, tg].filter(isNum);
    if (!all.length) return null;
    let mn = Math.min(...all), mx = Math.max(...all);
    const pad = (mx - mn) * 0.06 || Math.abs(mx) * 0.1 || 1;
    mn -= pad; mx += pad;
    const rev = k.better === 'lower';
    const pos = (v: number) => ((rev ? mx - v : v - mn) / (mx - mn)) * 100;

    const zones: RangeScale['zones'] = [];
    if (isNum(tg) && k.better !== 'none') {
      const tp = pos(tg), bp = isNum(b) ? pos(b) : null;
      if (bp !== null && bp < tp) {
        zones.push({ cls: 'worse', from: 0, to: bp }, { cls: 'core', from: bp, to: tp });
      } else zones.push({ cls: 'worse', from: 0, to: tp });
      zones.push({ cls: 'beyond', from: tp, to: 100 });
    }

    const ticks: RangeTick[] = [];
    if (isNum(b) && isNum(tg) && b === tg) ticks.push({ label: 'Baseline and target', value: b, pos: pos(b) });
    else {
      if (isNum(b)) ticks.push({ label: 'Baseline', value: b, pos: pos(b) });
      if (isNum(tg)) ticks.push({ label: 'Target', value: tg, pos: pos(tg) });
    }
    ticks.sort((x, y) => x.pos - y.pos);
    const labels: RangeLabel[] = ticks.length === 2 && ticks[1].pos - ticks[0].pos < 30
      ? [{ pos: (ticks[0].pos + ticks[1].pos) / 2, ticks }]
      : ticks.map(x => ({ pos: x.pos, ticks: [x] }));

    return { zones, ticks, labels, now: isNum(now) ? pos(now) : null, prev: isNum(prev) ? pos(prev) : null };
  });

  aria = computed(() => {
    const k = this.kpi();
    const parts = [`This week ${this.t(k.value)}`, `last week ${this.t(this.cmp()?.previous ?? null)}`];
    if (isNum(k.baseline)) parts.push(`baseline ${this.t(k.baseline)}`);
    if (isNum(k.target)) parts.push(`target ${this.t(k.target)}`);
    return `${k.name}: ${parts.join(', ')}`;
  });
}

// ── Compact range (a table cell) ──────────────────────────────────────────────

/** The span a row of compact ranges shares, so the marks of every column can be compared. */
export interface RangeDomain { min: number; max: number; }

/** A shared domain for a set of values (with a little padding), or null when there are none. */
export function rangeDomain(values: (number | null | undefined)[]): RangeDomain | null {
  const all = values.filter(isNum);
  if (!all.length) return null;
  let min = Math.min(...all), max = Math.max(...all);
  const pad = (max - min) * 0.08 || Math.abs(max) * 0.1 || 1;
  return { min: min - pad, max: max + pad };
}

/**
 * <v-kpi-range> made small enough for a table cell: the same zones (short of the target red, past it green), the target
 * tick, last week hollow and this week filled. Right is always better. Pass a shared domain to line several cells up.
 */
@Component({
  selector: 'v-mini-range',
  template: `
    @if (scale(); as s) {
      <div class="mr" role="img" [attr.aria-label]="aria()" [title]="aria()">
        <div class="track">
          @for (z of s.zones; track z.cls) { <span class="zone" [class]="'zone ' + z.cls" [style.left.%]="z.from" [style.width.%]="z.to - z.from"></span> }
        </div>
        @if (s.base !== null) { <span class="tick" [style.left.%]="s.base"></span> }
        @if (s.target !== null) { <span class="tick tgt" [style.left.%]="s.target"></span> }
        @if (s.prev !== null) { <span class="mark prev" [style.left.%]="s.prev"></span> }
        @if (s.now !== null) { <span class="mark this" [class]="'mark this ' + status()" [style.left.%]="s.now"></span> }
      </div>
    }
  `,
  styles: `
    :host { display: block; }
    .mr { position: relative; width: 100%; height: 16px; }
    .track { position: absolute; left: 0; right: 0; top: 5px; height: 6px; border-radius: 999px; background: var(--surface-2);
             box-shadow: inset 0 0 0 1px var(--border); overflow: hidden; }
    .zone { position: absolute; top: 0; bottom: 0; }
    .zone.worse { background: color-mix(in srgb, var(--bad) 22%, transparent); }
    .zone.core { background: linear-gradient(90deg, color-mix(in srgb, var(--bad) 14%, transparent), color-mix(in srgb, var(--good) 22%, transparent)); }
    .zone.beyond { background: color-mix(in srgb, var(--good) 30%, transparent); }
    .tick { position: absolute; top: 1px; width: 2px; height: 14px; margin-left: -1px; background: var(--text-3); border-radius: 1px; }
    .tick.tgt { background: var(--accent-strong); }
    .mark { position: absolute; top: 8px; border-radius: 50%; box-sizing: border-box; }
    .mark.prev { width: 9px; height: 9px; margin: -4.5px 0 0 -4.5px; border: 2px solid var(--text-3); background: var(--surface-solid); }
    .mark.this { width: 11px; height: 11px; margin: -5.5px 0 0 -5.5px; background: var(--chart-1); border: 1.5px solid var(--surface-solid); box-shadow: 0 0 0 1px var(--border-strong); }
    .mark.this.on { background: var(--good); } .mark.this.off { background: var(--bad); }
  `,
})
export class MiniRange {
  value = input<number | null>(null);
  previous = input<number | null>(null);
  baseline = input<number | null>(null);
  target = input<number | null>(null);
  better = input<string>('none');
  unit = input<string>('');
  status = input<string>('none');
  /** Shared by every cell of a row; null = this cell's own values. */
  domain = input<RangeDomain | null>(null);

  scale = computed(() => {
    const [now, prev, b, tg] = [this.value(), this.previous(), this.baseline(), this.target()];
    if (!isNum(now) && !isNum(prev)) return null; // nothing to mark: no bar
    const d = this.domain() ?? rangeDomain([now, prev, b, tg]);
    if (!d || d.max === d.min) return null;
    const rev = this.better() === 'lower';
    const pos = (v: number) => Math.max(0, Math.min(100, ((rev ? d.max - v : v - d.min) / (d.max - d.min)) * 100));
    const zones: { cls: string; from: number; to: number }[] = [];
    if (isNum(tg) && this.better() !== 'none') {
      const tp = pos(tg), bp = isNum(b) ? pos(b) : null;
      if (bp !== null && bp < tp) zones.push({ cls: 'worse', from: 0, to: bp }, { cls: 'core', from: bp, to: tp });
      else zones.push({ cls: 'worse', from: 0, to: tp });
      zones.push({ cls: 'beyond', from: tp, to: 100 });
    }
    return { zones, base: isNum(b) && b !== tg ? pos(b) : null, target: isNum(tg) ? pos(tg) : null,
      now: isNum(now) ? pos(now) : null, prev: isNum(prev) ? pos(prev) : null };
  });

  aria = computed(() => {
    const t = (v: number | null) => kpiText(v, this.unit());
    const parts = [`This week ${t(this.value())}`, `last week ${t(this.previous())}`];
    if (isNum(this.baseline())) parts.push(`baseline ${t(this.baseline())}`);
    if (isNum(this.target())) parts.push(`target ${t(this.target())}`);
    return parts.join(' · ');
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
    .ok { flex: none; width: 26px; height: 26px; border-radius: 50%; display: grid; place-items: center; color: var(--on-good); background: var(--good); }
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
