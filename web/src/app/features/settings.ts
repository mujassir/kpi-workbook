import { Component, DestroyRef, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { firstValueFrom, map } from 'rxjs';
import { Api } from '../core/api';
import { Auth, Role, toApiError } from '../core/auth';
import { CategoryDto, GROUP_NAMES, HospitalDto, RuleDto, Settings, SurgeonDto, TargetDto, UNCLASSIFIED, UserDto } from '../core/models';
import { HospitalStore } from '../core/hospital';
import { apiResource } from '../core/resource';
import { WeekStore } from '../core/week';
import { dmy } from '../shared/kpi';
import { Confirm } from '../shared/confirm';
import { UI } from '../shared/ui';
import { ABOUT } from '../shared/about';

/**
 * Shared by the settings pages: load, and save one section (the server recalculates the weeks).
 * scope: the hospital whose targets or roster are shown; null = the group (targets) — clinics and rules are the same for all.
 */
abstract class SettingsSection {
  protected api = inject(Api);
  protected ask = inject(Confirm);
  private store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  auth = inject(Auth);
  /** A hospital admin works on their own hospital only. */
  scope = signal<string | null>(this.auth.hospital());
  res = apiResource<Settings>(() => 'kpi/settings', () => ({ hospital: this.scope() }));
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  protected abstract fill(s: Settings): void;
  /**
   * The page's editable rows, for the unsaved-changes prompt: null on pages that save one row at a time.
   * Compared with the copy taken when the rows were loaded or saved.
   */
  protected formState(): unknown { return null; }
  private saved: string | null = null;
  private snapshot(): void { this.saved = JSON.stringify(this.formState()); }
  /** Edits not saved yet. */
  dirty(): boolean { return this.saved !== null && this.formState() !== null && JSON.stringify(this.formState()) !== this.saved; }

  /** Asked before leaving the page (the route's canDeactivate) or switching the scope: true when there is nothing to lose or the user agrees. */
  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving?', ok: 'Leave without saving', danger: true,
      message: 'Your changes on this page are not saved yet. Leave and they are lost; stay and press Save to keep them.' });
  }
  async pickScope(slug: string | null): Promise<void> {
    if (slug === this.scope() || !await this.canLeave()) return;
    this.saved = null;
    this.scope.set(slug);
  }

  constructor() {
    effect(() => { const s = this.res.value(); if (s) { this.fill(s); this.snapshot(); } });
    // Reloading or closing the tab: the browser asks with its own prompt.
    const unload = (e: BeforeUnloadEvent) => { if (this.dirty()) e.preventDefault(); };
    window.addEventListener('beforeunload', unload);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', unload));
  }

  protected async put(body: Partial<Record<'clinicsA' | 'clinicsB' | 'targets' | 'surgeons' | 'rejectionRules' | 'rejectionCategories' | 'cancellationCategories' | 'cancellationRules', unknown>>): Promise<void> {
    await this.call(() => firstValueFrom(this.api.put<Settings>('kpi/settings', { ...body, hospital: this.scope() })),
      this.scope() ? `Saved. ${this.hospitals.list.value()?.find(h => h.slug === this.scope())?.name ?? 'The hospital'}'s weeks were recalculated.` : 'Saved. Every week was recalculated.');
  }

  private async call(fn: () => Promise<Settings>, done: string): Promise<void> {
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try { this.fill(await fn()); this.snapshot(); this.notice.set(done); this.store.refresh(); }
    catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
}

const BAR = `
  @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
  @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }`;
const ACTIONS = `
  <button class="btn primary" type="button" (click)="save()" [disabled]="busy()">{{ busy() ? 'Saving and recalculating…' : 'Save' }}</button>`;
const STYLES = `
  .cat-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
  .cat-head h2 { margin: 0 0 6px; }
  textarea { width: 100%; font: inherit; box-sizing: border-box; }
  table.tg { width: 100%; border-collapse: collapse; font-size: 13px; margin-bottom: 10px; }
  table.tg td, table.tg th { padding: 6px; border-bottom: 1px solid var(--border); text-align: left; }
  table.tg th { color: var(--text-3); font-size: 12px; font-weight: 600; }
  table.tg input[type=number] { width: 110px; }
  table.tg input[type=text], table.tg input:not([type]) { width: 100%; min-width: 140px; box-sizing: border-box; }
  table.tg select { min-width: 200px; }
  .n { width: 32px; }
  .act { width: 110px; white-space: nowrap; }
  table.tg th.act, table.tg td.act { text-align: right; }
  td.act .icon + .icon, td.act .btn + .btn { margin-left: 4px; }
  .icon { font: inherit; border: 1px solid var(--border); background: var(--surface); border-radius: 6px; width: 28px; height: 28px; cursor: pointer; color: var(--text-2); }
  .icon:hover:not(:disabled) { border-color: var(--accent); color: var(--accent-strong); }
  .icon:disabled { opacity: .35; cursor: default; }
  .row { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin-top: 10px; }
  .chk { display: inline-flex; align-items: center; gap: 6px; font-size: 13px; }
  section.card + section.card { margin-top: 14px; }
  .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  .seg { display: inline-flex; border: 1px solid var(--border); border-radius: 999px; overflow: hidden; background: var(--surface-solid); }
  .seg button { all: unset; cursor: pointer; padding: 6px 14px; font-size: 13px; color: var(--text-2); white-space: nowrap; }
  .seg button + button { border-left: 1px solid var(--border); }
  .seg button.on { background: var(--accent); color: #fff; font-weight: 600; }
  .seg button:focus-visible { outline: 2px solid var(--accent); outline-offset: -2px; }
`;
/** The scope buttons: the group (on the targets page) and each hospital. */
const SCOPE_BAR = `
  @if (auth.isGroup()) {
    <div class="seg" role="group" aria-label="Scope">
      @if (groupScope) { <button type="button" [class.on]="scope() === null" (click)="pickScope(null)">Group (all hospitals)</button> }
      @for (h of hospitals.list.value() ?? []; track h.slug) {
        <button type="button" [class.on]="scope() === h.slug" (click)="pickScope(h.slug)">{{ h.name }}</button>
      }
    </div>
  }`;

function move<T>(list: T[], i: number, by: number): void {
  const j = i + by;
  if (j < 0 || j >= list.length) return;
  [list[i], list[j]] = [list[j], list[i]];
}

@Component({
  selector: 'v-settings-clinics',
  imports: [FormsModule, ...ABOUT, ...UI],
  template: `
    <v-page title="Clinics" purpose="The surgical clinics in scope, the same for every hospital (ORT001 specification, Rules &amp; Lists). Rows of other clinics are left out of every KPI.">
      <ng-container actions><v-about-btn label="How the clinic lists are used" [(open)]="about" /><button class="btn primary" type="button" (click)="add()" [disabled]="busy()">Add clinic</button></ng-container>
      ${BAR}
      <v-about heading="How the clinic lists are used" [(open)]="about">
        <h3>What they do</h3>
        <p>The two lists decide which rows count. They are the same for every hospital: saving them recalculates every week of every hospital.
          A name matches when it is spelled the same, ignoring capitals and extra spaces.</p>
        <ul>
          <li><strong>List A · admission requests</strong>: clinic names as the admission requests export writes <em>Clinic Name</em>.
            Only requests from these clinics count in the KPIs built on the admission requests (OPD and ER requests, lead times, OR reservation, and the surgeries done in the week when no SSI report covers it),
            and the OPD consultations entered on a week are matched to these clinics (A1).</li>
          <li><strong>List B · Approval Desk</strong>: clinic names as the Approval Desk report writes them, e.g. "8-UROLOGY CLINIC". The number in front is ignored.
            Only approvals from these clinics count in A2 (insurance rejection rate), D2 (approval rate), D3 (pending rate) and the insurance rejection breakdowns.</li>
        </ul>
        <h3>When a clinic is missing or removed</h3>
        <ul>
          <li>Its rows are left out of every KPI the list feeds, so totals and rates change. Nothing warns about it.</li>
          <li>Each list needs at least one clinic before it can be saved.</li>
        </ul>
        <p class="faint">The order of the list doesn't affect the reports. List A can also be loaded from a WDS workbook on the Import page; list B can't.</p>
      </v-about>
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <div class="seg" role="tablist" aria-label="Clinic list">
            <button type="button" role="tab" [class.on]="list() === 'A'" [attr.aria-selected]="list() === 'A'" (click)="list.set('A')">List A · admission requests ({{ lists.A.length }})</button>
            <button type="button" role="tab" [class.on]="list() === 'B'" [attr.aria-selected]="list() === 'B'" (click)="list.set('B')">List B · Approval Desk ({{ lists.B.length }})</button>
          </div>
          <p class="muted">@if (list() === 'A') { Spelled as the admission export writes Clinic Name. Used by every KPI from the admission requests. }
            @else { Spelled as the Approval Desk report writes the clinic, e.g. "8-UROLOGY CLINIC"; the number in front is ignored when matching. Used by A2, D2 and D3. }</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Clinic</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (c of lists[list()]; track c.key; let i = $index, first = $first, last = $last) {
                <tr [class.new]="c.added">
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input [id]="'clinic-' + c.key" [(ngModel)]="c.name" maxlength="200" placeholder="Clinic name as in the export" [attr.aria-label]="'Clinic ' + (i + 1)" /></td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(lists[list()], i, -1)" [disabled]="first" title="Move up" [attr.aria-label]="'Move clinic ' + (i + 1) + ' up'">↑</button>
                    <button class="icon" type="button" (click)="move(lists[list()], i, 1)" [disabled]="last" title="Move down" [attr.aria-label]="'Move clinic ' + (i + 1) + ' down'">↓</button>
                    <button class="icon" type="button" (click)="removeClinic(i)" title="Delete" [attr.aria-label]="'Delete clinic ' + (i + 1)">✕</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="3" class="faint">No clinics. Add at least one.</td></tr> }
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="add()">Add clinic</button>${ACTIONS}<span class="faint">Saves both lists · changes apply to every hospital when you save</span></div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES + ` tr.new td { background: var(--accent-soft); } .seg { margin-bottom: 10px; }`,
})
export class ClinicsPage extends SettingsSection {
  about = signal(false);
  list = signal<'A' | 'B'>('A');
  lists: Record<'A' | 'B', { key: number; name: string; added?: boolean }[]> = { A: [], B: [] };
  private next = 0;
  move = move;
  protected fill(s: Settings): void {
    this.lists = { A: s.clinicsA.map(name => ({ key: this.next++, name })), B: s.clinicsB.map(name => ({ key: this.next++, name })) };
  }
  /** A blank row goes without asking. */
  async removeClinic(i: number): Promise<void> {
    const rows = this.lists[this.list()], name = rows[i].name.trim();
    if (name && !await this.ask.ask({ title: `Delete the clinic ${name} from list ${this.list()}?`, message: 'Its rows are no longer counted. The change takes effect when you press Save.', ok: 'Delete', danger: true })) return;
    rows.splice(i, 1);
  }
  private names(l: 'A' | 'B'): string[] { return this.lists[l].map(c => c.name.trim()).filter(Boolean); }
  protected override formState(): unknown { return { A: this.names('A'), B: this.names('B') }; }
  add(): void {
    const c = { key: this.next++, name: '', added: true };
    this.lists[this.list()].push(c);
    setTimeout(() => { const el = document.getElementById('clinic-' + c.key); el?.scrollIntoView({ block: 'center' }); el?.focus(); });
  }
  save(): Promise<void> {
    for (const l of ['A', 'B'] as const) {
      const seen = new Set<string>();
      const dup = this.names(l).find(n => { const k = n.toUpperCase(); if (seen.has(k)) return true; seen.add(k); return false; });
      if (dup) { this.error.set(`List ${l}: "${dup}" is in the list twice.`); this.list.set(l); return Promise.resolve(); }
      if (!this.names(l).length) { this.error.set(`Keep at least one clinic in list ${l}.`); this.list.set(l); return Promise.resolve(); }
    }
    return this.put({ clinicsA: this.names('A'), clinicsB: this.names('B') });
  }
}

@Component({
  selector: 'v-settings-targets',
  imports: [FormsModule, ...ABOUT, ...UI],
  template: `
    <v-page title="Baselines and targets" purpose="Set once for the group; a hospital may override any value. Blank on a hospital = the group's value applies.">
      <ng-container actions>${SCOPE_BAR}<v-about-btn label="How targets are used" [(open)]="about" /></ng-container>
      ${BAR}
      <v-about heading="How baselines and targets are used" [(open)]="about">
        <h3>What they do</h3>
        <ul>
          <li><strong>Target</strong>: decides each KPI's status. A KPI is <em>on target</em> when its value meets the target in its better direction
            (at or above it when higher is better, at or below it when lower is better); otherwise it is <em>off target</em>, with the gap shown. The status colours the KPI cards and the group overview.</li>
          <li><strong>Baseline</strong>: the starting point to compare against. It is shown on the KPI cards and as a line on the Trends charts; no calculation uses it.</li>
          <li>Three targets also set limits in the reports:
            <strong>A3</strong> and <strong>A4</strong> decide which OPD cases appear on the Above-target cases page (1 and 3 days when blank),
            and <strong>C6</strong> sets the "within N min" share shown with the turnover time.</li>
        </ul>
        <h3>Group and hospital values</h3>
        <ul>
          <li>The <strong>Group</strong> values apply to every hospital. Choose a hospital with the buttons above to override any value for it alone; an empty box follows the group's value, shown in grey.</li>
          <li>The group overview colours each hospital against its own target, and the group total against the group's target.</li>
        </ul>
        <h3>When a value is blank</h3>
        <ul>
          <li>No target: the KPI shows "No target set" and is neither on nor off target. Its value is still calculated.</li>
          <li>Monitored KPIs have no better direction, so they take no target.</li>
        </ul>
        <p class="faint">Percentages are entered as percent (80 for 80%), lead times in days, durations in minutes. Saving recalculates the weeks. Baselines and targets can also be loaded from a WDS workbook on the Import page.</p>
      </v-about>
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <p class="muted">@if (scope()) { <strong>{{ scopeName() }}</strong>: the grey value in each box is the group's, which applies while the box is empty. Type a value only where this hospital differs; it is highlighted and kept as this hospital's own. Clear the box to follow the group again. }
            @else { The group's baselines and targets: every hospital uses them unless it overrides one. }</p>
          <table class="tg">
            <thead><tr><th>KPI</th><th>Baseline</th><th>Target</th></tr></thead>
            @for (g of groups; track g) {
              <tbody>
                <tr class="grp"><th colspan="3">{{ groupName(g) }}</th></tr>
                @for (t of of(g); track t.code) {
                  <tr>
                    <td><span class="code">{{ t.code }}</span> {{ t.name }} <span class="faint">({{ unitText(t.unit) }}{{ t.better === 'none' ? ', monitored' : ', ' + t.better + ' is better' }})</span></td>
                    <td>
                      <input type="number" step="any" [(ngModel)]="t.baseline" [class.changed]="changed(t.baseline, t.groupBaseline, t.unit)"
                             [placeholder]="ph(t.groupBaseline, t.unit)" [attr.aria-label]="t.name + ' baseline'" />
                      @if (changed(t.baseline, t.groupBaseline, t.unit)) { <span class="was">group {{ show(t.groupBaseline, t.unit) }}</span> }
                    </td>
                    <td>
                      <input type="number" step="any" [(ngModel)]="t.target" [class.changed]="changed(t.target, t.groupTarget, t.unit)"
                             [placeholder]="ph(t.groupTarget, t.unit)" [disabled]="t.better === 'none'" [attr.aria-label]="t.name + ' target'" />
                      @if (changed(t.target, t.groupTarget, t.unit)) { <span class="was">group {{ show(t.groupTarget, t.unit) }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            }
          </table>
          <p class="faint">Percentages are entered as percent (80 for 80%); lead times in days; durations in minutes. Blank means none@if (scope()) { (the group's applies)}.</p>
          <div class="row">${ACTIONS}</div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES + `
    tr.grp th { padding-top: 14px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--accent-strong); }
    input::placeholder { color: var(--text-3); opacity: .8; }
    input.changed { border-color: var(--warn, #b45309); background: color-mix(in srgb, var(--warn, #b45309) 12%, var(--surface-solid)); font-weight: 600; }
    .was { display: block; font-size: 11.5px; color: var(--text-3); margin-top: 2px; }
    .code { display: inline-block; font-size: 11px; font-weight: 700; padding: 1px 6px; border-radius: 6px; background: var(--accent-soft); color: var(--accent-strong); margin-right: 4px; }
  `,
})
export class TargetsPage extends SettingsSection {
  about = signal(false);
  groupScope = true;
  targets: TargetDto[] = [];
  groups = ['A', 'B', 'C', 'D'];
  groupName = (g: string) => GROUP_NAMES[g] ?? g;
  scopeName = () => this.hospitals.list.value()?.find(h => h.slug === this.scope())?.name ?? '';
  of = (g: string) => this.targets.filter(t => t.group === g);
  filled = (v: unknown) => v !== null && v !== undefined && String(v) !== '';
  unitText = (u: string) => u === '%' ? '%' : u;
  /** For a hospital: the group's value, shown greyed in the empty box. */
  ph = (v: number | null | undefined, unit: string) => !this.scope() ? '' : v === null || v === undefined ? 'none' : String(this.toInput(v, unit));
  show = (v: number | null | undefined, unit: string) => v === null || v === undefined ? 'none' : `${this.toInput(v, unit)}${unit === '%' ? '%' : ''}`;
  /** For a hospital: the box holds a value other than the group's (a blank box follows the group). */
  changed = (v: number | null | string, group: number | null | undefined, unit: string): boolean => {
    if (!this.scope() || !this.filled(v)) return false;
    return this.fromInput(v, unit) !== this.round(group ?? null, unit);
  };
  private round(v: number | null, unit: string): number | null { const i = this.toInput(v, unit); return i === null ? null : this.fromInput(i, unit); }
  /** A hospital's boxes hold only its own overrides; empty boxes show the group's value as a placeholder. */
  protected override formState(): unknown {
    const v = (x: number | null | string | undefined) => x === null || x === undefined || x === '' ? null : Number(x);
    return this.targets.map(t => [t.code, v(t.baseline), v(t.target)]);
  }
  protected fill(s: Settings): void {
    this.targets = s.targets.map(t => ({ ...t, baseline: this.toInput(t.baseline, t.unit), target: this.toInput(t.target, t.unit) }));
  }
  private toInput(v: number | null, unit: string): number | null { return v === null ? null : unit === '%' ? Math.round(v * 10000) / 100 : Math.round(v * 1000) / 1000; }
  private fromInput(v: number | null | string, unit: string): number | null {
    if (v === null || v === undefined || String(v) === '') return null;
    return unit === '%' ? Number(v) / 100 : Number(v);
  }
  /** A hospital keeps only the values that differ from the group's; the rest follow the group. */
  save(): Promise<void> {
    const own = (v: number | null | string, g: number | null | undefined, unit: string) => this.scope() && !this.changed(v, g, unit) ? null : this.fromInput(v, unit);
    return this.put({ targets: this.targets.map(t => ({ ...t, baseline: own(t.baseline, t.groupBaseline, t.unit), target: own(t.target, t.groupTarget, t.unit) })) });
  }
}

/** A category being edited: key is stable while its name changes, so rules follow a rename. */
interface CatRow { key: number; name: string; noShow: boolean; }
/** A rule being edited: cat is a CatRow key, or UNCL. */
interface RuleRow { phrase: string; cat: number | ''; }
const UNCL = -1;

/** The categories and phrase rules of one mapping (rejections or cancellations), saved together. */
abstract class MappingSection extends SettingsSection {
  about = signal(false);
  cats: CatRow[] = [];
  rules: RuleRow[] = [];
  /** The Categories panel: closed until opened from its button in the page header. */
  catsOpen = signal(false);
  UNCL = UNCL; UNCLASSIFIED = UNCLASSIFIED;
  move = move;
  private nextKey = 1;
  protected abstract readonly noun: string;
  protected abstract categoriesOf(s: Settings): CategoryDto[];
  protected abstract rulesOf(s: Settings): RuleDto[];
  protected abstract body(cats: CatRow[], rules: RuleDto[]): Parameters<SettingsSection['put']>[0];

  protected fill(s: Settings): void {
    this.cats = this.categoriesOf(s).map(c => ({ key: this.nextKey++, name: c.name, noShow: c.noShow }));
    const keyOf = (name: string) => name.toLowerCase() === UNCLASSIFIED.toLowerCase() ? UNCL : this.cats.find(c => c.name.toLowerCase() === name.toLowerCase())?.key ?? UNCL;
    this.rules = this.rulesOf(s).map(r => ({ phrase: r.phrase, cat: keyOf(r.category) }));
  }
  rulesIn = (key: number) => this.rules.filter(r => r.cat === key).length;
  protected override formState(): unknown {
    return { cats: this.cats.map(c => [c.name.trim(), c.noShow]), rules: this.rules.map(r => [r.phrase.trim(), r.cat === '' ? '' : this.catName(r.cat)]) };
  }
  addCategory(): void {
    this.cats.push({ key: this.nextKey++, name: '', noShow: false });
    const i = this.cats.length - 1;
    setTimeout(() => document.getElementById('cat-' + i)?.focus());
  }
  async removeCategory(i: number): Promise<void> {
    const c = this.cats[i], n = this.rulesIn(c.key);
    if (c.name.trim() && !await this.ask.ask({ title: `Remove the category “${c.name}”?`,
      message: `${n ? `Its ${n} rule(s) are set to ${UNCLASSIFIED}. ` : ''}${this.noun} that got this category become ${UNCLASSIFIED} unless another rule fits. The change takes effect when you press Save.`,
      ok: 'Remove', danger: true })) return;
    for (const r of this.rules) if (r.cat === c.key) r.cat = UNCL;
    this.cats.splice(i, 1);
  }
  async removeRule(i: number): Promise<void> {
    const r = this.rules[i], phrase = r.phrase.trim();
    if (phrase && !await this.ask.ask({ title: 'Remove this rule?', message: `Text containing “${phrase}” is no longer put under ${this.catName(r.cat) || 'a category'} by this rule. The change takes effect when you press Save.`, ok: 'Remove', danger: true })) return;
    this.rules.splice(i, 1);
  }
  catName = (key: number | '') => key === UNCL ? UNCLASSIFIED : this.cats.find(c => c.key === key)?.name ?? '';
  add(): void {
    this.rules.push({ phrase: '', cat: '' });
    const i = this.rules.length - 1;
    setTimeout(() => { const el = document.getElementById('rule-' + i); el?.scrollIntoView({ block: 'center' }); el?.focus(); });
  }
  save(): Promise<void> {
    const cats = this.cats.map(c => ({ ...c, name: c.name.trim().replace(/\s+/g, ' ') }));
    const fail = (m: string, cat = false) => { if (cat) this.catsOpen.set(true); this.error.set(m); return Promise.resolve(); };
    if (!cats.length) return fail('Keep at least one category.', true);
    if (cats.some(c => !c.name)) return fail('Give every category a name, or remove it.', true);
    if (cats.some(c => c.name.toLowerCase() === UNCLASSIFIED.toLowerCase())) return fail(`${UNCLASSIFIED} is built in: no need to add it.`, true);
    const dupCat = cats.find((c, i) => cats.findIndex(x => x.name.toLowerCase() === c.name.toLowerCase()) !== i);
    if (dupCat) return fail(`The category “${dupCat.name}” is listed twice.`, true);
    const rules = this.rules.map(r => ({ phrase: r.phrase.trim(), cat: r.cat })).filter(r => r.phrase || r.cat !== '');
    const bad = rules.findIndex(r => !r.phrase || r.cat === '');
    if (bad >= 0) return fail(`Rule ${bad + 1}: give it both a phrase and a category, or remove it.`);
    const name = (k: number | '') => k === UNCL ? UNCLASSIFIED : cats.find(c => c.key === k)!.name;
    return this.put(this.body(cats, rules.map(r => ({ phrase: r.phrase, category: name(r.cat) }))));
  }
}

const MAPPING_REJ = `
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        @if (catsOpen()) {
        <section class="card" id="categories" aria-label="Categories">
          <div class="cat-head"><h2>Categories</h2>
            <button class="icon" type="button" (click)="catsOpen.set(false)" aria-label="Close the categories" title="Close">✕</button></div>
          <p class="muted">The split of insurance rejections (B4), in this order on the dashboards. <strong>{{ UNCLASSIFIED }}</strong> is built in: it is what gets no category.
            Rename a category and its rules follow it.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Category</th><th>Rules</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (c of cats; track c.key; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input type="text" [id]="'cat-' + i" [(ngModel)]="c.name" maxlength="100" placeholder="Category name" [attr.aria-label]="'Name of category ' + (i + 1)" /></td>
                  
                  <td class="faint">{{ rulesIn(c.key) }}</td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(cats, i, -1)" [disabled]="first" [attr.aria-label]="'Move category ' + (i + 1) + ' up'" title="Move up">↑</button>
                    <button class="icon" type="button" (click)="move(cats, i, 1)" [disabled]="last" [attr.aria-label]="'Move category ' + (i + 1) + ' down'" title="Move down">↓</button>
                    <button class="icon" type="button" (click)="removeCategory(i)" [attr.aria-label]="'Remove category ' + (i + 1)" title="Remove">✕</button>
                  </td>
                </tr>
              }
              <tr class="faint"><td class="n"></td><td>{{ UNCLASSIFIED }} <span>(built in)</span></td><td>{{ rulesIn(UNCL) }}</td><td></td></tr>
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="addCategory()">Add category</button></div>
        </section>
        }
        <section class="card">
          <h2>Rules</h2>
          <p class="muted">A rule matches when the Last Remark <strong>contains</strong> its phrase (capitals, extra spaces and invisible characters are ignored).
            Rules are tried top to bottom: the first match wins.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Text contains</th><th>Category</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (rule of rules; track $index; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input type="text" [id]="'rule-' + i" [(ngModel)]="rule.phrase" maxlength="200" placeholder="e.g. Need Justification" [attr.aria-label]="'Phrase of rule ' + (i + 1)" /></td>
                  <td>
                    <select [(ngModel)]="rule.cat" [attr.aria-label]="'Category of rule ' + (i + 1)">
                      <option value="" disabled>— choose —</option>
                      @for (c of cats; track c.key) { <option [ngValue]="c.key">{{ c.name || '(no name yet)' }}</option> }
                      <option [ngValue]="UNCL">{{ UNCLASSIFIED }}</option>
                    </select>
                  </td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(rules, i, -1)" [disabled]="first" [attr.aria-label]="'Move rule ' + (i + 1) + ' up'" title="Move up">↑</button>
                    <button class="icon" type="button" (click)="move(rules, i, 1)" [disabled]="last" [attr.aria-label]="'Move rule ' + (i + 1) + ' down'" title="Move down">↓</button>
                    <button class="icon" type="button" (click)="removeRule(i)" [attr.aria-label]="'Remove rule ' + (i + 1)" title="Remove">✕</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="4" class="faint">No rules.</td></tr> }
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="add()">Add rule</button>${ACTIONS}</div>
        </section>
      </v-state>`;
const MAPPING_CX = `
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        @if (catsOpen()) {
        <section class="card" id="categories" aria-label="Categories">
          <div class="cat-head"><h2>Categories</h2>
            <button class="icon" type="button" (click)="catsOpen.set(false)" aria-label="Close the categories" title="Close">✕</button></div>
          <p class="muted">The split of same-day cancellations (B7), in this order on the dashboards. <strong>{{ UNCLASSIFIED }}</strong> is built in: it is what gets no category.
            Rename a category and its rules follow it.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Category</th><th>Patient no-show (D6)</th><th>Rules</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (c of cats; track c.key; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input type="text" [id]="'cat-' + i" [(ngModel)]="c.name" maxlength="100" placeholder="Category name" [attr.aria-label]="'Name of category ' + (i + 1)" /></td>
                  <td><label class="chk"><input type="checkbox" [(ngModel)]="c.noShow" [attr.aria-label]="c.name + ' counts as a patient no-show'" /> counts as no-show</label></td>
                  <td class="faint">{{ rulesIn(c.key) }}</td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(cats, i, -1)" [disabled]="first" [attr.aria-label]="'Move category ' + (i + 1) + ' up'" title="Move up">↑</button>
                    <button class="icon" type="button" (click)="move(cats, i, 1)" [disabled]="last" [attr.aria-label]="'Move category ' + (i + 1) + ' down'" title="Move down">↓</button>
                    <button class="icon" type="button" (click)="removeCategory(i)" [attr.aria-label]="'Remove category ' + (i + 1)" title="Remove">✕</button>
                  </td>
                </tr>
              }
              <tr class="faint"><td class="n"></td><td>{{ UNCLASSIFIED }} <span>(built in)</span></td><td></td><td>{{ rulesIn(UNCL) }}</td><td></td></tr>
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="addCategory()">Add category</button></div>
        </section>
        }
        <section class="card">
          <h2>Rules</h2>
          <p class="muted">A rule matches when the cancellation reason or the specify-reason text <strong>contains</strong> its phrase (capitals, extra spaces and invisible characters are ignored).
            Rules are tried top to bottom: the first match wins.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Text contains</th><th>Category</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (rule of rules; track $index; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input type="text" [id]="'rule-' + i" [(ngModel)]="rule.phrase" maxlength="200" placeholder="e.g. did not come" [attr.aria-label]="'Phrase of rule ' + (i + 1)" /></td>
                  <td>
                    <select [(ngModel)]="rule.cat" [attr.aria-label]="'Category of rule ' + (i + 1)">
                      <option value="" disabled>— choose —</option>
                      @for (c of cats; track c.key) { <option [ngValue]="c.key">{{ c.name || '(no name yet)' }}</option> }
                      <option [ngValue]="UNCL">{{ UNCLASSIFIED }}</option>
                    </select>
                  </td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(rules, i, -1)" [disabled]="first" [attr.aria-label]="'Move rule ' + (i + 1) + ' up'" title="Move up">↑</button>
                    <button class="icon" type="button" (click)="move(rules, i, 1)" [disabled]="last" [attr.aria-label]="'Move rule ' + (i + 1) + ' down'" title="Move down">↓</button>
                    <button class="icon" type="button" (click)="removeRule(i)" [attr.aria-label]="'Remove rule ' + (i + 1)" title="Remove">✕</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="4" class="faint">No rules.</td></tr> }
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="add()">Add rule</button>${ACTIONS}</div>
        </section>
      </v-state>`;

@Component({
  selector: 'v-settings-rules',
  imports: [FormsModule, ...ABOUT, ...UI],
  template: `
    <v-page title="Rejection reason mapping" purpose="The insurance rejection categories, and the rules that give each rejection its category from the Approval Desk &quot;Last Remark&quot;.">
      <ng-container actions>
        <v-about-btn [label]="'Categories (' + (cats.length + 1) + ')'" icon="list" panel="categories" [(open)]="catsOpen" />
        <v-about-btn label="How the mapping is used" [(open)]="about" />
      </ng-container>
      ${BAR}
      <v-about heading="How the rejection mapping is used" [(open)]="about">
        <h3>What it does</h3>
        <p>Every insurance rejection (a Disapproved approval from a list B clinic) gets one of the categories below, or Unclassified. The category is found in this order:</p>
        <ol>
          <li>The rejection reasons sheet of the Approval Desk export (AdmissionRequestNo + Category), when the file has it: the first category whose name the sheet's category contains (e.g. “Policy Issue” → Policy).</li>
          <li>Otherwise, the first rule, top to bottom, whose phrase the Last Remark contains.</li>
          <li>Otherwise, <strong>Unclassified</strong>.</li>
        </ol>
        <p>The category feeds <strong>B4 · Insurance rejection categories</strong> and the Category column of the rejection list. Categories and rules are the same for every hospital.</p>
        <h3>Changing the categories</h3>
        <ul>
          <li>Add, rename and reorder them freely: rules follow a rename. Removing one sets its rules to Unclassified.</li>
          <li>A2, the rejection rate, never changes: the categories only split it, and always add up to it.</li>
        </ul>
        <p class="faint">The Import page checks these rules against the categories chosen by hand in a WDS workbook. The rules themselves are never imported.</p>
      </v-about>
      ${MAPPING_REJ}
    </v-page>
  `,
  styles: STYLES,
})
export class RulesPage extends MappingSection {
  protected readonly noun = 'Rejections';
  protected categoriesOf(s: Settings): CategoryDto[] { return s.rejectionCategories.map(name => ({ name, noShow: false })); }
  protected rulesOf(s: Settings): RuleDto[] { return s.rejectionRules; }
  protected body(cats: CatRow[], rules: RuleDto[]) { return { rejectionCategories: cats.map(c => c.name), rejectionRules: rules }; }
}

@Component({
  selector: 'v-settings-cancellation-rules',
  imports: [FormsModule, ...ABOUT, ...UI],
  template: `
    <v-page title="Cancellation reason mapping" purpose="The same-day cancellation categories, and the rules that give a cancellation its category when the form's reason is free text.">
      <ng-container actions>
        <v-about-btn [label]="'Categories (' + (cats.length + 1) + ')'" icon="list" panel="categories" [(open)]="catsOpen" />
        <v-about-btn label="How the mapping is used" [(open)]="about" />
      </ng-container>
      ${BAR}
      <v-about heading="How the cancellation mapping is used" [(open)]="about">
        <h3>What it does</h3>
        <p>Every same-day cancellation counted in the week gets one of the categories below, or Unclassified, in this order:</p>
        <ol>
          <li>The cancellation reason chosen on the form, when it is one of the categories (capitals and spaces ignored).</li>
          <li>Otherwise, the first rule, top to bottom, whose phrase the cancellation reason contains, then the first whose phrase the specify-reason text contains.</li>
          <li>Otherwise, <strong>Unclassified</strong> (a TO DO in the data checks).</li>
        </ol>
        <p>The category feeds <strong>B7 · Cancellation reasons</strong> and the Category column of the cancellation list.
          Categories marked <strong>counts as no-show</strong> make up <strong>D6 · Patient no-show rate</strong>. A6 and A7 do not change: the categories only split them.</p>
      </v-about>
      ${MAPPING_CX}
    </v-page>
  `,
  styles: STYLES,
})
export class CancellationRulesPage extends MappingSection {
  protected readonly noun = 'Cancellations';
  protected categoriesOf(s: Settings): CategoryDto[] { return s.cancellationCategories; }
  protected rulesOf(s: Settings): RuleDto[] { return s.cancellationRules; }
  protected body(cats: CatRow[], rules: RuleDto[]) {
    return { cancellationCategories: cats.map(c => ({ name: c.name, noShow: c.noShow })), cancellationRules: rules };
  }
}

interface SurgeonForm { index: number | null; displayName: string; reportName: string; specialty: string; employeeNo: string; }

/** The roster as a read-only grid; add and edit in the form on top. Every change is saved at once. */
@Component({
  selector: 'v-settings-surgeons',
  imports: [FormsModule, ...ABOUT, ...UI],
  template: `
    <v-page [title]="'Surgeon roster' + (scopeName() ? ' · ' + scopeName() : '')" purpose="Each hospital's surgeons and the name the reports show for them. It changes no KPI value.">
      <ng-container actions><v-about-btn label="How the roster is used" [(open)]="about" /><button class="btn primary" type="button" (click)="startAdd()" [disabled]="busy() || !!form">Add surgeon</button></ng-container>
      ${BAR}

      <v-about heading="How the roster is used" [(open)]="about">
          <h3>What it does</h3>
          <p>Each hospital has its own roster. Every entry pairs a <strong>Surgeon</strong> name (e.g. "Dr. Hammad Akram") with a <strong>Name in the reports</strong>, which is how the admission and approval files spell that doctor.
            When a week is calculated, each doctor in the files is looked up in the roster:</p>
          <ul>
            <li>If the name matches, the reports show the roster's surgeon name.</li>
            <li>If it doesn't match, the reports show the name exactly as it appears in the file.</li>
          </ul>
          <p>The lookup feeds these places:</p>
          <ol>
            <li><strong>B2 · Doctors by OPD admission requests</strong> on the OPD dashboard.</li>
            <li><strong>Insurance rejection by doctor</strong> and the Doctor column of the rejection list.</li>
            <li>The <strong>above-target lead-time lists</strong> (request → anaesthesia clearance, clearance → OR reservation), which name each case's doctor.</li>
            <li>A data check, <strong>"OPD doctors not on the surgeon roster"</strong>. It is marked INFO and only counts those doctors: their cases count in every total.</li>
          </ol>
          <p>The cancellation sheets don't use the roster: their Surgeon column is shown exactly as the cancellation form has it.</p>
          <h3>If a hospital has no surgeons</h3>
          <ul>
            <li>Every KPI value, total and target status stays the same. Nothing is filtered by the roster.</li>
            <li>The doctor rankings and lists still fill in, with the names as the HIS files spell them, which may be harder to read.</li>
            <li>The "not on the surgeon roster" check counts every OPD doctor in the week. It is information, not an error.</li>
          </ul>
          <p class="faint">Specialty and Employee # are for your reference: they aren't shown in the reports. The order of the list doesn't affect the reports either.</p>
      </v-about>

      @if (form; as f) {
        <section class="card form">
          <h2>{{ f.index === null ? 'Add a surgeon' : 'Edit ' + (surgeons[f.index].displayName || 'surgeon ' + (f.index + 1)) }}</h2>
          <form (submit)="saveForm($event)">
            <div class="fields surgeon">
              <label>Surgeon <input id="s-name" name="name" [(ngModel)]="f.displayName" maxlength="200" required placeholder="e.g. Dr. Hammad Akram" />
                <span class="faint">As shown on the dashboards</span></label>
              <label>Name in the reports <input name="report" [(ngModel)]="f.reportName" maxlength="200" placeholder="e.g. HAMMAD AKRAM MUHAMMAD AKRAM QURESHI" />
                <span class="faint">As the admission and approval files spell the doctor</span></label>
              <label>Specialty <input name="spec" [(ngModel)]="f.specialty" maxlength="200" /></label>
              <label>Employee # <input name="emp" [(ngModel)]="f.employeeNo" maxlength="50" /></label>
            </div>
            <div class="row">
              <button class="btn primary" type="submit" [disabled]="busy()">{{ busy() ? 'Saving…' : f.index === null ? 'Add surgeon' : 'Save' }}</button>
              <button class="btn" type="button" (click)="form = null" [disabled]="busy()">Cancel</button>
            </div>
          </form>
        </section>
      }

      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <div class="tools">
            <input class="search" type="search" [(ngModel)]="query" placeholder="Search name, report name, specialty or employee #" aria-label="Search surgeons" />
            <span class="faint">{{ query.trim() ? shown().length + ' of ' + surgeons.length : surgeons.length }} surgeons · changes are saved at once</span>
          </div>
          <div style="overflow-x:auto">
            <table class="tg roster">
              <thead><tr><th class="n">#</th><th>Surgeon</th><th>Name in the reports</th><th>Specialty</th><th>Employee #</th><th class="act">Actions</th></tr></thead>
              <tbody>
                @for (r of shown(); track r.s; let first = $first, last = $last) {
                  <tr [class.editing]="form?.index === r.i">
                    <td class="n faint">{{ r.i + 1 }}</td>
                    <td><strong>{{ r.s.displayName }}</strong></td>
                    <td class="mono">{{ r.s.reportName || '—' }}</td>
                    <td>{{ r.s.specialty || '—' }}</td>
                    <td class="mono">{{ r.s.employeeNo || '—' }}</td>
                    <td class="act">
                      <button class="icon" type="button" (click)="moveAt(r.i, -1)" [disabled]="busy() || !!query.trim() || r.i === 0" [title]="query.trim() ? 'Clear the search to change the order' : 'Move up'" [attr.aria-label]="'Move ' + r.s.displayName + ' up'">↑</button>
                      <button class="icon" type="button" (click)="moveAt(r.i, 1)" [disabled]="busy() || !!query.trim() || r.i === surgeons.length - 1" [title]="query.trim() ? 'Clear the search to change the order' : 'Move down'" [attr.aria-label]="'Move ' + r.s.displayName + ' down'">↓</button>
                      <button class="icon" type="button" (click)="startEdit(r.i)" [disabled]="busy()" title="Edit" [attr.aria-label]="'Edit ' + r.s.displayName">✎</button>
                      <button class="icon del" type="button" (click)="remove(r.i)" [disabled]="busy()" title="Delete" [attr.aria-label]="'Delete ' + r.s.displayName">✕</button>
                    </td>
                  </tr>
                } @empty { <tr><td colspan="6" class="faint">{{ query.trim() ? 'No surgeon matches the search.' : 'No surgeons: the reports show each doctor as the files spell the name.' }}</td></tr> }
              </tbody>
            </table>
          </div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES + `
    .form { margin-bottom: 14px; }
    .form h2 { margin-top: 0; }
    @media (min-width: 1000px) { .fields.surgeon { grid-template-columns: 2fr 2fr 1.4fr 1fr; } }
    .fields { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 12px 16px; align-items: start; }
    .fields label { display: grid; gap: 4px; align-content: start; font-size: 13px; font-weight: 600; color: var(--text-2); }
    .fields input, .fields select { width: 100%; box-sizing: border-box; }
    .fields label span { font-weight: 400; font-size: 12px; }
    .tools { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-bottom: 10px; }
    .search { width: 340px; max-width: 100%; }
    table.roster { width: 100%; table-layout: auto; }
    table.roster th { white-space: nowrap; }
    table.roster td { vertical-align: middle; }
    table.roster tbody tr:hover td { background: var(--surface-2); }
    table.roster tr.editing td { background: var(--accent-soft); }
    .mono { font-size: 12px; }
    .act { width: 150px; }
    .icon.del:hover:not(:disabled) { border-color: var(--bad); color: var(--bad); }
  `,
})
export class SurgeonsPage extends SettingsSection {
  groupScope = false;
  surgeons: SurgeonDto[] = [];
  constructor() {
    super();
    // The roster belongs to a hospital: the one chosen in the header tabs, as on the dashboards.
    effect(() => {
      const h = this.hospitals.slug();
      if (h && h !== untracked(this.scope)) { this.scope.set(h); this.form = null; this.query = ''; this.error.set(null); this.notice.set(null); }
    });
  }
  form: SurgeonForm | null = null;
  scopeName = computed(() => this.hospitals.list.value()?.find(h => h.slug === this.scope())?.name ?? '');
  /** Whether the "How the roster is used" panel is open. */
  about = signal(false);
  query = '';
  protected fill(s: Settings): void { this.surgeons = s.surgeons.map(x => ({ ...x })); }

  /** The rows matching the search, with their place in the full list. */
  shown(): { s: SurgeonDto; i: number }[] {
    const q = this.query.trim().toLowerCase();
    const all = this.surgeons.map((s, i) => ({ s, i }));
    return q ? all.filter(({ s }) => [s.displayName, s.reportName, s.specialty, s.employeeNo].some(v => v?.toLowerCase().includes(q))) : all;
  }

  startAdd(): void { this.open({ index: null, displayName: '', reportName: '', specialty: '', employeeNo: '' }); }
  startEdit(i: number): void {
    const s = this.surgeons[i];
    this.open({ index: i, displayName: s.displayName, reportName: s.reportName ?? '', specialty: s.specialty ?? '', employeeNo: s.employeeNo ?? '' });
  }
  private open(f: SurgeonForm): void {
    this.form = f; this.error.set(null); this.notice.set(null);
    setTimeout(() => { const el = document.getElementById('s-name') as HTMLInputElement | null; el?.scrollIntoView({ block: 'center' }); el?.focus(); });
  }

  async saveForm(e: Event): Promise<void> {
    e.preventDefault();
    const f = this.form;
    if (!f) return;
    const blank = (v: string) => v.trim() || null;
    const name = f.displayName.trim();
    if (!name) { this.error.set('Give the surgeon a name.'); return; }
    const same = (a: string | null, b: string | null) => !!a && !!b && a.toLowerCase() === b.toLowerCase();
    const other = this.surgeons.find((s, i) => i !== f.index && (same(s.displayName, name) || same(s.reportName, blank(f.reportName))));
    if (other) { this.error.set(`${other.displayName} already has that ${same(other.displayName, name) ? 'name' : 'name in the reports'}.`); return; }
    const row: SurgeonDto = {
      id: f.index === null ? '00000000-0000-0000-0000-000000000000' : this.surgeons[f.index].id,
      displayName: name, reportName: blank(f.reportName), specialty: blank(f.specialty), employeeNo: blank(f.employeeNo),
    };
    const list = [...this.surgeons];
    if (f.index === null) list.push(row); else list[f.index] = row;
    if (await this.saveList(list, f.index === null ? `Added ${name}. The hospital's weeks were recalculated.` : `Saved ${name}. The hospital's weeks were recalculated.`)) this.form = null;
  }

  async moveAt(i: number, by: number): Promise<void> {
    const j = i + by;
    if (j < 0 || j >= this.surgeons.length) return;
    const list = [...this.surgeons];
    [list[i], list[j]] = [list[j], list[i]];
    if (await this.saveList(list, `Moved ${list[j].displayName} to #${j + 1}.`) && this.form?.index === i) this.form.index = j;
  }

  async remove(i: number): Promise<void> {
    const s = this.surgeons[i];
    if (!await this.ask.ask({ title: `Delete ${s.displayName}?`, message: 'They are taken off the surgeon roster. The reports then show them as the files spell the name. Every week is recalculated.', ok: 'Delete', danger: true })) return;
    if (await this.saveList(this.surgeons.filter((_, j) => j !== i), `Deleted ${s.displayName}. The hospital's weeks were recalculated.`)) {
      if (this.form?.index === i) this.form = null;
      else if (this.form?.index != null && this.form.index > i) this.form.index--;
    }
  }

  private async saveList(list: SurgeonDto[], done: string): Promise<boolean> {
    await this.put({ surgeons: list });
    if (this.error()) return false;
    this.notice.set(done);
    return true;
  }
}

interface UserForm { id: string | null; displayName: string; userName: string; role: Role; hospital: string; password: string; }

const ROLE_TEXT: Record<Role, string> = {
  admin: 'Admin', editor: 'Editor', viewer: 'Viewer',
};

/**
 * Settings › Users: the users of the group or of one hospital, chosen with the tabs in the header (?of=<slug>).
 * Group users see every hospital; a hospital's users see only theirs. Roles: admin, editor (hospitals only), viewer.
 */
@Component({
  selector: 'v-settings-users',
  imports: [FormsModule, ...UI],
  template: `
    <v-page [title]="'Users · ' + scopeName()" [purpose]="purpose()">
      <ng-container actions><button class="btn primary" type="button" (click)="startAdd()" [disabled]="!!form">Add {{ of() === 'group' ? 'a group user' : 'a user to ' + scopeName() }}</button></ng-container>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }

      @if (form; as f) {
        <section class="card form">
          <h2>{{ f.id ? 'Edit ' + editing() : 'Add a user' }}</h2>
          <form (submit)="save($event)">
            <div class="fields">
              <label>Full name <input id="u-full" name="full" [(ngModel)]="f.displayName" maxlength="100" required /></label>
              <label>User name <input name="user" [(ngModel)]="f.userName" maxlength="50" autocomplete="off" required />
                <span class="faint">Letters, digits, dot, dash or underscore</span></label>
              <label>Sees
                <select name="hospital" [(ngModel)]="f.hospital" (ngModelChange)="hospitalChanged(f)">
                  <option value="">Group: every hospital</option>
                  @for (h of hospitals.list.value() ?? []; track h.slug) { <option [value]="h.slug">{{ h.name }} only</option> }
                </select></label>
              <label>Role
                <select name="role" [(ngModel)]="f.role">
                  @for (r of roles(f); track r.value) { <option [value]="r.value">{{ r.text }}</option> }
                </select>
                <span class="faint">{{ roleHint(f) }}</span></label>
              <label>Password <input name="pw" type="password" [(ngModel)]="f.password" autocomplete="new-password" [required]="!f.id" />
                <span class="faint">{{ f.id ? 'Leave blank to keep the current password' : 'At least ' + minLength() + ' characters' }}</span></label>
            </div>
            @if (f.id && isMe(f.id)) { <p class="faint">This is you: after saving, sign in again with the new details. You stay a group admin.</p> }
            <div class="row">
              <button class="btn primary" type="submit" [disabled]="busy()">{{ f.id ? 'Save' : 'Add user' }}</button>
              <button class="btn" type="button" (click)="form = null" [disabled]="busy()">Cancel</button>
            </div>
          </form>
        </section>
      }

      <section class="card">
        <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
          <table class="tg">
            <thead><tr><th>Full name</th><th>User name</th><th>Role</th><th>Last sign-in</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (u of shown(); track u.id) {
                <tr>
                  <td>{{ u.displayName }} @if (isMe(u.id)) { <span class="faint">(you)</span> }</td>
                  <td class="mono">{{ u.userName }}</td>
                  <td><span class="role" [class]="'role ' + u.role">{{ roleText(u.role) }}</span></td>
                  <td>{{ u.lastSignInAt ? dmy(u.lastSignInAt) : 'never' }}
                    @if (!u.hasPassword) { <span class="warn">· no password yet</span> }
                    @if (locked(u)) { <span class="warn">· locked until {{ u.lockedUntil!.slice(11, 16) }} UTC</span> }</td>
                  <td class="act">
                    <button class="btn sm" type="button" (click)="startEdit(u)" [disabled]="busy()">Edit</button>
                    <button class="btn sm danger" type="button" (click)="remove(u)" [disabled]="busy() || isMe(u.id)" [title]="isMe(u.id) ? 'You cannot delete yourself' : 'Delete'">Delete</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="5" class="faint">No {{ of() === 'group' ? 'group users' : 'users for ' + scopeName() }} yet.</td></tr> }
            </tbody>
          </table>
          <p class="faint">Editing a user ends their open sessions. Setting a new password also unlocks a locked user. Forgot every admin password? Stop the app and run it once with <code>--reset-admin</code>.</p>
        </v-state>
      </section>
    </v-page>
  `,
  styles: STYLES + `
    .form { margin-bottom: 14px; }
    .fields { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 12px 16px; align-items: start; }
    .fields label { display: grid; gap: 4px; align-content: start; font-size: 13px; font-weight: 600; color: var(--text-2); }
    .fields input, .fields select { width: 100%; box-sizing: border-box; }
    .fields label span { font-weight: 400; font-size: 12px; }
    .act { width: 150px; }
    .btn.sm { padding: 4px 10px; font-size: 12px; }
    .btn.danger { color: var(--bad); }
    .warn { color: var(--warn, #b45309); font-size: 12px; }
    .role { display: inline-block; padding: 2px 10px; border-radius: 999px; font-size: 12px; font-weight: 600; background: var(--surface-2); color: var(--text-2); }
    .role.admin { background: var(--accent-soft); color: var(--accent-strong); }
    .role.editor { background: color-mix(in srgb, var(--good, #16a34a) 14%, transparent); color: var(--good, #15803d); }
  `,
})
export class UsersPage {
  private api = inject(Api);
  private ask = inject(Confirm);
  private auth = inject(Auth);
  private route = inject(ActivatedRoute);
  hospitals = inject(HospitalStore);
  private version = signal(0);
  res = apiResource<UserDto[]>(() => { this.version(); return 'users'; });
  /** The tab in the header: 'group' or a hospital's slug. */
  of = toSignal(this.route.queryParamMap.pipe(map(q => q.get('of') ?? 'group')), { initialValue: 'group' });
  shown = computed(() => (this.res.value() ?? []).filter(u => (u.hospital ?? 'group') === this.of())
    .sort((a, b) => ROLE_ORDER[a.role as Role] - ROLE_ORDER[b.role as Role] || a.userName.localeCompare(b.userName)));
  scopeName = computed(() => this.of() === 'group' ? 'Group' : this.hospitals.list.value()?.find(h => h.slug === this.of())?.name ?? this.of());
  purpose = computed(() => this.of() === 'group'
    ? 'Group users see every hospital and the group overview. Admin: everything, including Settings and users. Viewer: reads only.'
    : `${this.scopeName()} users see only ${this.scopeName()}: no hospital tabs, no group overview. Admin: its weeks and its own settings. Editor: adds weeks and changes the weeks they added. Viewer: reads only.`);
  minLength = signal(10);
  form: UserForm | null = null;
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  dmy = dmy;
  roleText = (r: string) => ROLE_TEXT[r as Role] ?? r;

  constructor() {
    void this.auth.status().then(s => this.minLength.set(s.minPasswordLength ?? 10)).catch(() => undefined);
    // Another tab: close the form and the messages of the one before.
    effect(() => { this.of(); this.form = null; this.error.set(null); this.notice.set(null); });
  }

  isMe(id: string): boolean { return this.res.value()?.find(u => u.id === id)?.userName === this.auth.user()?.userName; }
  editing(): string { return this.res.value()?.find(u => u.id === this.form?.id)?.userName ?? ''; }
  locked(u: UserDto): boolean { return !!u.lockedUntil && new Date(u.lockedUntil + (u.lockedUntil.endsWith('Z') ? '' : 'Z')) > new Date(); }

  roles(f: UserForm): { value: Role; text: string }[] {
    return f.hospital
      ? [{ value: 'admin', text: 'Admin' }, { value: 'editor', text: 'Editor' }, { value: 'viewer', text: 'Viewer' }]
      : [{ value: 'admin', text: 'Admin' }, { value: 'viewer', text: 'Viewer' }];
  }
  roleHint(f: UserForm): string {
    const where = f.hospital ? this.hospitals.list.value()?.find(h => h.slug === f.hospital)?.name ?? 'the hospital' : 'every hospital';
    switch (f.role) {
      case 'admin': return f.hospital ? `All weeks of ${where}, and its OR sessions, roster and target overrides.` : 'Everything: every hospital, all Settings and users.';
      case 'editor': return `Adds weeks to ${where} and changes the weeks they added.`;
      default: return `Reads the dashboards of ${where}; changes nothing.`;
    }
  }
  /** Editor is for hospital users only. */
  hospitalChanged(f: UserForm): void { if (!f.hospital && f.role === 'editor') f.role = 'viewer'; }

  startAdd(): void { this.open({ id: null, displayName: '', userName: '', role: 'viewer', hospital: this.of() === 'group' ? '' : this.of(), password: '' }); }
  startEdit(u: UserDto): void { this.open({ id: u.id, displayName: u.displayName, userName: u.userName, role: u.role as Role, hospital: u.hospital ?? '', password: '' }); }
  private open(f: UserForm): void {
    this.form = f; this.error.set(null); this.notice.set(null);
    setTimeout(() => document.getElementById('u-full')?.focus());
  }

  async save(e: Event): Promise<void> {
    e.preventDefault();
    const f = this.form;
    if (!f) return;
    if (!f.displayName.trim() || !f.userName.trim()) { this.error.set('Give the full name and the user name.'); return; }
    if (!f.id && f.password.length < this.minLength()) { this.error.set(`The password needs at least ${this.minLength()} characters.`); return; }
    const me = f.id !== null && this.isMe(f.id);
    const body = { displayName: f.displayName.trim(), userName: f.userName.trim(), role: f.role, hospital: f.hospital || null, password: f.password || null };
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      if (f.id) await firstValueFrom(this.api.put<UserDto>(`users/${f.id}`, body));
      else await firstValueFrom(this.api.post<UserDto>('users', body));
      this.form = null;
      if (me) { await this.auth.logout(); return; }
      const where = body.hospital ? this.hospitals.list.value()?.find(h => h.slug === body.hospital)?.name ?? body.hospital : 'Group';
      const moved = (body.hospital ?? 'group') !== this.of() ? ` They are now under ${where}.` : '';
      this.notice.set((f.id ? `Saved ${body.userName}.` : `Added ${body.userName}. They can sign in now.`) + moved);
      this.version.update(v => v + 1);
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }

  async remove(u: UserDto): Promise<void> {
    if (!await this.ask.ask({ title: `Delete the user ${u.userName}?`, message: `${u.displayName} can no longer sign in.`, ok: 'Delete user', danger: true })) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      await firstValueFrom(this.api.delete(`users/${u.id}`));
      if (this.form?.id === u.id) this.form = null;
      this.notice.set(`Deleted ${u.userName}.`);
      this.version.update(v => v + 1);
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }
}

const ROLE_ORDER: Record<Role, number> = { admin: 0, editor: 1, viewer: 2 };

interface HospitalForm { slug: string; name: string; rooms: string; start: string; end: string; days: boolean[]; }
const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

/** The three hospitals: their names and OR sessions (rooms × session hours × working days = the staffed time of C13 OR utilisation). */
@Component({
  selector: 'v-settings-hospitals',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Hospitals" purpose="Each hospital has its own weeks and dashboards; the KPIs and their rules are the same for all. The OR sessions here give OR utilisation (C13).">
      @if (auth.isGroupAdmin()) {
        <ng-container actions><button class="btn danger" type="button" (click)="openClear()" [disabled]="busy()">Delete settings…</button></ng-container>
      }
      <dialog #clearDlg class="clear" (cancel)="$event.preventDefault(); closeClear()" (click)="clearOutside($event)" aria-labelledby="clear-title">
        @if (clear(); as c) {
          <form (submit)="$event.preventDefault(); runClear()">
            <h2 id="clear-title">Delete settings</h2>
            <p>Deletes the settings you tick, for <strong>every hospital</strong>: the clinic lists and the rejection mapping are shared by all,
              and baselines, targets and rosters are cleared for the group and each hospital. Every week is then recalculated with what is left.</p>
            <p class="keep">Nothing else changes: the hospitals, their names and OR sessions, the users and the uploaded weeks all stay.
              You can enter the settings again on their pages, or load them from a WDS workbook on the Import page. This cannot be undone.</p>

            <fieldset>
              <legend>What to delete</legend>
              <label class="all"><input type="checkbox" name="all" [checked]="allTicked()" [indeterminate]="someTicked() && !allTicked()" (change)="tickAll($any($event.target).checked)" /> Select all</label>
              @for (o of CLEAR_OPTIONS; track o.key) {
                <label class="opt" [class.on]="c.pick[o.key]">
                  <input type="checkbox" [name]="o.key" [(ngModel)]="c.pick[o.key]" />
                  <span>
                    <span class="head"><strong>{{ o.title }}</strong> <span class="count">{{ countText(o.key) }}</span></span>
                    <span class="what">{{ o.what }}</span>
                    <span class="then">{{ o.then }}</span>
                  </span>
                </label>
              }
            </fieldset>

            <label class="type"><span>Type <strong>DELETE</strong> to confirm</span>
              <input type="text" name="typed" autocomplete="off" spellcheck="false" [(ngModel)]="c.typed" /></label>
            @if (c.error) { <p class="notice bad" role="alert">{{ c.error }}</p> }
            <div class="actions">
              <button class="btn" type="button" (click)="closeClear()" [disabled]="busy()">Cancel</button>
              <button class="btn ok" type="submit" [disabled]="busy() || !someTicked() || c.typed.trim().toUpperCase() !== 'DELETE'">
                {{ busy() ? 'Deleting…' : 'Delete ' + tickedCount() + ' setting(s)' }}</button>
            </div>
          </form>
        }
      </dialog>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }
      <v-state [loading]="store.list.isLoading() && !store.list.value()" [error]="store.list.error()">
        <div class="grid two">
          @for (f of forms; track f.slug) {
            <section class="card">
              <form (submit)="save($event, f)">
                <h2>{{ f.name || f.slug }} <span class="faint">· {{ weeks(f.slug) }} week(s)</span></h2>
                <div class="fields">
                  <label>Name <input [name]="f.slug + '-n'" [(ngModel)]="f.name" maxlength="100" required [disabled]="!auth.isGroupAdmin()"
                    [title]="auth.isGroupAdmin() ? '' : 'Only a group admin can rename a hospital'" /></label>
                  <label class="wide">OR rooms <input [name]="f.slug + '-r'" [(ngModel)]="f.rooms" placeholder="e.g. OR 1, OR 2, OR 3, OR 4" />
                    <span class="faint">Separated by commas, as the admissions file names them (Room Name). Rooms not listed still count in every other KPI.</span></label>
                  <label>Session start <input type="time" [name]="f.slug + '-s'" [(ngModel)]="f.start" /></label>
                  <label>Session end <input type="time" [name]="f.slug + '-e'" [(ngModel)]="f.end" /></label>
                </div>
                <fieldset class="days">
                  <legend>Working days</legend>
                  @for (d of DAYS; track d; let i = $index) {
                    <label><input type="checkbox" [name]="f.slug + '-d' + i" [(ngModel)]="f.days[i]" /> {{ d }}</label>
                  }
                </fieldset>
                <p class="faint">Staffed time per week: {{ staffed(f) }}</p>
                <div class="row">
                  <button class="btn primary" type="submit" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Save ' + (f.name || 'hospital') }}</button>
                  @if (auth.isAdmin() && weeks(f.slug)) {
                    <button class="btn danger" type="button" (click)="deleteWeeks(f)" [disabled]="busy()">Delete all {{ weeks(f.slug) }} week(s)</button>
                  }
                </div>
              </form>
            </section>
          }
        </div>
      </v-state>
    </v-page>
  `,
  styles: `
    form { display: grid; gap: 12px; justify-items: start; }
    form h2 { margin: 0; }
    .fields { display: grid; grid-template-columns: 1fr 1fr; gap: 10px 14px; width: 100%; }
    .fields label { display: grid; gap: 4px; font-size: 13px; font-weight: 600; color: var(--text-2); }
    .fields label span { font-weight: 400; font-size: 12px; }
    .fields .wide { grid-column: 1 / -1; }
    .fields input { width: 100%; box-sizing: border-box; }
    .days { display: flex; gap: 12px; flex-wrap: wrap; border: 1px solid var(--border); border-radius: var(--radius-sm); padding: 8px 12px; margin: 0; }
    .days legend { font-size: 13px; font-weight: 600; padding: 0 4px; color: var(--text-2); }
    .days label { display: inline-flex; align-items: center; gap: 4px; font-size: 13px; }
    form > p { margin: 0; }
    .row { display: flex; gap: 10px; flex-wrap: wrap; }
    .btn.danger { color: var(--bad); border-color: color-mix(in srgb, var(--bad) 45%, var(--border)); }
    .btn.danger:hover:not(:disabled) { background: var(--bad); border-color: var(--bad); color: #fff; }

    dialog.clear { padding: 0; border: 1px solid var(--border); border-radius: var(--radius); background: var(--surface-solid); color: var(--text);
                   box-shadow: var(--shadow-lg); width: min(980px, calc(100vw - 32px)); max-height: calc(100vh - 32px); overflow-y: auto; }
    dialog.clear::backdrop { background: rgba(15, 23, 42, .45); backdrop-filter: blur(2px); }
    dialog.clear form { display: grid; gap: 12px; padding: 20px; justify-items: stretch; }
    dialog.clear h2 { margin: 0; font-size: 17px; color: var(--bad); }
    dialog.clear p { margin: 0; font-size: 13.5px; line-height: 1.5; color: var(--text-2); }
    dialog.clear .keep { padding: 8px 10px; border-radius: var(--radius-sm); background: var(--surface-2); }
    dialog.clear fieldset { border: 1px solid var(--border); border-radius: var(--radius-sm); margin: 0; padding: 6px 12px 10px;
                            display: grid; grid-template-columns: 1fr 1fr; gap: 4px 12px; }
    dialog.clear .all { grid-column: 1 / -1; }
    @media (max-width: 760px) { dialog.clear fieldset { grid-template-columns: 1fr; } }
    dialog.clear legend { font-size: 13px; font-weight: 600; color: var(--text-2); padding: 0 4px; }
    dialog.clear .all { display: flex; align-items: center; gap: 8px; font-size: 13px; font-weight: 600; padding: 6px 0; border-bottom: 1px solid var(--border); }
    dialog.clear .opt { display: grid; grid-template-columns: auto 1fr; gap: 10px; align-items: start; padding: 8px; border-radius: var(--radius-sm); cursor: pointer; }
    dialog.clear .opt input { margin-top: 3px; }
    dialog.clear .opt.on { background: color-mix(in srgb, var(--bad) 8%, transparent); }
    dialog.clear .opt > span { display: grid; gap: 2px; font-size: 13px; }
    dialog.clear .count { color: var(--text-3); font-weight: 400; margin-left: 6px; }
    dialog.clear .what { color: var(--text-2); }
    dialog.clear .then { color: var(--text-3); font-size: 12.5px; }
    dialog.clear .type { display: grid; gap: 6px; font-size: 13px; color: var(--text-2); max-width: 360px; }
    dialog.clear .type input { width: 100%; box-sizing: border-box; }
    dialog.clear .actions { display: flex; justify-content: flex-end; gap: 10px; }
    dialog.clear .ok { background: var(--bad); border-color: transparent; color: #fff; }
    dialog.clear .ok:disabled { opacity: .5; cursor: not-allowed; }
  `,
})
export class HospitalsPage {
  private api = inject(Api);
  private ask = inject(Confirm);
  auth = inject(Auth);
  store = inject(HospitalStore);
  private weeksStore = inject(WeekStore);
  DAYS = DAYS;
  forms: HospitalForm[] = [];
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);

  constructor() {
    this.store.refresh();
    effect(() => { const l = this.store.list.value(); if (l) this.forms = l.map(h => this.form(h)); });
  }

  private form(h: HospitalDto): HospitalForm {
    return { slug: h.slug, name: h.name, rooms: h.orRooms.join(', '), start: h.sessionStart ?? '', end: h.sessionEnd ?? '', days: DAYS.map((_, i) => h.workingDays.includes(i)) };
  }
  weeks(slug: string): number { return this.store.list.value()?.find(h => h.slug === slug)?.weeks ?? 0; }
  private rooms(f: HospitalForm): string[] { return f.rooms.split(',').map(r => r.trim()).filter(Boolean); }
  staffed(f: HospitalForm): string {
    const rooms = this.rooms(f).length, days = f.days.filter(Boolean).length;
    if (!rooms || !f.start || !f.end || !days) return 'not set — OR utilisation shows no data.';
    const [sh, sm] = f.start.split(':').map(Number), [eh, em] = f.end.split(':').map(Number);
    const mins = (eh * 60 + em) - (sh * 60 + sm);
    if (mins <= 0) return 'the session must end after it starts.';
    return `${rooms} room(s) × ${formatHours(mins)} × ${days} day(s) = ${(rooms * mins * days).toLocaleString()} minutes`;
  }

  // ── Delete settings (group admin): pick what to clear for every hospital, type DELETE, then every week is recalculated ──
  CLEAR_OPTIONS = CLEAR_OPTIONS;
  private clearDlg = viewChild.required<ElementRef<HTMLDialogElement>>('clearDlg');
  clear = signal<ClearForm | null>(null);
  counts = signal<SettingsCounts | null>(null);
  /** Re-read after a checkbox changes: the form object is mutated by ngModel. */
  private ticks = signal(0);
  tickedCount = computed(() => { this.ticks(); const c = this.clear(); return c ? CLEAR_OPTIONS.filter(o => c.pick[o.key]).length : 0; });
  someTicked = computed(() => this.tickedCount() > 0);
  allTicked = computed(() => this.tickedCount() === CLEAR_OPTIONS.length);

  async openClear(): Promise<void> {
    this.error.set(null); this.notice.set(null); this.counts.set(null);
    this.clear.set({ pick: { clinics: false, targets: false, rejectionRules: false, cancellationRules: false, surgeons: false }, typed: '', error: null });
    this.clearDlg().nativeElement.showModal();
    // ngModel changes the ticks without a signal: watch the form's change events to refresh the button.
    this.clearDlg().nativeElement.onchange = () => this.ticks.update(v => v + 1);
    try { this.counts.set(await firstValueFrom(this.api.get<SettingsCounts>('kpi/settings/counts'))); } catch { /* the counts are only shown */ }
  }
  /** A click on the backdrop lands on the dialog itself. (Returns nothing: a false return would cancel every click inside.) */
  clearOutside(e: MouseEvent): void { if (e.target === this.clearDlg().nativeElement) this.closeClear(); }
  closeClear(): void { if (this.busy()) return; this.clear.set(null); this.clearDlg().nativeElement.close(); }
  tickAll(on: boolean): void {
    const c = this.clear();
    if (!c) return;
    for (const o of CLEAR_OPTIONS) c.pick[o.key] = on;
    this.ticks.update(v => v + 1);
  }
  countText(key: ClearKey): string {
    const n = this.counts();
    if (!n) return '';
    switch (key) {
      case 'clinics': return `· ${n.clinicsA} in list A, ${n.clinicsB} in list B`;
      case 'targets': return `· ${n.targets} KPI(s) set for the group, ${n.overrides} hospital override(s)`;
      case 'rejectionRules': return `· ${n.rejectionRules} rule(s)`;
      case 'cancellationRules': return `· ${n.cancellationRules} rule(s)`;
      case 'surgeons': return `· ${n.surgeons} surgeon(s) across the hospitals`;
    }
  }

  async runClear(): Promise<void> {
    const c = this.clear();
    if (!c || !this.someTicked() || c.typed.trim().toUpperCase() !== 'DELETE') return;
    this.busy.set(true); c.error = null;
    try {
      await firstValueFrom(this.api.post('kpi/settings/clear', c.pick));
      const done = CLEAR_OPTIONS.filter(o => c.pick[o.key]).map(o => o.title.toLowerCase());
      this.busy.set(false);
      this.closeClear();
      this.notice.set(`Deleted the ${done.join(', ')} for every hospital. Every week was recalculated.`);
      this.store.refresh(); this.weeksStore.refresh();
    } catch (err) {
      c.error = toApiError(err).message;
      this.clear.set({ ...c });
      this.busy.set(false);
    }
  }

  async save(e: Event, f: HospitalForm): Promise<void> {
    e.preventDefault();
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      const h = await firstValueFrom(this.api.put<HospitalDto>(`hospitals/${f.slug}`, {
        name: f.name, orRooms: this.rooms(f), sessionStart: f.start || null, sessionEnd: f.end || null,
        workingDays: f.days.map((on, i) => on ? i : -1).filter(i => i >= 0),
      }));
      this.notice.set(`Saved ${h.name}. Its weeks were recalculated.`);
      this.store.refresh(); this.weeksStore.refresh();
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }

  /** Every week of the hospital, with its patient rows and uploaded files. The hospital and its settings stay. */
  async deleteWeeks(f: HospitalForm): Promise<void> {
    const name = this.store.list.value()?.find(h => h.slug === f.slug)?.name ?? f.slug, n = this.weeks(f.slug);
    if (!await this.ask.ask({
      title: `Delete all ${n} week(s) of ${name}?`,
      message: `Every week of ${name} is deleted: its uploaded files, patient rows and results, so its dashboards, trends and data checks become empty. `
        + `${name} itself, its OR sessions, surgeon roster, target overrides and users stay. This cannot be undone.`,
      ok: 'Delete all weeks', danger: true, typeToConfirm: name,
    })) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      const r = await firstValueFrom(this.api.delete<{ deleted: number }>(`hospitals/${f.slug}/weeks`));
      this.notice.set(`Deleted ${r.deleted} week(s) of ${name}.`);
      this.store.refresh(); this.weeksStore.refresh();
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }
}

type ClearKey = 'clinics' | 'targets' | 'rejectionRules' | 'cancellationRules' | 'surgeons';
interface ClearForm { pick: Record<ClearKey, boolean>; typed: string; error: string | null; }
interface SettingsCounts { clinicsA: number; clinicsB: number; targets: number; overrides: number; rejectionRules: number; surgeons: number; cancellationRules: number; }

/** The Delete settings choices: what each clears, and what the KPIs do without it. */
const CLEAR_OPTIONS: { key: ClearKey; title: string; what: string; then: string }[] = [
  { key: 'clinics', title: 'Clinics',
    what: 'Empties clinic lists A (admission requests) and B (Approval Desk), shared by every hospital.',
    then: 'With no clinic in scope, no admission request or approval counts: the OPD, ER, booking and insurance KPIs show no data until clinics are added again.' },
  { key: 'targets', title: 'Baselines and targets',
    what: "Clears the group's baseline and target of every KPI, and every hospital's own values.",
    then: 'KPIs still calculate their values but show "No target set": neither on nor off target, and no baseline line on the Trends charts. The Above-target lists fall back to 1 and 3 days.' },
  { key: 'rejectionRules', title: 'Rejection mapping',
    what: 'Deletes every rule that gives an insurance rejection its category from the Last Remark. The categories stay.',
    then: 'Rejections become Unclassified, unless the Approval Desk export has its rejection reasons sheet. A2, the rejection rate, does not change; only its breakdown (B4) does.' },
  { key: 'cancellationRules', title: 'Cancellation mapping',
    what: 'Deletes every rule that gives a same-day cancellation its category from free text. The categories stay.',
    then: 'A cancellation whose reason on the form is not a category becomes Unclassified. A6 and A7 do not change; the breakdown (B7) and the no-show rate (D6) may.' },
  { key: 'surgeons', title: 'Surgeon rosters',
    what: "Deletes every hospital's surgeon roster.",
    then: 'No KPI value changes. Doctor rankings and lists show names as the HIS files spell them, and the "not on the surgeon roster" check lists every OPD doctor.' },
];

function formatHours(mins: number): string { const h = Math.floor(mins / 60), m = mins % 60; return m ? `${h} h ${m} min` : `${h} h`; }
