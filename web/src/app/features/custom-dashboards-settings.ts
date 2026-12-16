import { Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { toApiError } from '../core/auth';
import { API } from '../core/api';
import { CustomDashboard, CustomDashboardEdit, CustomDashboards, DASH_ICONS, DashboardsImportResult } from '../core/custom-dashboards';
import { Download } from '../shared/download';
import { Confirm } from '../shared/confirm';
import { Icon } from '../shared/icon';
import { UI } from '../shared/ui';
import { STYLES } from './kpi-formulas';

type FormMode = 'add' | 'edit' | 'clone';
interface Form { mode: FormMode; from: CustomDashboard | null; key: string; label: string; title: string; purpose: string; icon: string; }

/** The address a label suggests: lowercase words joined by dashes. */
const slug = (s: string) => s.toLowerCase().normalize('NFKD').replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 40);

/**
 * Settings → Dashboards (group admins): every dashboard, in menu order. Add one, clone one, edit its menu label,
 * title, purpose and icon, retire it (out of the menu, kept) or bring it back, delete it, and put them in order. The layout of a
 * page (its sections and widgets) is edited on the page itself, with Edit page.
 */
@Component({
  selector: 'v-custom-dashboards-settings',
  imports: [FormsModule, RouterLink, Icon, Download, ...UI],
  template: `
    <v-page title="Dashboards" purpose="The dashboards under Dashboards in the menu, for every hospital.">
      <ng-container actions><button class="btn primary" type="button" (click)="open('add', null)">Add a dashboard</button></ng-container>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice good" role="status">{{ notice() }}</p> }
      <v-state [loading]="pages.res.isLoading() && !pages.res.value()" [error]="pages.res.error()">
        <section class="card">
          <h2>Dashboards <span class="faint">{{ active().length }} in the menu · {{ retired().length }} retired</span></h2>
          <p class="help">Move a dashboard with its arrows to change the menu order. Open one and use <b>Edit page</b> to change its title, sections and widgets.
            A retired dashboard leaves the menu but is kept; group admins can still open it and bring it back.</p>
          <div class="scroll">
            <table class="tg pl">
              <thead><tr><th class="ord">Order</th><th>Dashboard</th><th>Address</th><th class="n">Widgets</th><th>Status</th><th>Last change</th><th class="act"><span class="sr">Actions</span></th></tr></thead>
              <tbody>
                @for (p of rows(); track p.key; let i = $index, first = $first, last = $last) {
                  <tr [class.retired]="p.status === 'retired'">
                    <td class="ord">
                      <button type="button" class="icon" (click)="move(i, -1)" [disabled]="first || busy()" [attr.aria-label]="'Move ' + p.label + ' up'">↑</button>
                      <button type="button" class="icon" (click)="move(i, 1)" [disabled]="last || busy()" [attr.aria-label]="'Move ' + p.label + ' down'">↓</button>
                    </td>
                    <td>
                      <div class="nm"><v-icon [name]="p.icon" [size]="16" /> <a [routerLink]="['/dashboards', p.key]">{{ p.label }}</a>
                        @if (p.seeded) { <span class="chip" title="One of the app's own dashboards: Default widgets on its page brings back how it first was">built in</span> }</div>
                      <div class="faint sub">{{ p.title }}@if (p.purpose) { · {{ p.purpose }} }</div>
                    </td>
                    <td><code>/dashboards/{{ p.key }}</code></td>
                    <td class="n" [title]="sectionsText(p)">{{ kpiCount(p) }} KPI · {{ p.layout.lists.length }} list</td>
                    <td><span class="chip st" [class.on]="p.status === 'active'">{{ p.status === 'active' ? 'In the menu' : 'Retired' }}</span></td>
                    <td class="faint nowrap">{{ when(p.updatedAt) }}<br />by {{ p.updatedBy }}</td>
                    <td class="act">
                      <button type="button" class="btn ghost sm" (click)="open('edit', p)" [disabled]="busy()">Edit</button>
                      <button type="button" class="btn ghost sm" (click)="open('clone', p)" [disabled]="busy()">Clone</button>
                      @if (p.status === 'active') { <button type="button" class="btn ghost sm" (click)="retire(p)" [disabled]="busy()">Retire</button> }
                      @else { <button type="button" class="btn ghost sm" (click)="restore(p)" [disabled]="busy()">Bring back</button> }
                      <button type="button" class="btn ghost sm danger" (click)="remove(p)" [disabled]="busy()">Delete</button>
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="7" class="faint">No dashboard. Add one with Add a dashboard.</td></tr>
                }
              </tbody>
            </table>
          </div>
        </section>

        <section class="card">
          <h2>Export and import dashboards</h2>
          <p class="help"><b>Export as JSON</b> saves every dashboard, in menu order, as a file to import into another app (say staging into production) or keep
            as a backup: its menu label, title, purpose, icon, whether it is in the menu or retired, and its sections and widgets.</p>
          <p class="help"><b>Import JSON</b> takes a file exported here (or a KPI Engine setup file, for its dashboards). The file is checked strictly first:
            an unknown field, a value of the wrong type or a missing value is named and nothing changes. Then you see every change it makes before you import it.
            Dashboards this app lacks are added at the end of the menu, the others take the file's; none is deleted.</p>
          <div class="setup-actions">
            <v-download [url]="API + '/kpi/dashboards/pages/export'" label="Export as JSON" preparing="Preparing the file…" fallbackName="Dashboards.json" />
            <label class="btn" [class.disabled]="busy() || importing()">
              <input type="file" accept=".json,application/json" (change)="pick($event)" [disabled]="busy() || importing()" hidden />
              <v-icon name="upload" [size]="16" /> {{ importing() && !plan() ? 'Checking the file…' : 'Import JSON' }}
            </label>
          </div>
          @if (plan(); as p) {
            <div class="plan" role="region" aria-label="What the import changes">
              <p class="plan-head"><b>{{ p.fileName }}</b>
                @if (p.exportedBy) { <span class="faint">exported by {{ p.exportedBy }}, {{ when(p.exportedAt!) }}</span> }</p>
              @for (w of p.warnings; track w) { <p class="notice warn">{{ w }}</p> }
              @if (!p.changes.length) { <p class="faint">Nothing to import: this app already has the same dashboards.</p> }
              @else {
                <table class="log">
                  <thead><tr><th>Dashboard</th><th>Change</th></tr></thead>
                  <tbody>@for (c of p.changes; track c.subject) { <tr><td class="mono">/dashboards/{{ c.subject }}</td><td>{{ c.summary }}</td></tr> }</tbody>
                </table>
              }
              <div class="setup-actions">
                @if (p.changes.length) {
                  <button class="btn primary" type="button" (click)="applyImport()" [disabled]="importing()">
                    {{ importing() ? 'Importing…' : 'Import ' + p.changes.length + (p.changes.length === 1 ? ' dashboard' : ' dashboards') }}</button>
                }
                <button class="btn" type="button" (click)="cancelImport()" [disabled]="importing()">{{ p.changes.length ? 'Cancel' : 'Close' }}</button>
              </div>
            </div>
          }
        </section>
      </v-state>
    </v-page>

    <dialog #dlg class="form-dlg" [attr.aria-label]="formTitle()" (close)="form.set(null)">
      @if (form(); as f) {
        <form (ngSubmit)="submit()">
          <div class="d-head"><h2>{{ formTitle() }}</h2><button type="button" class="icon" (click)="close()" aria-label="Close">×</button></div>
          <div class="d-body">
            @if (f.mode === 'clone') { <p class="help">A new dashboard with the sections and widgets of <b>{{ f.from!.label }}</b>.</p> }
            <div class="grid2">
              <label class="field">Menu label <input name="label" [ngModel]="f.label" (ngModelChange)="setLabel($event)" maxlength="40" required autocomplete="off" /></label>
              <label class="field">Page title <input name="title" [ngModel]="f.title" (ngModelChange)="patch({ title: $event })" maxlength="80" required autocomplete="off" /></label>
              @if (f.mode !== 'edit') {
                <label class="field">Address
                  <span class="addr"><span class="faint">/dashboards/</span><input name="key" [ngModel]="f.key" (ngModelChange)="patch({ key: $event }); keyTouched = true" maxlength="40" required
                    autocomplete="off" spellcheck="false" [class.bad]="keyProblem()" /></span>
                  <span class="hint" [class.bad]="keyProblem()">{{ keyProblem() ?? 'Lowercase letters, digits and dashes. It cannot change later.' }}</span>
                </label>
              }
              <label class="field">Icon
                <span class="icons" role="radiogroup" aria-label="Icon">
                  @for (ic of icons; track ic) {
                    <button type="button" class="ico" role="radio" [attr.aria-checked]="f.icon === ic" [class.on]="f.icon === ic" (click)="patch({ icon: ic })" [title]="ic"><v-icon [name]="ic" [size]="18" /></button>
                  }
                </span>
              </label>
              <label class="field wide">Purpose <span class="faint">(the line under the title)</span>
                <textarea name="purpose" rows="2" [ngModel]="f.purpose" (ngModelChange)="patch({ purpose: $event })" maxlength="300"></textarea></label>
            </div>
            @if (formError()) { <p class="notice bad" role="alert">{{ formError() }}</p> }
          </div>
          <div class="d-foot">
            <button type="button" class="btn" (click)="close()">Cancel</button>
            <button type="submit" class="btn primary" [disabled]="busy() || !f.label.trim() || !f.title.trim() || !!keyProblem()">
              {{ busy() ? 'Saving…' : f.mode === 'add' ? 'Add dashboard' : f.mode === 'clone' ? 'Clone dashboard' : 'Save' }}</button>
          </div>
        </form>
      }
    </dialog>
  `,
  styles: STYLES + `
    .scroll { overflow-x: auto; }
    table.pl td { vertical-align: middle; }
    table.pl .ord { width: 76px; white-space: nowrap; }
    table.pl .ord .icon + .icon { margin-left: 4px; }
    table.pl .n { text-align: right; white-space: nowrap; }
    table.pl .act { text-align: right; white-space: nowrap; }
    table.pl .act .btn + .btn { margin-left: 4px; }
    table.pl tr.retired td:not(.act) { opacity: .6; }
    .nm { display: flex; align-items: center; gap: 6px; font-weight: 600; flex-wrap: wrap; }
    .sub { font-size: 12px; margin-top: 2px; max-width: 520px; }
    .nowrap { white-space: nowrap; font-size: 12px; }
    .chip { font-size: 11px; color: var(--text-3); border: 1px solid var(--border); border-radius: 999px; padding: 1px 7px; font-weight: 500; }
    .chip.st.on { color: var(--good); border-color: color-mix(in srgb, var(--good) 40%, transparent); }
    label.btn.disabled { opacity: .6; pointer-events: none; }
    .setup-actions { display: flex; flex-wrap: wrap; gap: 10px; align-items: flex-start; margin-top: 12px; }
    .plan { margin-top: 14px; padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface-2); }
    .plan-head { margin: 0 0 8px; display: flex; gap: 8px; flex-wrap: wrap; align-items: baseline; }
    table.log { width: 100%; border-collapse: collapse; font-size: 13px; margin-top: 10px; }
    .log td, .log th { padding: 7px 8px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; }
    .mono { font-family: var(--mono, ui-monospace, monospace); font-size: 12px; }
    .btn.sm { padding: 4px 10px; font-size: 12.5px; }
    .btn.danger { color: var(--bad); }
    .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    dialog.form-dlg { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg, 16px); background: var(--surface-solid); color: var(--text);
      box-shadow: var(--shadow-lg); width: min(680px, calc(100vw - 32px)); }
    dialog.form-dlg::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    .d-head { display: flex; align-items: center; gap: 10px; padding: 16px 20px; border-bottom: 1px solid var(--border); }
    .d-head h2 { margin: 0; flex: 1; font-size: 18px; }
    .d-body { padding: 16px 20px 4px; }
    .d-foot { display: flex; justify-content: flex-end; gap: 8px; padding: 12px 20px; border-top: 1px solid var(--border); }
    .field { display: flex; flex-direction: column; gap: 4px; font-size: 13px; font-weight: 600; }
    .addr { display: flex; align-items: center; gap: 2px; }
    .addr input { flex: 1; }
    .hint { font-size: 12px; font-weight: 500; color: var(--text-3); }
    .hint.bad { color: var(--bad); }
    input.bad { border-color: var(--bad); }
    .icons { display: flex; flex-wrap: wrap; gap: 4px; }
    .ico { display: grid; place-items: center; width: 32px; height: 32px; border: 1px solid var(--border); border-radius: 8px; background: var(--surface-solid); color: var(--text-2); cursor: pointer; }
    .ico.on { border-color: var(--accent); background: var(--accent-soft); color: var(--accent-strong); }
  `,
})
export class CustomDashboardsSettingsPage {
  pages = inject(CustomDashboards);
  private ask = inject(Confirm);
  icons = DASH_ICONS;
  rows = this.pages.all;
  active = computed(() => this.rows().filter(p => p.status === 'active'));
  retired = computed(() => this.rows().filter(p => p.status === 'retired'));
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);

  readonly API = API;
  constructor() { this.pages.reload(); }

  // ── Import a dashboards file (Export as JSON here, or a KPI Engine setup file): checked and previewed first ──
  importing = signal(false);
  plan = signal<DashboardsImportResult | null>(null);
  private planBody: unknown = null;
  async pick(ev: Event): Promise<void> {
    const input = ev.target as HTMLInputElement;
    const f = input.files?.[0];
    input.value = '';
    if (!f) return;
    this.error.set(null); this.notice.set(null); this.cancelImport();
    let body: unknown;
    try { body = JSON.parse(await f.text()); }
    catch { this.error.set(`${f.name} is not a JSON file: choose a file exported with Export as JSON.`); return; }
    if (!isDashboardsFile(body)) { this.error.set(`${f.name} is not a dashboards file: choose a file exported here with Export as JSON.`); return; }
    this.importing.set(true);
    try { this.plan.set(await this.pages.importFile(body, f.name, false)); this.planBody = body; }
    catch (e) { this.error.set(toApiError(e).message); }
    finally { this.importing.set(false); }
  }
  async applyImport(): Promise<void> {
    const p = this.plan();
    if (!p || !this.planBody) return;
    this.importing.set(true); this.error.set(null);
    try {
      const r = await this.pages.importFile(this.planBody, p.fileName ?? '', true);
      this.cancelImport();
      this.notice.set(`Imported ${r.changes.length} ${r.changes.length === 1 ? 'dashboard' : 'dashboards'}.`);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.importing.set(false); }
  }
  cancelImport(): void { this.plan.set(null); this.planBody = null; }

  kpiCount = (p: CustomDashboard) => p.layout.sections.reduce((a, s) => a + s.codes.length, 0);
  sectionsText = (p: CustomDashboard) => p.layout.sections.map(s => `${s.title || '(no header)'}: ${s.codes.join(', ') || 'none'}`).join('\n');
  when = (iso: string) => new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });

  private async act(done: string, call: () => Promise<unknown>): Promise<void> {
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try { await call(); this.notice.set(done); }
    catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
  move(i: number, by: number): void {
    const keys = this.rows().map(p => p.key);
    const [k] = keys.splice(i, 1);
    keys.splice(i + by, 0, k);
    void this.act('The menu order is saved.', () => this.pages.order(keys));
  }
  async retire(p: CustomDashboard): Promise<void> {
    if (!await this.ask.ask({ title: `Retire ${p.label}?`, ok: 'Retire', message: `${p.label} leaves the Dashboards menu for every user. It is kept: bring it back here at any time.` })) return;
    await this.act(`${p.label} is retired.`, () => this.pages.retire(p.key));
  }
  restore(p: CustomDashboard): void { void this.act(`${p.label} is back in the menu.`, () => this.pages.restore(p.key)); }
  async remove(p: CustomDashboard): Promise<void> {
    if (!await this.ask.ask({ title: `Delete ${p.label}?`, ok: 'Delete', danger: true, typeToConfirm: p.key,
      message: `${p.label} and its layout are deleted for every hospital. This cannot be undone${p.seeded ? ', and the copy is not made again' : ''}. To keep it out of the menu only, retire it.` })) return;
    await this.act(`${p.label} is deleted.`, () => this.pages.remove(p.key));
  }

  // ── Add, clone, edit ──
  private dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');
  form = signal<Form | null>(null);
  formError = signal<string | null>(null);
  keyTouched = false;
  formTitle = computed(() => { const f = this.form(); return !f ? '' : f.mode === 'add' ? 'Add a dashboard' : f.mode === 'clone' ? `Clone ${f.from!.label}` : `Edit ${f.from!.label}`; });
  open(mode: FormMode, from: CustomDashboard | null): void {
    const copy = mode === 'clone' && from;
    this.form.set({
      mode, from,
      key: copy ? this.freeKey(from.key + '-copy') : mode === 'edit' && from ? from.key : '',
      label: copy ? `${from.label} (copy)`.slice(0, 40) : from?.label ?? '',
      title: copy ? `${from.title} (copy)`.slice(0, 80) : from?.title ?? '',
      purpose: from?.purpose ?? '', icon: from?.icon ?? 'dashboard',
    });
    this.keyTouched = mode !== 'add';
    this.formError.set(null);
    this.dlg().nativeElement.showModal();
  }
  close(): void { this.dlg().nativeElement.close(); }
  patch(p: Partial<Form>): void { this.form.update(f => (f ? { ...f, ...p } : f)); }
  /** The address follows the label until it is typed in. */
  setLabel(label: string): void { this.patch(this.keyTouched ? { label } : { label, key: slug(label) }); }
  private freeKey(base: string): string {
    const taken = new Set(this.rows().map(p => p.key));
    const b = slug(base).slice(0, 36);
    let k = b, n = 2;
    while (taken.has(k)) k = `${b}-${n++}`;
    return k;
  }
  keyProblem = computed(() => {
    const f = this.form();
    if (!f || f.mode === 'edit' || !f.key) return null;
    if (!/^[a-z0-9][a-z0-9-]{1,39}$/.test(f.key)) return '2 to 40 lowercase letters, digits or dashes, starting with a letter or digit.';
    if (f.key === 'trends') return '/dashboards/trends is the Trends page: choose another address.';
    if (this.rows().some(p => p.key === f.key)) return `There is already a dashboard at /dashboards/${f.key}.`;
    return null;
  });
  async submit(): Promise<void> {
    const f = this.form();
    if (!f) return;
    const e: CustomDashboardEdit = { key: f.key.trim(), label: f.label.trim(), title: f.title.trim(), purpose: f.purpose.trim(), icon: f.icon };
    this.busy.set(true); this.formError.set(null);
    try {
      if (f.mode === 'add') await this.pages.add(e);
      else if (f.mode === 'clone') await this.pages.clone(f.from!.key, e);
      else await this.pages.edit(f.from!.key, e);
      this.notice.set(f.mode === 'add' ? `${e.label} is added: open it and use Edit page to lay it out.` : f.mode === 'clone' ? `${f.from!.label} is cloned as ${e.label}.` : `${e.label} is saved.`);
      this.close();
    } catch (err) { this.formError.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }
}

/** The quick check before the server's strict one: a JSON object from Export as JSON here (or a KPI Engine setup file), format 1. */
function isDashboardsFile(x: unknown): boolean {
  if (typeof x !== 'object' || x === null || Array.isArray(x)) return false;
  const o = x as Record<string, unknown>;
  return (o['app'] === 'kpi-dashboards' || o['app'] === 'kpi-engine') && o['format'] === 1 && Array.isArray(o['pages']);
}
