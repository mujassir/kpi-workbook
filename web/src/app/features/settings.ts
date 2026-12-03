import { Component, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { Auth, toApiError } from '../core/auth';
import { REJECTION_CATEGORIES, RuleDto, Settings, SurgeonDto, TargetDto, UserDto } from '../core/models';
import { apiResource } from '../core/resource';
import { WeekStore } from '../core/week';
import { dmy } from '../shared/kpi';
import { Confirm } from '../shared/confirm';
import { UI } from '../shared/ui';

/** Shared by the four settings pages: load, and save one section (the server recalculates every week). */
abstract class SettingsSection {
  protected api = inject(Api);
  protected ask = inject(Confirm);
  private store = inject(WeekStore);
  res = apiResource<Settings>(() => 'kpi/settings');
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  protected abstract fill(s: Settings): void;

  constructor() { effect(() => { const s = this.res.value(); if (s) this.fill(s); }); }

  protected async put(body: Partial<Record<'clinics' | 'targets' | 'surgeons' | 'rejectionRules', unknown>>): Promise<void> {
    await this.call(() => firstValueFrom(this.api.put<Settings>('kpi/settings', body)), 'Saved. Every week was recalculated.');
  }

  private async call(fn: () => Promise<Settings>, done: string): Promise<void> {
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try { this.fill(await fn()); this.notice.set(done); this.store.refresh(); }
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
  .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
`;

function move<T>(list: T[], i: number, by: number): void {
  const j = i + by;
  if (j < 0 || j >= list.length) return;
  [list[i], list[j]] = [list[j], list[i]];
}

@Component({
  selector: 'v-settings-clinics',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Clinics" purpose="The surgical clinics in scope, for both the admission and the approval files. Rows of other clinics are left out of every KPI.">
      <ng-container actions><button class="btn primary" type="button" (click)="add()" [disabled]="busy()">Add clinic</button></ng-container>
      ${BAR}
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <p class="muted">Spelled as the admission export writes Clinic Name. Approval Desk names such as "3-OB-GYNE" are matched without the number.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Clinic</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (c of clinics; track c.key; let i = $index, first = $first, last = $last) {
                <tr [class.new]="c.added">
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input [id]="'clinic-' + c.key" [(ngModel)]="c.name" maxlength="200" placeholder="Clinic name as in the export" [attr.aria-label]="'Clinic ' + (i + 1)" /></td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(clinics, i, -1)" [disabled]="first" title="Move up" [attr.aria-label]="'Move clinic ' + (i + 1) + ' up'">↑</button>
                    <button class="icon" type="button" (click)="move(clinics, i, 1)" [disabled]="last" title="Move down" [attr.aria-label]="'Move clinic ' + (i + 1) + ' down'">↓</button>
                    <button class="icon" type="button" (click)="removeClinic(i)" title="Delete" [attr.aria-label]="'Delete clinic ' + (i + 1)">✕</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="3" class="faint">No clinics. Add at least one.</td></tr> }
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="add()">Add clinic</button>${ACTIONS}<span class="faint">{{ count() }} clinics · changes apply when you save</span></div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES + ` tr.new td { background: var(--accent-soft); }`,
})
export class ClinicsPage extends SettingsSection {
  clinics: { key: number; name: string; added?: boolean }[] = [];
  private next = 0;
  move = move;
  protected fill(s: Settings): void { this.clinics = s.clinics.map(name => ({ key: this.next++, name })); }
  /** A blank row goes without asking. */
  async removeClinic(i: number): Promise<void> {
    const name = this.clinics[i].name.trim();
    if (name && !await this.ask.ask({ title: `Delete the clinic ${name}?`, message: 'Its requests are no longer counted under this clinic. The change takes effect when you press Save.', ok: 'Delete', danger: true })) return;
    this.clinics.splice(i, 1);
  }
  count(): number { return this.list().length; }
  private list(): string[] { return this.clinics.map(c => c.name.trim()).filter(Boolean); }
  add(): void {
    const c = { key: this.next++, name: '', added: true };
    this.clinics.push(c);
    setTimeout(() => { const el = document.getElementById('clinic-' + c.key); el?.scrollIntoView({ block: 'center' }); el?.focus(); });
  }
  save(): Promise<void> {
    const seen = new Set<string>();
    const dup = this.list().find(n => { const k = n.toUpperCase(); if (seen.has(k)) return true; seen.add(k); return false; });
    if (dup) { this.error.set(`"${dup}" is in the list twice.`); return Promise.resolve(); }
    return this.put({ clinics: this.list() });
  }
}

@Component({
  selector: 'v-settings-targets',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Baselines and targets" purpose="Each KPI's baseline (Rayyan H1 2026) and target: the KPI cards and trends compare the week with them.">
      ${BAR}
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <table class="tg">
            <thead><tr><th>KPI</th><th>Baseline</th><th>Target</th></tr></thead>
            <tbody>
              @for (t of targets; track t.code) {
                <tr>
                  <td>{{ t.code.replace('K', '') }}. {{ t.name }} <span class="faint">({{ t.unit === '%' ? '%' : 'days' }}, {{ t.better }} is better)</span></td>
                  <td><input type="number" step="any" [(ngModel)]="t.baseline" [attr.aria-label]="t.name + ' baseline'" /></td>
                  <td><input type="number" step="any" [(ngModel)]="t.target" [attr.aria-label]="t.name + ' target'" /></td>
                </tr>
              }
            </tbody>
          </table>
          <p class="faint">Percentages are entered as percent (80 for 80%); lead times in days. Blank means none.</p>
          <div class="row">${ACTIONS}</div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES,
})
export class TargetsPage extends SettingsSection {
  targets: TargetDto[] = [];
  protected fill(s: Settings): void {
    this.targets = s.targets.map(t => ({ ...t, baseline: this.toInput(t.baseline, t.unit), target: this.toInput(t.target, t.unit) }));
  }
  private toInput(v: number | null, unit: string): number | null { return v === null ? null : unit === '%' ? Math.round(v * 10000) / 100 : Math.round(v * 1000) / 1000; }
  private fromInput(v: number | null | string, unit: string): number | null {
    if (v === null || v === undefined || String(v) === '') return null;
    return unit === '%' ? Number(v) / 100 : Number(v);
  }
  save(): Promise<void> {
    return this.put({ targets: this.targets.map(t => ({ ...t, baseline: this.fromInput(t.baseline, t.unit), target: this.fromInput(t.target, t.unit) })) });
  }
}

@Component({
  selector: 'v-settings-rules',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Rejection reason mapping" purpose="Gives each insurance rejection its category from the Approval Desk &quot;Last Remark&quot;.">
      <ng-container actions><button class="btn primary" type="button" (click)="add()" [disabled]="busy()">Add rule</button></ng-container>
      ${BAR}
      <v-state [loading]="res.isLoading() && !res.value()" [error]="res.error()">
        <section class="card">
          <p class="muted">A rule matches when the remark <strong>contains</strong> its phrase (capitals, extra spaces and invisible characters are ignored).
            Rules are tried top to bottom: the first match wins. Remarks no rule matches stay uncategorised.</p>
          <table class="tg">
            <thead><tr><th class="n">#</th><th>Last Remark contains</th><th>Category</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (rule of rules; track $index; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="n faint">{{ i + 1 }}</td>
                  <td><input type="text" [(ngModel)]="rule.phrase" maxlength="200" placeholder="e.g. Need Justification" [attr.aria-label]="'Phrase of rule ' + (i + 1)" /></td>
                  <td>
                    <select [(ngModel)]="rule.category" [attr.aria-label]="'Category of rule ' + (i + 1)">
                      <option value="" disabled>— choose —</option>
                      @for (c of CATEGORIES; track c) { <option [value]="c">{{ c }}</option> }
                    </select>
                  </td>
                  <td class="act">
                    <button class="icon" type="button" (click)="move(rules, i, -1)" [disabled]="first" [attr.aria-label]="'Move rule ' + (i + 1) + ' up'" title="Move up">↑</button>
                    <button class="icon" type="button" (click)="move(rules, i, 1)" [disabled]="last" [attr.aria-label]="'Move rule ' + (i + 1) + ' down'" title="Move down">↓</button>
                    <button class="icon" type="button" (click)="removeRule(i)" [attr.aria-label]="'Remove rule ' + (i + 1)" title="Remove">✕</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="4" class="faint">No rules: every rejection stays uncategorised.</td></tr> }
            </tbody>
          </table>
          <div class="row"><button class="btn" type="button" (click)="add()">Add rule</button>${ACTIONS}</div>
        </section>
      </v-state>
    </v-page>
  `,
  styles: STYLES,
})
export class RulesPage extends SettingsSection {
  CATEGORIES = REJECTION_CATEGORIES;
  rules: RuleDto[] = [];
  move = move;
  protected fill(s: Settings): void { this.rules = s.rejectionRules.map(r => ({ ...r })); }
  /** A blank row goes without asking. */
  async removeRule(i: number): Promise<void> {
    const r = this.rules[i], phrase = r.phrase.trim();
    if ((phrase || r.category) && !await this.ask.ask({ title: 'Remove this rule?', message: `Rejections containing “${phrase || '(no phrase)'}” are no longer put under ${r.category || 'a category'} by this rule. The change takes effect when you press Save.`, ok: 'Remove', danger: true })) return;
    this.rules.splice(i, 1);
  }
  add(): void {
    this.rules.push({ phrase: '', category: '' });
    const i = this.rules.length - 1;
    setTimeout(() => { const el = document.getElementById('rule-' + i); el?.scrollIntoView({ block: 'center' }); el?.focus(); });
  }
  save(): Promise<void> {
    const rules = this.rules.map(r => ({ phrase: r.phrase.trim(), category: r.category })).filter(r => r.phrase || r.category);
    const bad = rules.findIndex(r => !r.phrase || !r.category);
    if (bad >= 0) { this.error.set(`Rule ${bad + 1}: give it both a phrase and a category, or remove it.`); return Promise.resolve(); }
    return this.put({ rejectionRules: rules });
  }
}

interface SurgeonForm { index: number | null; displayName: string; reportName: string; specialty: string; employeeNo: string; }

/** The roster as a read-only grid; add and edit in the form on top. Every change is saved at once (order matters for ties). */
@Component({
  selector: 'v-settings-surgeons',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Surgeon roster" purpose="The surgeons shown in the doctor rankings. &quot;Name in the reports&quot; is how the admission and approval files spell the doctor.">
      <ng-container actions><button class="btn primary" type="button" (click)="startAdd()" [disabled]="busy() || !!form">Add surgeon</button></ng-container>
      ${BAR}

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
            <span class="faint">{{ query.trim() ? shown().length + ' of ' + surgeons.length : surgeons.length }} surgeons · the order breaks ties in the top and bottom 10 · changes are saved at once</span>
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
                } @empty { <tr><td colspan="6" class="faint">{{ query.trim() ? 'No surgeon matches the search.' : 'No surgeons: the doctor rankings will be empty.' }}</td></tr> }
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
  surgeons: SurgeonDto[] = [];
  form: SurgeonForm | null = null;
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
    if (await this.saveList(list, f.index === null ? `Added ${name}. Every week was recalculated.` : `Saved ${name}. Every week was recalculated.`)) this.form = null;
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
    if (!await this.ask.ask({ title: `Delete ${s.displayName}?`, message: 'They are taken off the surgeon roster and no longer appear in the doctor rankings. Every week is recalculated.', ok: 'Delete', danger: true })) return;
    if (await this.saveList(this.surgeons.filter((_, j) => j !== i), `Deleted ${s.displayName}. Every week was recalculated.`)) {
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

interface UserForm { id: string | null; displayName: string; userName: string; role: string; password: string; }

@Component({
  selector: 'v-settings-users',
  imports: [FormsModule, ...UI],
  template: `
    <v-page title="Users" purpose="Who can sign in. Admin: everything. Office: the dashboards, and adding and editing weeks; no deleting weeks, no Settings.">
      <ng-container actions><button class="btn primary" type="button" (click)="startAdd()" [disabled]="!!form">Add user</button></ng-container>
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
              <label>Access
                <select name="role" [(ngModel)]="f.role">
                  <option value="office">Office — dashboards and week data</option>
                  <option value="admin">Admin — everything, including Settings</option>
                </select></label>
              <label>Password <input name="pw" type="password" [(ngModel)]="f.password" autocomplete="new-password" [required]="!f.id" />
                <span class="faint">{{ f.id ? 'Leave blank to keep the current password' : 'At least ' + minLength() + ' characters' }}</span></label>
            </div>
            @if (f.id && isMe(f.id)) { <p class="faint">This is you: after saving, sign in again with the new details.</p> }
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
            <thead><tr><th>Full name</th><th>User name</th><th>Access</th><th>Last sign-in</th><th class="act">Actions</th></tr></thead>
            <tbody>
              @for (u of res.value() ?? []; track u.id) {
                <tr>
                  <td>{{ u.displayName }} @if (isMe(u.id)) { <span class="faint">(you)</span> }</td>
                  <td class="mono">{{ u.userName }}</td>
                  <td>{{ u.role === 'admin' ? 'Admin' : 'Office' }}</td>
                  <td>{{ u.lastSignInAt ? dmy(u.lastSignInAt) : 'never' }}
                    @if (!u.hasPassword) { <span class="warn">· no password yet</span> }
                    @if (locked(u)) { <span class="warn">· locked until {{ u.lockedUntil!.slice(11, 16) }} UTC</span> }</td>
                  <td class="act">
                    <button class="btn sm" type="button" (click)="startEdit(u)" [disabled]="busy()">Edit</button>
                    <button class="btn sm danger" type="button" (click)="remove(u)" [disabled]="busy() || isMe(u.id)" [title]="isMe(u.id) ? 'You cannot delete yourself' : 'Delete'">Delete</button>
                  </td>
                </tr>
              } @empty { <tr><td colspan="5" class="faint">No users.</td></tr> }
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
  `,
})
export class UsersPage {
  private api = inject(Api);
  private ask = inject(Confirm);
  private auth = inject(Auth);
  private version = signal(0);
  res = apiResource<UserDto[]>(() => { this.version(); return 'users'; });
  minLength = signal(10);
  form: UserForm | null = null;
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  dmy = dmy;

  constructor() { void this.auth.status().then(s => this.minLength.set(s.minPasswordLength ?? 10)).catch(() => undefined); }

  isMe(id: string): boolean { return this.res.value()?.find(u => u.id === id)?.userName === this.auth.user()?.userName; }
  editing(): string { return this.res.value()?.find(u => u.id === this.form?.id)?.userName ?? ''; }
  locked(u: UserDto): boolean { return !!u.lockedUntil && new Date(u.lockedUntil + (u.lockedUntil.endsWith('Z') ? '' : 'Z')) > new Date(); }

  startAdd(): void { this.open({ id: null, displayName: '', userName: '', role: 'office', password: '' }); }
  startEdit(u: UserDto): void { this.open({ id: u.id, displayName: u.displayName, userName: u.userName, role: u.role, password: '' }); }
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
    const body = { displayName: f.displayName.trim(), userName: f.userName.trim(), role: f.role, password: f.password || null };
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      if (f.id) await firstValueFrom(this.api.put<UserDto>(`users/${f.id}`, body));
      else await firstValueFrom(this.api.post<UserDto>('users', body));
      this.form = null;
      if (me) { await this.auth.logout(); return; }
      this.notice.set(f.id ? `Saved ${body.userName}.` : `Added ${body.userName}. They can sign in now.`);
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
