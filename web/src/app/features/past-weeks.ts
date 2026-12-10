import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { toApiError } from '../core/auth';
import { PastWeekColumn, PastWeeksPreview, PastWeeksResult } from '../core/models';
import { HospitalStore } from '../core/hospital';
import { WeekStore } from '../core/week';
import { KpiDrop, dmy, kpiText } from '../shared/kpi';
import { UI } from '../shared/ui';

/** One week column of the workbook, with the user's choices. */
interface Pick { col: PastWeekColumn; use: boolean; weekStart: string; }

/** The Sunday on or before a yyyy-MM-dd date. */
const sunday = (v: string): string => {
  const d = new Date(v + 'T00:00:00Z');
  if (isNaN(d.getTime())) return v;
  d.setUTCDate(d.getUTCDate() - d.getUTCDay());
  return d.toISOString().slice(0, 10);
};

/** Read the past weeks of a compiled WDS workbook (KPI Ref week columns) and add them as weeks holding only their KPI values. */
@Component({
  selector: 'v-past-weeks',
  imports: [FormsModule, RouterLink, KpiDrop, ...UI],
  template: `
    <v-page [title]="(hospitals.current()?.name ?? '') + ' · Import past weeks'"
            purpose="Give the trends their history: read the week columns of a compiled WDS workbook (KPI Ref tab) and add each one as a week holding only its KPI values. Nothing is stored until you choose Import.">
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (done(); as d) {
        <section class="card" role="status">
          <h2>Imported</h2>
          <p>{{ d.created }} week(s) added · {{ d.replaced }} imported week(s) replaced@if (d.skipped.length) { · {{ d.skipped.length }} skipped }.</p>
          @if (d.skipped.length) { <ul class="faint">@for (s of d.skipped; track s) { <li>{{ s }}</li> }</ul> }
          <div class="row">
            <a class="btn primary" routerLink="/dashboards/trends" [queryParams]="{ hospital: hospitals.slug() }">Open trends</a>
            <a class="btn" routerLink="/weeks">Week history</a>
            <button class="btn" type="button" (click)="reset()">Import another workbook</button>
          </div>
        </section>
      } @else if (!preview()) {
        <section class="card">
          <v-kpi-drop label="Compiled WDS workbook" hint="Drop the ORT002_….xlsx with the past weeks on its KPI Ref tab, or browse" [required]="true" [disabled]="busy()"
                      [file]="file()" (fileChange)="picked($event)" />
          @if (busy()) { <p class="faint" role="status" style="margin:10px 0 0">Reading the workbook…</p> }
          <p class="faint">The weeks go to {{ hospitals.current()?.name }} (chosen at the top). A week that already has its files is never changed; adding a week's files later replaces its imported values.</p>
        </section>
      } @else {
        @let p = preview()!;
        <section class="card">
          <header class="bar">
            <div><strong>{{ p.fileName }}</strong> <span class="faint">· {{ p.weeks.length }} week column(s) with values</span>
              @for (n of p.notes; track n) { <p class="faint note">{{ n }}</p> }</div>
            <div class="row">
              <button class="btn" type="button" (click)="reset()" [disabled]="busy()">Discard</button>
              <button class="btn primary" type="button" (click)="importWeeks()" [disabled]="busy() || !canImport()">{{ busy() ? 'Importing…' : 'Import ' + chosen() + ' week(s)' }}</button>
            </div>
          </header>
          <p class="faint">Check each week start: the workbook's date labels are not always kept up to date. The week start is moved to its Sunday.</p>
          @if (problem(); as pr) { <p class="notice bad">{{ pr }}</p> }
          <div class="scroll">
            <table class="d">
              <thead>
                <tr><th>Import</th><th>Column</th><th>Label in the workbook</th><th>Week start (Sunday)</th><th>Already there</th>
                  @for (k of p.kpis; track k.code) { <th class="num" [title]="k.name">{{ k.code }}</th> }</tr>
              </thead>
              <tbody>
                @for (r of picks(); track r.col.col; let i = $index) {
                  <tr [class.off]="!r.use">
                    <td><input type="checkbox" [ngModel]="r.use" (ngModelChange)="set(i, { use: $event })" [disabled]="busy() || blocked(r)" [attr.aria-label]="'Import ' + r.col.header" /></td>
                    <td>{{ r.col.header }}</td>
                    <td>{{ r.col.label ?? '—' }}</td>
                    <td><input type="date" [ngModel]="r.weekStart" (ngModelChange)="set(i, { weekStart: $event })" [disabled]="busy()" [attr.aria-label]="'Week start of ' + r.col.header" />
                      @if (r.weekStart && sundayOf(r.weekStart) !== r.weekStart) { <span class="faint"> → {{ dmy(sundayOf(r.weekStart)) }}</span> }</td>
                    <td>@if (existingOf(r); as e) { {{ e.title }} <span class="faint">{{ e.imported ? '(imported: replaced)' : '(has its files: skipped)' }}</span> } @else { <span class="faint">—</span> }</td>
                    @for (k of p.kpis; track k.code) { <td class="num">{{ kpiText(r.col.values[k.code], k.unit) }}</td> }
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </section>
      }
    </v-page>
  `,
  styles: `
    .bar { display: flex; justify-content: space-between; gap: 16px; flex-wrap: wrap; align-items: flex-start; }
    .note { margin: 4px 0 0; }
    .row { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; }
    .scroll { overflow-x: auto; margin-top: 10px; }
    table.d { border-collapse: collapse; font-size: 13px; min-width: 100%; }
    table.d th { text-align: left; color: var(--text-3); font-weight: 650; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; padding: 9px 10px; border-bottom: 1px solid var(--border); white-space: nowrap; }
    table.d td { padding: 9px 10px; border-bottom: 1px solid var(--border); white-space: nowrap; }
    table.d .num { text-align: right; font-variant-numeric: tabular-nums; }
    tr.off td { color: var(--text-3); }
  `,
})
export class PastWeeksPage {
  private api = inject(Api);
  private store = inject(WeekStore);
  private router = inject(Router);
  hospitals = inject(HospitalStore);
  kpiText = kpiText; dmy = dmy; sundayOf = sunday;
  file = signal<File | null>(null);
  preview = signal<PastWeeksPreview | null>(null);
  picks = signal<Pick[]>([]);
  busy = signal(false);
  error = signal<string | null>(null);
  done = signal<PastWeeksResult | null>(null);
  constructor() { this.store.refresh(); }

  /** The hospital's week on a start, from the week list (so a changed start is checked too). */
  existingOf(r: Pick): { title: string; imported: boolean } | null {
    if (!r.weekStart) return null;
    const s = sunday(r.weekStart);
    const w = (this.store.weeks.value() ?? []).find(x => x.weekStart.slice(0, 10) === s);
    return w ? { title: w.title, imported: w.imported } : null;
  }
  blocked = (r: Pick) => this.existingOf(r)?.imported === false;
  chosen = computed(() => this.picks().filter(p => p.use && !this.blocked(p)).length);
  problem = computed(() => {
    const used = this.picks().filter(p => p.use && !this.blocked(p));
    if (used.some(p => !p.weekStart)) return 'Set the week start of every week to import.';
    const seen = new Set<string>();
    for (const p of used) { const s = sunday(p.weekStart); if (seen.has(s)) return `Two columns have the week of ${dmy(s)}.`; seen.add(s); }
    return null;
  });
  canImport = computed(() => this.chosen() > 0 && !this.problem());

  set(i: number, change: Partial<Pick>): void { this.picks.update(l => l.map((p, j) => j === i ? { ...p, ...change } : p)); }

  async picked(f: File | null): Promise<void> {
    this.file.set(f); this.error.set(null);
    if (!f) return;
    const body = new FormData();
    body.append('file', f);
    body.append('hospital', this.hospitals.slug() ?? '');
    this.busy.set(true);
    try {
      const p = await firstValueFrom(this.api.post<PastWeeksPreview>('kpi/weeks/import/preview', body));
      this.preview.set(p);
      this.picks.set(p.weeks.map(col => ({ col, weekStart: col.weekStart ?? '', use: !col.existing || col.existingImported })));
    } catch (err) { this.error.set(toApiError(err).message); this.file.set(null); }
    finally { this.busy.set(false); }
  }

  async importWeeks(): Promise<void> {
    const f = this.file();
    if (!f || !this.canImport()) return;
    const body = new FormData();
    body.append('file', f);
    body.append('hospital', this.hospitals.slug() ?? '');
    body.append('weeks', JSON.stringify(this.picks().filter(p => p.use && !this.blocked(p)).map(p => ({ col: p.col.col, weekStart: sunday(p.weekStart) }))));
    this.busy.set(true); this.error.set(null);
    try {
      this.done.set(await firstValueFrom(this.api.post<PastWeeksResult>('kpi/weeks/import', body)));
      this.store.refresh();
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }

  reset(): void { this.file.set(null); this.preview.set(null); this.picks.set([]); this.done.set(null); this.error.set(null); }
}
