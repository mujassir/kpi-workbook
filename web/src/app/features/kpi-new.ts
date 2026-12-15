import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { Api } from '../core/api';
import { toApiError } from '../core/auth';
import { KpiGroups } from '../core/kpi-groups';
import { apiResource } from '../core/resource';
import { Confirm } from '../shared/confirm';
import { UI } from '../shared/ui';
import { STYLES, TOGGLE_STYLES } from './kpi-formulas';
import { AGGREGATIONS, BETTERS, DefinitionEdit, FormulaDetail, FormulaListItem, MODES, NewKpi, UNITS, suggestCode } from './kpi-formulas.models';

/** Where a group's KPIs show by default. */
const GROUP_HELP: Record<string, string> = {
  A: 'Shown on Overview with the other headline KPIs.',
  B: 'Shown under Data quality on the Supporting KPIs page.',
  C: 'Shown on the Intra-op page.',
  D: 'Shown on the Supporting KPIs page.',
};

/**
 * A new KPI, or a clone of one (?clone=A2): its code, group, how it adds up and its definition. Creating it opens the KPI's editor
 * with a draft formula (the cloned KPI's, else an empty one) to finish and publish.
 */
@Component({
  selector: 'v-kpi-new',
  imports: [FormsModule, RouterLink, ...UI],
  template: `
    @let src = source();
    <v-page [title]="from() ? 'Clone ' + from() : 'New KPI'"
      [purpose]="from() ? 'A new KPI that starts as a copy of ' + from() + ': change what differs, then create it and adjust its formula.' : 'Define the KPI here; you write and publish its formula next. It has a value on the dashboards once its formula is published.'">
      <ng-container actions>
        <a class="btn ghost" [routerLink]="from() ? ['/kpi-engine/kpis', from()] : '/kpi-engine/kpis'">← {{ from() ? 'Back to ' + from() : 'All KPIs' }}</a>
      </ng-container>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      <v-state [loading]="list.isLoading() || (!!from() && srcRes.isLoading())" [error]="list.error() || srcRes.error()">
        @if (form(); as fm) {
          <section class="card">
            <h2>The KPI</h2>
            <div class="grid2">
              <label class="field">Code
                <input [ngModel]="fm.code" (ngModelChange)="setCode($event)" maxlength="12" autocomplete="off" spellcheck="false" aria-describedby="code-help" />
                <span id="code-help" class="faint hint" [class.bad]="codeProblem()">{{ codeProblem() ?? 'A letter, then letters or digits. Suggested: ' + suggested() }}</span>
              </label>
              <label class="field">Group
                <select [ngModel]="fm.group" (ngModelChange)="setGroup($event)">
                  @for (g of kpiGroups.keys(); track g) { <option [value]="g">{{ kpiGroups.label(g) }}</option> }
                </select>
                <span class="faint hint">{{ GROUP_HELP[fm.group] ?? 'Not on a dashboard page until you add it there with Edit KPI widgets.' }}</span>
              </label>
              <label class="field wide">Name <input [ngModel]="fm.definition.name" (ngModelChange)="patchDef({ name: $event })" autocomplete="off" /></label>
              <label class="field">How hospitals and weeks add up
                <select [ngModel]="fm.aggregation" (ngModelChange)="patch({ aggregation: $event })">
                  @for (a of AGGREGATIONS; track a.value) { <option [value]="a.value">{{ a.label }}</option> }
                </select>
                <span class="faint hint">{{ aggHelp() }}</span>
              </label>
              <label class="field">Unit <select [ngModel]="fm.definition.unit" (ngModelChange)="patchDef({ unit: $event })">@for (u of UNITS; track u) { <option [value]="u">{{ u }}</option> }</select></label>
              <label class="field">Better <select [ngModel]="fm.definition.better" (ngModelChange)="patchDef({ better: $event })">@for (b of BETTERS; track b) { <option [value]="b">{{ b }}</option> }</select></label>
              <label class="field wide">Method (as the dashboards explain it) <textarea rows="3" [ngModel]="fm.definition.method" (ngModelChange)="patchDef({ method: $event })"></textarea></label>
              <label class="field wide">Source <input [ngModel]="fm.definition.sourceText" (ngModelChange)="patchDef({ sourceText: $event })" placeholder="e.g. Consolidated Admission Requests" /></label>
              <div class="toggles wide">
                <label class="tg-row" [class.on]="fm.definition.rolling">
                  <span class="tg-text">
                    <span class="tg-title">4-week rolling value</span>
                    <span class="tg-desc">Next to the week's figure, also show it combined over the last 4 weeks.</span>
                  </span>
                  <span class="tg-state">{{ fm.definition.rolling ? 'On' : 'Off' }}</span>
                  <input type="checkbox" role="switch" class="switch" [ngModel]="fm.definition.rolling" (ngModelChange)="patchDef({ rolling: $event })" [attr.aria-checked]="fm.definition.rolling" />
                </label>
              </div>
            </div>
          </section>

          <section class="card">
            <h2>Formula</h2>
            @if (src) {
              @let v = src.draft ?? src.published;
              @if (v) {
                <p class="help">The new KPI's draft formula is a copy of {{ src.definition.code }}'s
                  {{ src.draft ? 'draft v' + src.draft.version : 'published v' + src.published!.version }}: {{ modeLabel(v.formula.mode) }}@if (v.formula.datasetKey) { on <code>{{ v.formula.datasetKey }}</code> }.
                  Change what differs (a filter, a threshold) in the editor, then publish it.</p>
                @if (fm.aggregation !== src.definition.aggregation) {
                  <p class="notice warn">{{ src.definition.code }} adds up as a {{ src.definition.aggregation }}; this KPI as a {{ fm.aggregation }}. Check the formula's fields fit before publishing.</p>
                }
              } @else {
                <p class="help">{{ src.definition.code }} has no formula yet: the new KPI starts with an empty one.</p>
              }
              <div class="toggles">
                <label class="tg-row" [class.on]="fm.copyTargets">
                  <span class="tg-text">
                    <span class="tg-title">Copy {{ src.definition.code }}'s baselines and targets</span>
                    <span class="tg-desc">The group's and each hospital's. Off: the new KPI starts with none (set them in Settings → Baselines and targets).</span>
                  </span>
                  <span class="tg-state">{{ fm.copyTargets ? 'On' : 'Off' }}</span>
                  <input type="checkbox" role="switch" class="switch" [ngModel]="fm.copyTargets" (ngModelChange)="patch({ copyTargets: $event })" [attr.aria-checked]="fm.copyTargets" />
                </label>
              </div>
            } @else {
              <p class="help">Next, the editor opens with an empty draft formula: choose a dataset and say which rows count (or write expressions across datasets),
                check the preview on a week, then publish. The KPI is always calculated by its own formula, whichever calculation Engine settings chooses for the built-in KPIs.</p>
            }
          </section>

          <div class="bar">
            <span class="faint">Nothing is saved until you create the KPI.</span>
            <span class="sp"></span>
            <a class="btn" [routerLink]="from() ? ['/kpi-engine/kpis', from()] : '/kpi-engine/kpis'">Cancel</a>
            <button class="btn primary" type="button" (click)="create()" [disabled]="busy() || !!codeProblem() || !fm.definition.name.trim()">
              {{ busy() ? 'Creating…' : 'Create ' + (fm.code || 'KPI') }}</button>
          </div>
        }
      </v-state>
    </v-page>`,
  styles: STYLES + TOGGLE_STYLES + `
    .hint { font-size: 12px; font-weight: 500; }
    .hint.bad { color: var(--bad); }
    .field input[maxlength] { text-transform: uppercase; }
  `,
})
export class KpiNewPage {
  private api = inject(Api);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  private ask = inject(Confirm);
  readonly kpiGroups = inject(KpiGroups);
  readonly GROUP_HELP = GROUP_HELP;
  readonly AGGREGATIONS = AGGREGATIONS;
  readonly UNITS = UNITS;
  readonly BETTERS = BETTERS;

  from = toSignal(this.route.queryParamMap.pipe(map(p => p.get('clone'))), { initialValue: null });
  list = apiResource<FormulaListItem[]>(() => 'kpi/formulas');
  srcRes = apiResource<FormulaDetail>(() => this.from() ? `kpi/formulas/${this.from()}` : null);
  source = computed(() => this.from() ? this.srcRes.value() ?? null : null);
  codes = computed(() => (this.list.value() ?? []).map(k => k.definition.code));

  form = signal<NewKpi | null>(null);
  /** The code as the user typed it; until then the code follows the group's next free one. */
  private codeTyped = signal(false);
  private start = signal('');
  private created = false;
  busy = signal(false);
  error = signal<string | null>(null);

  suggested = computed(() => suggestCode(this.form()?.group ?? 'A', this.codes()));
  codeProblem = computed(() => {
    const c = (this.form()?.code ?? '').trim().toUpperCase();
    if (!c) return 'Give the KPI a code.';
    if (!/^[A-Z][A-Z0-9_]{0,11}$/.test(c)) return 'A letter, then letters, digits or _ (12 characters at most).';
    if (this.codes().some(x => x.toUpperCase() === c)) return `There is already a KPI ${c}.`;
    return null;
  });
  aggHelp = computed(() => AGGREGATIONS.find(a => a.value === this.form()?.aggregation)?.help ?? '');
  modeLabel = (m: string) => MODES.find(x => x.value === m)?.label.toLowerCase() ?? m;
  private dirty = computed(() => !this.created && this.form() !== null && JSON.stringify(this.form()) !== this.start());

  constructor() {
    // The form, once the KPI list (and the KPI to clone) are in.
    effect(() => {
      const codes = this.codes(), from = this.from(), src = this.source();
      if (!this.list.value() || (from && !src) || untracked(this.form)) return;
      untracked(() => {
        const def: DefinitionEdit = src
          ? { name: `${src.definition.name} (copy)`, unit: src.definition.unit, better: src.definition.better, method: src.definition.method,
              sourceText: src.definition.sourceText, rolling: src.definition.rolling }
          : { name: '', unit: '%', better: 'higher', method: '', sourceText: '', rolling: false };
        const group = src?.definition.group ?? 'A';
        this.form.set({ code: suggestCode(group, codes), group, aggregation: src?.definition.aggregation ?? 'rate', definition: def,
          cloneFrom: src?.definition.code ?? null, copyTargets: false });
        this.start.set(JSON.stringify(this.form()));
      });
    });
    const unload = (e: BeforeUnloadEvent) => { if (this.dirty()) e.preventDefault(); };
    window.addEventListener('beforeunload', unload);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', unload));
  }

  patch(p: Partial<NewKpi>): void { this.form.update(f => f ? { ...f, ...p } : f); }
  patchDef(p: Partial<DefinitionEdit>): void { this.form.update(f => f ? { ...f, definition: { ...f.definition, ...p } } : f); }
  setCode(code: string): void { this.codeTyped.set(true); this.patch({ code: code.toUpperCase() }); }
  setGroup(group: string): void {
    this.patch({ group });
    if (!this.codeTyped()) this.patch({ code: suggestCode(group, this.codes()) });
  }

  async canLeave(): Promise<boolean> {
    if (!this.dirty()) return true;
    return this.ask.ask({ title: 'Leave without creating the KPI?', ok: 'Leave', danger: true, message: 'What you entered is not saved.' });
  }

  async create(): Promise<void> {
    const f = this.form();
    if (!f) return;
    this.busy.set(true); this.error.set(null);
    try {
      const body: NewKpi = { ...f, code: f.code.trim().toUpperCase(), definition: { ...f.definition, name: f.definition.name.trim() } };
      const d = await firstValueFrom(this.api.post<FormulaDetail>('kpi/formulas', body));
      this.created = true;
      void this.router.navigate(['/kpi-engine/kpis', d.definition.code], { state: { notice: f.cloneFrom
        ? `${d.definition.code} created from ${f.cloneFrom}. Its draft formula is a copy: change what differs, check the preview, then publish it.`
        : `${d.definition.code} created. Write its formula, check the preview, then publish it: the KPI has a value on the dashboards once it is published.` } });
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
}
