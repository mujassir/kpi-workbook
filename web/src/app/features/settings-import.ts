import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { toApiError } from '../core/auth';
import { Settings, SurgeonDto, TargetDto } from '../core/models';
import { apiResource } from '../core/resource';
import { HospitalStore } from '../core/hospital';
import { WeekStore } from '../core/week';
import { KpiDrop, kpiText } from '../shared/kpi';
import { Confirm } from '../shared/confirm';
import { UI } from '../shared/ui';
import { ABOUT } from '../shared/about';

interface RuleMismatch { approvalNo: string | null; remark: string; workbookCategory: string; mappingCategory: string | null; }
interface Preview {
  fileName: string; clinics: string[] | null; targets: TargetDto[]; surgeons: SurgeonDto[] | null;
  rules: { categorised: number; agree: number; mismatches: RuleMismatch[] } | null; notes: string[];
}
type Change = 'same' | 'added' | 'removed' | 'changed';
interface ClinicRow { name: string; change: Change; }
interface TargetRow { code: string; name: string; unit: string; cur: TargetDto; imp: TargetDto | null; baseChanged: boolean; targetChanged: boolean; }
type SField = 'displayName' | 'reportName' | 'employeeNo' | 'specialty';
interface SurgeonRow { cur: SurgeonDto | null; imp: SurgeonDto | null; change: Change; fields: SField[]; }

const SFIELDS: { key: SField; label: string }[] = [
  { key: 'displayName', label: 'Surgeon' }, { key: 'reportName', label: 'Name in the reports' },
  { key: 'specialty', label: 'Specialty' }, { key: 'employeeNo', label: 'Employee #' },
];
const norm = (s: string | null | undefined): string => (s ?? '').trim().replace(/\s+/g, ' ').toUpperCase();
const same = (a: number | null, b: number | null): boolean => a === null || b === null ? a === b : Math.abs(a - b) < 1e-9;

/** Load the settings from a WDS workbook: preview every difference against the current settings, then update or discard. */
@Component({
  selector: 'v-settings-import',
  imports: [FormsModule, RouterLink, KpiDrop, ...ABOUT, ...UI],
  template: `
    <v-page title="Import from the WDS workbook" purpose="Load the clinics (list A), a hospital's surgeon roster and the baselines and targets from a WDS weekly KPI workbook (ORT002_….xlsx). Nothing changes until you choose Update.">
      <ng-container actions><v-about-btn label="How the import works" [(open)]="about" /></ng-container>
      <v-about heading="How the import works" [(open)]="about">
        <h3>What it reads</h3>
        <p>A WDS weekly KPI workbook (ORT002_….xlsx). Nothing is stored until you choose <strong>Update</strong>.</p>
        <ul>
          <li><strong>Settings</strong> tab: the clinics in scope (list A) and the surgeon roster (surgeon name, employee #, specialty, name in the reports).</li>
          <li><strong>KPI Ref</strong> tab: each KPI's baseline and target.</li>
          <li><strong>Rejection Reasons</strong> tab: the categories chosen by hand, used only for the rejection mapping check.</li>
        </ul>
        <p>A tab the workbook doesn't have leaves that section as it is.</p>
        <h3>The preview</h3>
        <ul>
          <li>Every section is compared with the current settings: added, removed and changed rows are coloured. Tick the sections to update.</li>
          <li><strong>Workbook of</strong> picks the hospital whose surgeon roster is replaced.</li>
          <li><strong>Baselines and targets go to</strong> the group (every hospital), or to that hospital only, as its own values.</li>
        </ul>
        <h3>What Update does</h3>
        <ul>
          <li>Each ticked section is <strong>replaced</strong> with the workbook's, not merged: clinics or surgeons only in the current settings are removed.
            A KPI the workbook doesn't list keeps its current baseline and target.</li>
          <li>Clinic list A is shared by every hospital. Every affected week is recalculated.</li>
        </ul>
        <p class="faint">List B clinics and the rejection mapping rules are never imported. The rejection mapping check lists the rejections where the current rules give another category than the workbook, so you can fix the rules on the Rejection mapping page.</p>
      </v-about>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice" role="status">{{ notice() }}</p> }

      @if (!preview()) {
        <section class="card">
          <v-kpi-drop label="WDS KPI workbook" hint="Drop it here or browse: the preview opens as soon as it is read" [required]="true" [disabled]="busy()"
                      [file]="file()" (fileChange)="picked($event)" />
          @if (busy()) { <p class="faint" role="status" style="margin:10px 0 0">Reading the workbook…</p> }
        </section>
      } @else {
        @let p = preview()!;
        <section class="card import-bar">
          <div>
            <strong>{{ p.fileName }}</strong>
            <span class="faint"> · {{ totalChanges() }} difference(s) with the current settings</span>
            @for (n of p.notes; track n) { <p class="faint note">{{ n }}</p> }
          </div>
          <div class="row">
            <label class="chk"><input type="checkbox" [(ngModel)]="onlyDiff" /> Show only differences</label>
            <button class="btn" type="button" (click)="discard()" [disabled]="busy()">Discard</button>
            <button class="btn primary" type="button" (click)="apply()" [disabled]="busy() || !chosen()">{{ busy() ? 'Updating and recalculating…' : 'Update ' + chosen() + ' section(s)' }}</button>
          </div>
        </section>

        <section class="card scope">
          <label>Workbook of <select [ngModel]="hospital()" (ngModelChange)="hospital.set($event)" [disabled]="busy()">
            @for (h of hospitals.list.value() ?? []; track h.slug) { <option [value]="h.slug">{{ h.name }}</option> }
          </select><span class="faint">Its surgeon roster goes to this hospital.</span></label>
          <label>Baselines and targets go to <select [ngModel]="targetsTo()" (ngModelChange)="targetsTo.set($event)" [disabled]="busy()">
            <option value="group">The group (every hospital)</option>
            <option value="hospital">{{ hospitalName() }} only (overrides)</option>
          </select></label>
        </section>

        <div class="legend faint"><span class="sw added"></span> in the workbook only (added) <span class="sw removed"></span> current only (removed) <span class="sw changed"></span> changed: current → workbook</div>

        <!-- Clinics -->
        <section class="card">
          <header class="sh">
            <label class="chk"><input type="checkbox" [(ngModel)]="use.clinics" [disabled]="!p.clinics" /> <h2>Clinics</h2></label>
            <span class="faint">{{ p.clinics ? count(clinicRows(), 'added') + ' added · ' + count(clinicRows(), 'removed') + ' removed · ' + count(clinicRows(), 'same') + ' unchanged' + (orderChanged() ? ' · order differs' : '') : 'not in the workbook' }}</span>
          </header>
          @if (p.clinics) {
            <table class="d">
              <thead><tr><th>Clinic</th><th>Change</th></tr></thead>
              <tbody>
                @for (r of clinicRows(); track r.name) {
                  @if (!onlyDiff || r.change !== 'same') { <tr [class]="r.change"><td>{{ r.name }}</td><td>{{ label(r.change) }}</td></tr> }
                } @empty { <tr><td colspan="2" class="faint">No clinics.</td></tr> }
                @if (onlyDiff && !count(clinicRows(), 'added') && !count(clinicRows(), 'removed')) { <tr><td colspan="2" class="faint">No difference{{ orderChanged() ? ' except the order' : '' }}.</td></tr> }
              </tbody>
            </table>
          }
        </section>

        <!-- Targets -->
        <section class="card">
          <header class="sh">
            <label class="chk"><input type="checkbox" [(ngModel)]="use.targets" [disabled]="!p.targets.length" /> <h2>Baselines and targets</h2></label>
            <span class="faint">{{ targetChanges() }} value(s) differ</span>
          </header>
          <table class="d">
            <thead><tr><th>KPI</th><th>Baseline — current</th><th>Baseline — workbook</th><th>Target — current</th><th>Target — workbook</th></tr></thead>
            <tbody>
              @for (r of targetRows(); track r.code) {
                @if (!onlyDiff || r.baseChanged || r.targetChanged) {
                  <tr>
                    <td>{{ r.code }} · {{ r.name }}</td>
                    <td [class.old]="r.baseChanged">{{ t(r.cur.baseline, r.unit) }}</td>
                    <td [class.changed]="r.baseChanged">{{ r.imp ? t(r.imp.baseline, r.unit) : 'not in the workbook' }}</td>
                    <td [class.old]="r.targetChanged">{{ t(r.cur.target, r.unit) }}</td>
                    <td [class.changed]="r.targetChanged">{{ r.imp ? t(r.imp.target, r.unit) : 'not in the workbook' }}</td>
                  </tr>
                }
              }
              @if (onlyDiff && !targetChanges()) { <tr><td colspan="5" class="faint">No difference.</td></tr> }
            </tbody>
          </table>
        </section>

        <!-- Surgeons -->
        <section class="card">
          <header class="sh">
            <label class="chk"><input type="checkbox" [(ngModel)]="use.surgeons" [disabled]="!p.surgeons" /> <h2>Surgeon roster</h2></label>
            <span class="faint">{{ p.surgeons ? count(surgeonRows(), 'added') + ' added · ' + count(surgeonRows(), 'removed') + ' removed · ' + count(surgeonRows(), 'changed') + ' changed · ' + count(surgeonRows(), 'same') + ' unchanged' : 'not in the workbook' }}</span>
          </header>
          @if (p.surgeons) {
            <div class="scroll">
              <table class="d">
                <thead><tr><th>Change</th>@for (f of SFIELDS; track f.key) { <th>{{ f.label }}</th> }</tr></thead>
                <tbody>
                  @for (r of surgeonRows(); track $index) {
                    @if (!onlyDiff || r.change !== 'same') {
                      <tr [class]="r.change === 'changed' ? '' : r.change">
                        <td>{{ label(r.change) }}</td>
                        @for (f of SFIELDS; track f.key) {
                          @if (r.change === 'changed' && r.fields.includes(f.key)) {
                            <td class="changed"><span class="was">{{ r.cur![f.key] || '—' }}</span> → <strong>{{ r.imp![f.key] || '—' }}</strong></td>
                          } @else { <td>{{ (r.imp ?? r.cur)![f.key] || '—' }}</td> }
                        }
                      </tr>
                    }
                  }
                  @if (onlyDiff && count(surgeonRows(), 'same') === surgeonRows().length) { <tr><td colspan="5" class="faint">No difference.</td></tr> }
                </tbody>
              </table>
            </div>
          }
        </section>

        <!-- Rejection mapping check -->
        <section class="card">
          <header class="sh"><h2>Rejection mapping (checked, not imported)</h2>
            @if (p.rules) { <span class="faint">The current mapping gives the workbook's category on {{ p.rules.agree }} of {{ p.rules.categorised }} categorised rejections.</span> }
          </header>
          @if (!p.rules) { <p class="faint">The workbook has no Rejection Reasons tab to check against.</p> }
          @else if (p.rules.mismatches.length) {
            <p class="muted">These rejections get another category (or none) from the current mapping. To change that, edit the <a routerLink="/settings/rules">rejection mapping</a>.</p>
            <table class="d">
              <thead><tr><th>Approval no</th><th>Last Remark</th><th>Workbook</th><th>Current mapping</th></tr></thead>
              <tbody>
                @for (m of p.rules.mismatches; track $index) {
                  <tr><td>{{ m.approvalNo }}</td><td>{{ m.remark }}</td><td class="changed">{{ m.workbookCategory }}</td><td class="old">{{ m.mappingCategory ?? 'No rule matches' }}</td></tr>
                }
              </tbody>
            </table>
          } @else { <p class="faint">No difference.</p> }
        </section>
      }
    </v-page>
  `,
  styles: `
    .scope { display: flex; gap: 18px; flex-wrap: wrap; margin-bottom: 14px; }
    .scope label { display: grid; gap: 4px; font-size: 13px; font-weight: 600; color: var(--text-2); }
    .scope label span { font-weight: 400; font-size: 12px; }
    .row { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin-top: 12px; }
    .import-bar { display: flex; justify-content: space-between; gap: 16px; flex-wrap: wrap; align-items: flex-start; position: sticky; top: 64px; z-index: 5; }
    .import-bar .row { margin-top: 0; }
    .note { margin: 4px 0 0; font-size: 12px; }
    section.card { margin-bottom: 14px; }
    .sh { display: flex; align-items: baseline; gap: 12px; flex-wrap: wrap; margin-bottom: 8px; }
    .sh h2 { display: inline; margin: 0; font-size: 16px; }
    .chk { display: inline-flex; align-items: center; gap: 8px; cursor: pointer; font-size: 13px; }
    .scroll { overflow-x: auto; }
    table.d { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.d th, table.d td { text-align: left; padding: 9px 10px; border-bottom: 1px solid var(--border); vertical-align: top; }
    table.d th { color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; }
    tr.added td { background: color-mix(in srgb, var(--good) 14%, transparent); }
    tr.removed td { background: color-mix(in srgb, var(--bad) 12%, transparent); text-decoration: line-through; text-decoration-color: color-mix(in srgb, var(--bad) 60%, transparent); }
    td.changed { background: color-mix(in srgb, var(--warn, #d97706) 18%, transparent); font-weight: 600; }
    td.old { color: var(--text-3); }
    .was { color: var(--text-3); text-decoration: line-through; font-weight: 400; }
    .legend { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; font-size: 12px; margin: 0 0 10px; }
    .sw { display: inline-block; width: 12px; height: 12px; border-radius: 3px; margin-left: 8px; }
    .sw.added { background: color-mix(in srgb, var(--good) 35%, transparent); }
    .sw.removed { background: color-mix(in srgb, var(--bad) 30%, transparent); }
    .sw.changed { background: color-mix(in srgb, var(--warn, #d97706) 40%, transparent); }
  `,
})
export class SettingsImportPage {
  about = signal(false);
  private api = inject(Api);
  private ask = inject(Confirm);
  private store = inject(WeekStore);
  hospitals = inject(HospitalStore);
  private version = signal(0);
  /** The hospital the workbook is of (its roster); targets go to the group or to this hospital. */
  hospital = signal<string | null>(this.hospitals.slug());
  targetsTo = signal<'group' | 'hospital'>('group');
  hospitalName = () => this.hospitals.list.value()?.find(h => h.slug === this.hospital())?.name ?? 'the hospital';
  current = apiResource<Settings>(() => { this.version(); return this.hospital() ? 'kpi/settings' : null; }, () => ({ hospital: this.hospital() }));
  SFIELDS = SFIELDS;
  file = signal<File | null>(null);
  preview = signal<Preview | null>(null);
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  onlyDiff = true;
  use = { clinics: false, targets: false, surgeons: false };

  clinicRows = computed<ClinicRow[]>(() => {
    const p = this.preview(), cur = this.current.value()?.clinicsA ?? [];
    if (!p?.clinics) return [];
    const curSet = new Set(cur.map(norm)), impSet = new Set(p.clinics.map(norm));
    return [
      ...p.clinics.map(name => ({ name, change: (curSet.has(norm(name)) ? 'same' : 'added') as Change })),
      ...cur.filter(c => !impSet.has(norm(c))).map(name => ({ name, change: 'removed' as Change })),
    ];
  });
  orderChanged = computed(() => {
    const p = this.preview(), cur = this.current.value()?.clinicsA ?? [];
    if (!p?.clinics) return false;
    const common = (a: string[], b: string[]) => a.map(norm).filter(x => b.map(norm).includes(x));
    return common(p.clinics, cur).join('|') !== common(cur, p.clinics).join('|');
  });
  targetRows = computed<TargetRow[]>(() => {
    const p = this.preview(), toGroup = this.targetsTo() === 'group';
    // The value that applies now: the group's, or the hospital's override (else the group's).
    const cur = (this.current.value()?.targets ?? []).filter(c => p?.targets.some(t => t.code === c.code))
      .map(c => toGroup ? { ...c, baseline: c.groupBaseline ?? null, target: c.groupTarget ?? null } : c);
    return cur.map(c => {
      const imp = p?.targets.find(t => t.code === c.code) ?? null;
      return { code: c.code, name: c.name, unit: c.unit, cur: c, imp,
        baseChanged: !!imp && !same(c.baseline, imp.baseline), targetChanged: !!imp && !same(c.target, imp.target) };
    });
  });
  targetChanges = computed(() => this.targetRows().reduce((n, r) => n + (r.baseChanged ? 1 : 0) + (r.targetChanged ? 1 : 0), 0));
  /** A surgeon is the same person when the employee # matches, otherwise the name. */
  surgeonRows = computed<SurgeonRow[]>(() => {
    const p = this.preview(), cur = this.current.value()?.surgeons ?? [];
    if (!p?.surgeons) return [];
    const key = (s: SurgeonDto) => s.employeeNo?.trim() ? `#${s.employeeNo.trim()}` : norm(s.displayName);
    const left = new Map<string, SurgeonDto[]>();
    for (const c of cur) left.set(key(c), [...(left.get(key(c)) ?? []), c]);
    const rows: SurgeonRow[] = p.surgeons.map(imp => {
      const list = left.get(key(imp));
      const c = list?.shift() ?? null;
      if (!c) return { cur: null, imp, change: 'added' as Change, fields: [] };
      const fields = SFIELDS.map(f => f.key).filter(k => norm(c[k]) !== norm(imp[k]));
      return { cur: c, imp, change: (fields.length ? 'changed' : 'same') as Change, fields };
    });
    for (const list of left.values()) for (const c of list) rows.push({ cur: c, imp: null, change: 'removed', fields: [] });
    return rows;
  });
  totalChanges = computed(() => {
    const c = this.clinicRows().filter(r => r.change !== 'same').length + (this.orderChanged() ? 1 : 0);
    return c + this.targetChanges() + this.surgeonRows().filter(r => r.change !== 'same').length;
  });
  chosen = (): number => (this.use.clinics ? 1 : 0) + (this.use.targets ? 1 : 0) + (this.use.surgeons ? 1 : 0);

  t(v: number | null, unit: string): string { return kpiText(v, unit); }
  count(rows: { change: Change }[], c: Change): number { return rows.filter(r => r.change === c).length; }
  label(c: Change): string { return { same: 'unchanged', added: 'added', removed: 'removed', changed: 'changed' }[c]; }

  /** A file was dropped or chosen: read it straight away and show the preview. */
  picked(f: File | null): void {
    this.file.set(f);
    if (f) void this.read(f);
  }

  private async read(f: File): Promise<void> {
    const body = new FormData();
    body.append('file', f);
    this.busy.set(true); this.error.set(null); this.notice.set(null);
    try {
      const p = await firstValueFrom(this.api.post<Preview>('kpi/settings/import/preview', body));
      this.preview.set(p);
      // Tick the sections that would change something.
      this.use = {
        clinics: !!p.clinics && (this.clinicRows().some(r => r.change !== 'same') || this.orderChanged()),
        targets: this.targetChanges() > 0,
        surgeons: !!p.surgeons && this.surgeonRows().some(r => r.change !== 'same'),
      };
    } catch (e) { this.error.set(toApiError(e).message); this.file.set(null); }
    finally { this.busy.set(false); }
  }

  discard(): void {
    this.preview.set(null); this.file.set(null); this.error.set(null);
    this.notice.set('Discarded: nothing was changed.');
  }

  async apply(): Promise<void> {
    const p = this.preview(), cur = this.current.value();
    if (!p || !cur) return;
    const toGroup = this.targetsTo() === 'group';
    // Targets of the group are saved without a hospital; clinics, roster and hospital overrides with it.
    const groupBody: Record<string, unknown> = {}, hospitalBody: Record<string, unknown> = { hospital: this.hospital() };
    if (this.use.clinics && p.clinics) hospitalBody['clinicsA'] = p.clinics;
    if (this.use.targets) {
      const rows = cur.targets.map(c => {
        const imp = p.targets.find(t => t.code === c.code);
        const now = toGroup ? { ...c, baseline: c.groupBaseline ?? null, target: c.groupTarget ?? null } : c;
        return imp ? { ...now, baseline: imp.baseline, target: imp.target } : now;
      });
      (toGroup ? groupBody : hospitalBody)['targets'] = rows;
    }
    if (this.use.surgeons && p.surgeons) hospitalBody['surgeons'] = p.surgeons;
    const sections = [
      this.use.clinics && p.clinics ? 'clinics (list A)' : null,
      this.use.targets ? (toGroup ? "the group's baselines and targets" : `${this.hospitalName()}'s baselines and targets`) : null,
      this.use.surgeons && p.surgeons ? `${this.hospitalName()}'s surgeon roster` : null,
    ].filter(Boolean).join(', ');
    if (!await this.ask.ask({ title: 'Replace the settings?', message: `The ${sections} are replaced with the workbook's. The weeks are recalculated.`, ok: 'Replace' })) return;
    this.busy.set(true); this.error.set(null);
    try {
      if (Object.keys(groupBody).length) await firstValueFrom(this.api.put<Settings>('kpi/settings', groupBody));
      if (Object.keys(hospitalBody).length > 1) await firstValueFrom(this.api.put<Settings>('kpi/settings', hospitalBody));
      this.preview.set(null); this.file.set(null);
      this.version.update(v => v + 1);
      this.store.refresh();
      this.notice.set(`Updated ${sections} from ${p.fileName}. The weeks were recalculated.`);
    } catch (e) { this.error.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }
}
