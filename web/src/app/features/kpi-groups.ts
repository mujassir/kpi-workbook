import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { toApiError } from '../core/auth';
import { KpiGroupDto, KpiGroups } from '../core/kpi-groups';
import { apiResource } from '../core/resource';
import { FormulaListItem } from './kpi-formulas.models';
import { Confirm } from '../shared/confirm';
import { UI } from '../shared/ui';
import { STYLES } from './kpi-formulas';

interface Row { key: string; name: string; builtIn: boolean; kpis: string[]; }

/**
 * The KPI groups: rename them, put them in the order the dashboards, settings and KPI Engine list them in, add a group, and
 * delete an added group with no KPI in it. Names and order are saved together; adding and deleting take effect at once.
 */
@Component({
  selector: 'v-kpi-groups',
  imports: [FormsModule, RouterLink, ...UI],
  template: `
    <v-page title="KPI groups" purpose="The groups KPIs are listed under on the dashboards, in settings and in the KPI Engine: their names and their order.">
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice good" role="status">{{ notice() }}</p> }
      <v-state [loading]="groups.res.isLoading() && !rows().length" [error]="groups.res.error()">
        <section class="card">
          <h2>Groups <span class="faint">{{ rows().length }}</span></h2>
          <p class="help">Rename a group or move it with its arrows, then save. Groups A to D hold the built-in KPIs: they can be renamed and moved, not deleted.
            A created KPI moves to another group from its page in KPIs.</p>
          <table class="tg gl">
            <thead><tr><th class="ord">Order</th><th class="k">Key</th><th class="nm">Name</th><th>KPIs</th><th class="act"><span class="sr">Delete</span></th></tr></thead>
            <tbody>
              @for (r of rows(); track r.key; let i = $index, last = $last) {
                <tr>
                  <td class="ord">
                    <button type="button" class="icon" (click)="move(i, -1)" [disabled]="i === 0" [attr.aria-label]="'Move group ' + r.key + ' up'">↑</button>
                    <button type="button" class="icon" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move group ' + r.key + ' down'">↓</button>
                  </td>
                  <td class="k"><code class="k">{{ r.key }}</code>@if (r.builtIn) { <span class="chip">built-in</span> }</td>
                  <td class="nm"><input [ngModel]="r.name" (ngModelChange)="rename(i, $event)" maxlength="60" autocomplete="off" [attr.aria-label]="'Name of group ' + r.key"
                    [class.bad]="nameProblem(r)" /></td>
                  <td>
                    <div class="codes">
                      @for (c of r.kpis; track c) { <a [routerLink]="['/kpi-engine/kpis', c]" [attr.title]="kpiName(c)" [attr.aria-label]="c + (kpiName(c) ? ' · ' + kpiName(c) : '')"><code>{{ c }}</code></a> }
                      @empty { <span class="faint">None</span> }
                    </div>
                  </td>
                  <td class="act">
                    @if (!r.builtIn) {
                      <button type="button" class="btn ghost danger" (click)="remove(r)" [disabled]="busy() || r.kpis.length > 0 || isNew(r)"
                        [attr.aria-label]="'Delete group ' + r.key">Delete</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </section>

        <section class="card">
          <h2>Add a group</h2>
          <div class="add">
            <label class="field">Key
              <input [(ngModel)]="newKey" maxlength="4" autocomplete="off" spellcheck="false" class="up" aria-describedby="key-help" />
              <span id="key-help" class="faint hint" [class.bad]="keyProblem()">{{ keyProblem() ?? 'A letter, then up to 3 letters or digits. The codes of its new KPIs start with it.' }}</span>
            </label>
            <label class="field nm">Name <input [(ngModel)]="newName" maxlength="60" autocomplete="off" /></label>
            <button type="button" class="btn" (click)="add()" [disabled]="busy() || dirty() || !!keyProblem() || !newKey().trim() || !newName().trim()">Add group</button>
          </div>
          @if (dirty()) { <p class="faint hint">Save or discard the changes above first.</p> }
        </section>

        <div class="bar">
          <span class="faint">{{ dirty() ? 'Names or order changed: not saved yet.' : 'No changes.' }}</span>
          <span class="sp"></span>
          <button class="btn" type="button" (click)="discard()" [disabled]="busy() || !dirty()">Discard</button>
          <button class="btn primary" type="button" (click)="save()" [disabled]="busy() || !dirty() || hasProblem()">{{ busy() ? 'Saving…' : 'Save' }}</button>
        </div>
      </v-state>
    </v-page>`,
  styles: STYLES + `
    table.gl td { vertical-align: middle; }
    table.gl .ord { width: 76px; white-space: nowrap; }
    table.gl .ord .icon + .icon { margin-left: 4px; }
    table.gl .k { width: 120px; }
    table.gl .act { width: 90px; text-align: right; }
    table.gl .nm { width: 38%; }
    table.gl input { width: 100%; max-width: 380px; box-sizing: border-box; }
    table.gl input.bad { border-color: var(--bad); }
    .codes { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip { margin-left: 8px; font-size: 11px; color: var(--text-3); border: 1px solid var(--border); border-radius: 999px; padding: 1px 7px; }
    .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    .add { display: flex; gap: 10px 14px; align-items: flex-start; flex-wrap: wrap; }
    .add .field { display: flex; flex-direction: column; gap: 4px; }
    .add .nm { flex: 1; min-width: 220px; }
    .add .btn { margin-top: 22px; }
    .hint { font-size: 12px; font-weight: 500; }
    .hint.bad { color: var(--bad); }
    input.up { text-transform: uppercase; width: 90px; }
    .btn.danger { color: var(--bad); }
  `,
})
export class KpiGroupsPage {
  private api = inject(Api);
  private ask = inject(Confirm);
  groups = inject(KpiGroups);
  /** The KPIs' names, shown when pointing at a code. */
  private kpiList = apiResource<FormulaListItem[]>(() => 'kpi/formulas');
  private names = computed(() => new Map((this.kpiList.value() ?? []).map(k => [k.definition.code, k.definition.name])));
  kpiName = (code: string) => this.names().get(code) ?? null;

  /** The groups as last loaded or saved: what the edits are compared with. */
  private saved = signal<Row[]>([]);
  rows = signal<Row[]>([]);
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  newKey = signal('');
  newName = signal('');

  constructor() {
    // Each visit reads the groups again: a KPI may have moved since they were loaded.
    this.groups.reload();
    // A fresh copy to edit each time the groups load (unless there are unsaved edits).
    effect(() => {
      const list = this.groups.res.value();
      if (list) untracked(() => { if (!this.dirty()) this.show(list); });
    });
  }

  dirty = computed(() => {
    const s = this.saved(), r = this.rows();
    return s.length !== r.length || r.some((x, i) => x.key !== s[i].key || x.name.trim() !== s[i].name);
  });

  isNew = (r: Row) => !this.saved().some(s => s.key === r.key);

  nameProblem(r: Row): string | null {
    const n = r.name.trim();
    if (!n) return `Give group ${r.key} a name.`;
    if (this.rows().some(o => o !== r && o.name.trim().toLowerCase() === n.toLowerCase())) return `Two groups are called ${n}.`;
    return null;
  }
  hasProblem = computed(() => this.rows().some(r => this.nameProblem(r)));

  keyProblem = computed(() => {
    const k = this.newKey().trim().toUpperCase();
    if (!k) return null;
    if (!/^[A-Z][A-Z0-9]{0,3}$/.test(k)) return 'A letter, then up to 3 letters or digits.';
    if (this.rows().some(r => r.key === k)) return `There is already a group ${k}.`;
    return null;
  });

  rename(i: number, name: string): void { this.rows.update(rs => rs.map((r, j) => j === i ? { ...r, name } : r)); }

  move(i: number, by: number): void {
    this.rows.update(rs => {
      const out = [...rs];
      const [r] = out.splice(i, 1);
      out.splice(i + by, 0, r);
      return out;
    });
  }

  discard(): void { this.rows.set(this.saved().map(r => ({ ...r }))); this.error.set(null); }

  private show(list: KpiGroupDto[]): void {
    this.saved.set(list.map(g => this.toRow(g)));
    this.rows.set(list.map(g => this.toRow(g)));
  }

  async save(): Promise<void> {
    if (this.hasProblem()) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      const saved = new Map(this.saved().map(s => [s.key, s.name]));
      for (const r of this.rows()) {
        if (r.name.trim() !== saved.get(r.key)) await firstValueFrom(this.api.put(`kpi/groups/${r.key}`, { name: r.name.trim() }));
      }
      if (this.rows().map(r => r.key).join() !== this.saved().map(r => r.key).join())
        await firstValueFrom(this.api.put('kpi/groups/order', { keys: this.rows().map(r => r.key) }));
      await this.reload();
      this.notice.set('Saved. The dashboards, settings and KPI Engine show the groups this way now.');
    } catch (e) {
      this.error.set(toApiError(e).message);
      await this.reload();
    } finally {
      this.busy.set(false);
    }
  }

  async add(): Promise<void> {
    const key = this.newKey().trim().toUpperCase(), name = this.newName().trim();
    if (this.keyProblem() || !key || !name) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      await firstValueFrom(this.api.post('kpi/groups', { key, name }));
      this.newKey.set(''); this.newName.set('');
      await this.reload();
      this.notice.set(`Added group ${key}. Create a KPI in it from KPIs → New KPI, or move a created KPI to it from its page.`);
    } catch (e) {
      this.error.set(toApiError(e).message);
    } finally {
      this.busy.set(false);
    }
  }

  async remove(r: Row): Promise<void> {
    if (!await this.ask.ask({ title: `Delete group ${r.key}?`, ok: 'Delete', danger: true, message: `${r.name} has no KPIs. It is removed from every list.` })) return;
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      await firstValueFrom(this.api.delete(`kpi/groups/${r.key}`));
      await this.reload();
      this.notice.set(`Deleted group ${r.key}.`);
    } catch (e) {
      this.error.set(toApiError(e).message);
    } finally {
      this.busy.set(false);
    }
  }

  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without saving the groups?', ok: 'Leave without saving', danger: true, message: 'The new names or order are not saved yet.' });
  }

  /** Read the groups again (for every page using them) and show them as saved. */
  private async reload(): Promise<void> {
    const list = await firstValueFrom(this.api.get<KpiGroupDto[]>('kpi/groups'));
    this.groups.res.set(list);
    this.show(list);
  }

  private toRow = (g: KpiGroupDto): Row => ({ key: g.key, name: g.name, builtIn: g.builtIn, kpis: g.kpis });
}
