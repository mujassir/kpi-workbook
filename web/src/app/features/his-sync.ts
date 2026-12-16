import { Component, DestroyRef, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Api } from '../core/api';
import { toApiError } from '../core/auth';
import { Confirm } from '../shared/confirm';
import { Icon } from '../shared/icon';
import { UI } from '../shared/ui';
import {
  ControlsResponse, FailingWeek, HisProject, HospitalControl, HospitalWeek, JobsPage, LockedWeek, Mode, OverviewResponse, SOURCES, SOURCE_LABEL,
  SourceKind, SyncHospitalView, SyncJob, SyncRequest, ago, hhmm, localToIso, utc, weekRange, when,
} from './his-sync.models';
import { STYLES } from './kpi-formulas';

interface ModeForm { scope: 'global' | string; label: string; mode: 'Paused' | 'Stopped'; until: string; reason: string; }
interface GlobalDraft {
  applyToDashboards: boolean; currentWeekMinutes: number; recentWeeks: number; recentWeeksAt: string; backfillWeeks: number;
  backfillAnyTime: boolean; backfillFromHour: number; backfillToHour: number; maxParallelHospitals: number;
}
interface HospitalDraft { hospital: string; backfillFrom: string; }

/**
 * Settings → HIS sync (group admins). Status: is data flowing from HIS through the sync service into the KPI weeks, and
 * where is it stuck; run, backfill, retry, pause or stop. Settings: the hospitals to sync (HIS ProjectId → KPI hospital)
 * and every sync setting, with their change log. Everything is read from and written to the sync tables: the sync
 * service picks changes up within a minute, and its own status page only shows.
 */
@Component({
  selector: 'v-his-sync',
  imports: [FormsModule, RouterLink, Icon, ...UI],
  template: `
    <v-page title="HIS sync" purpose="The four reports pulled from HIS for each hospital, kept in sync, and turned into the weeks of the dashboards.">
      <ng-container actions>
        @if (o(); as ov) {
          <div class="tabs" role="tablist">
            <button role="tab" type="button" [class.on]="tab() === 'status'" [attr.aria-selected]="tab() === 'status'" (click)="tab.set('status')">Status</button>
            <button role="tab" type="button" [class.on]="tab() === 'settings'" [attr.aria-selected]="tab() === 'settings'" (click)="tab.set('settings')">Settings</button>
          </div>
        }
      </ng-container>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      @if (notice()) { <p class="notice good" role="status">{{ notice() }}</p> }
      @if (waiting().length) { <p class="notice" role="status">Requested: the sync service picks {{ waiting().length === 1 ? 'it' : 'them' }} up within a minute ({{ waitingText() }}).</p> }

      @if (!data()) { <div class="v-loading faint"><span class="v-spin" aria-hidden="true"></span>Loading…</div> }
      @else if (!data()!.configured) {
        <section class="card">
          <h2><v-icon name="his-sync" [size]="18" /> HIS sync is not set up</h2>
          <p class="help">The KPI app reads the sync service's tables from SQL Server. Set these in the KPI app's configuration, then restart it:</p>
          <table class="tg"><tbody>
            <tr><td><code>Sync__Enabled</code></td><td>true</td><td class="faint">{{ data()!.enabled ? 'set' : 'not set' }}</td></tr>
            <tr><td><code>ConnectionStrings__Sync</code></td><td>the SQL Server database with the sync schema (the KPI database once it runs on SQL Server)</td>
              <td class="faint">{{ data()!.hasConnection ? 'set' : 'not set' }}</td></tr>
            <tr><td><code>Sync__UiUrl</code></td><td>optional: the sync service's status page, for a link</td><td></td></tr>
          </tbody></table>
        </section>
      } @else if (data()!.error) {
        <p class="notice bad" role="alert">{{ data()!.error }}</p>
      } @else if (o(); as ov) {
        @if (ov.worker.offline) {
          <p class="notice bad" role="alert"><b>Sync service offline.</b> No heartbeat since {{ when(ov.worker.lastTickAt) }}: it is stopped or cannot reach the database. Nothing is pulled until it is back.</p>
        } @else if (ov.mode.effectiveMode !== 'Running') {
          <div class="notice warn row" role="status">
            <span><b>Sync {{ ov.mode.effectiveMode.toLowerCase() }}</b> by {{ ov.mode.changedBy || '—' }} at {{ when(ov.mode.changedAt) }}@if (ov.mode.reason) {: {{ ov.mode.reason }}}.
              @if (ov.mode.pausedUntil) { Resumes {{ when(ov.mode.pausedUntil) }}. }</span>
            <span class="sp"></span><button class="btn primary sm" type="button" (click)="resume('global')" [disabled]="busy()">Resume</button>
          </div>
        }

        @if (tab() === 'status') {
          <!-- Pipeline: HIS → sync service → KPI app -->
          <section class="card pipe">
            <div class="stage">
              <span class="dot" [class]="hisDot()"></span>
              <div><b>HIS</b><div class="faint">{{ reachable() }} of {{ ov.hospitals.length }} hospitals reachable</div>
                <div class="faint">hospital list read {{ ago(ov.worker.lastDirectoryRefreshAt) }}</div>
                @if (ov.worker.directoryError) { <div class="bad-t">{{ ov.worker.directoryError }}</div> }</div>
            </div>
            <span class="arrow">→</span>
            <div class="stage">
              <span class="dot" [class]="ov.worker.offline ? 'red' : ov.mode.effectiveMode === 'Running' ? 'green' : 'amber'"></span>
              <div><b>Sync service</b> <span class="faint">{{ ov.worker.offline ? 'Offline' : ov.mode.effectiveMode }} · heartbeat {{ ago(ov.worker.lastTickAt) }}</span>
                <div class="pbar" [title]="ov.worker.backfillDone + ' of ' + ov.worker.backfillTotal + ' weeks'"><i [style.width.%]="backfillPct()"></i></div>
                <div class="faint">Backfill {{ ov.worker.backfillDone }} / {{ ov.worker.backfillTotal }} weeks ({{ backfillPct() }}%) · window {{ ov.worker.backfillWindowOpen ? 'open' : 'closed' }}</div>
                <div class="faint">Next current-week pull {{ when(ov.worker.nextCurrentWeekRun) }} · recent weeks {{ when(ov.worker.nextRecentWeeksRun) }}</div></div>
            </div>
            <span class="arrow">→</span>
            <div class="stage">
              <span class="dot" [class]="applyDot()"></span>
              <div><b>KPI app</b> <span class="faint">{{ !ov.control.applyToDashboards ? 'Held: apply to dashboards is off' : (data()!.apply?.pending ?? 0) + ' weeks waiting to apply' }}</span>
                <div class="faint">Last applied {{ ago(data()!.apply?.lastAppliedAt) }} · checked {{ ago(data()!.apply?.lastRunAt) }}</div>
                @if (data()!.apply?.lastError) { <div class="bad-t">{{ data()!.apply?.lastError }}</div> }</div>
            </div>
          </section>
          <p class="faint small">
            {{ ov.counts.running }} running · {{ ov.counts.queued }} queued · {{ ov.counts.failed24h }} failed and {{ ov.counts.done24h }} done in 24 h
            @if (ov.counts.exceptions24h !== null) { · <b>Sync exceptions: {{ ov.counts.exceptions24h }} in the last 24 h</b>
              @if (data()!.uiUrl) { (<a [href]="data()!.uiUrl + '/errors'" target="_blank" rel="noopener">open the exception log</a>) } }
          </p>

          <div class="bar top">
            @if (ov.mode.mode === 'Running') {
              <div class="menu-wrap">
                <button class="btn" type="button" (click)="pauseMenu.set(!pauseMenu())" [attr.aria-expanded]="pauseMenu()" [disabled]="busy()">Pause ▾</button>
                @if (pauseMenu()) {
                  <div class="menu" role="menu">
                    <button role="menuitem" type="button" (click)="openMode('global', 'Paused', false)">Pause all</button>
                    <button role="menuitem" type="button" (click)="openMode('global', 'Paused', true)">Pause until…</button>
                    <button role="menuitem" type="button" class="danger" (click)="openMode('global', 'Stopped', false)">Stop now</button>
                  </div>
                }
              </div>
            } @else { <button class="btn primary" type="button" (click)="resume('global')" [disabled]="busy()">Resume</button> }
            <button class="btn" type="button" (click)="ask('run', null, 'Run all now', 'Pull the current week of every hospital now?')" [disabled]="busy()">Run all now</button>
            <button class="btn" type="button" (click)="ask('retry-failed', null, 'Retry failed', 'Pull every failed week again now?')" [disabled]="busy()">Retry failed</button>
            <button class="btn" type="button" (click)="request('refresh-hospitals', null)" [disabled]="busy()">Refresh hospitals</button>
            <button class="btn" type="button" (click)="applyNow()" [disabled]="busy()">Apply now</button>
            <span class="sp"></span>
            @if (data()!.uiUrl) { <a class="btn ghost" [href]="data()!.uiUrl" target="_blank" rel="noopener">Open sync service <v-icon name="arrow-right" [size]="14" /></a> }
          </div>

          <!-- Hospitals -->
          <section class="card">
            <h2>Hospitals <span class="faint">weeks pulled out of the backfill range · expand a row for its weeks</span></h2>
            @if (!ov.hospitals.length) {
              <p class="help">No hospitals to sync yet. Add them on the <a href="" (click)="$event.preventDefault(); tab.set('settings')">Settings</a> tab.</p>
            } @else {
              <div class="scroll">
                <table class="tg hs">
                  <thead><tr><th></th><th>Hospital</th>@for (k of sources; track k) { <th>{{ label[k] }}</th> }<th>KPI weeks</th><th class="act"><span class="sr">Actions</span></th></tr></thead>
                  <tbody>
                    @for (h of ov.hospitals; track h.projectId) {
                      <tr>
                        <td><button class="icon" type="button" (click)="toggleWeeks(h.hospital)" [attr.aria-expanded]="open() === h.hospital" [attr.aria-label]="'Weeks of ' + name(h.hospital)">{{ open() === h.hospital ? '▾' : '▸' }}</button></td>
                        <td>
                          <b>{{ name(h.hospital) }}</b> <span class="faint">ProjectId {{ h.projectId }}@if (h.hisName) { · {{ h.hisName }} }</span>
                          <div>
                            @if (!h.enabled) { <span class="badge off">Turned off</span> }
                            @else if (h.effectiveMode !== 'Running') { <span class="badge grey" [title]="h.reason || ''">Paused@if (h.changedBy) { by {{ h.changedBy }}}@if (h.pausedUntil) {, until {{ when(h.pausedUntil) }}}</span> }
                            @if (!h.applyToDashboards) { <span class="badge amber">Dashboards frozen</span> }
                          </div>
                          @if (h.reason && h.effectiveMode !== 'Running') { <div class="faint small">{{ h.reason }}</div> }
                          @for (p of h.problems; track p) { <div class="bad-t">{{ p }}</div> }
                        </td>
                        @for (c of h.sources; track c.source) {
                          <td [title]="c.lastError || ''">
                            <span class="badge" [class]="c.color">{{ c.on ? c.done + ' / ' + c.total : 'Off' }}</span>
                            <div class="faint small">@if (c.running) { running · }@if (c.queued) { {{ c.queued }} queued · }@if (c.failed) { <span class="bad-t">{{ c.failed }} failed</span> · }changed {{ ago(c.lastChangedAt) }}</div>
                          </td>
                        }
                        <td class="small">{{ originText(h.hospital) }}</td>
                        <td class="act">
                          <div class="menu-wrap">
                            <button class="btn ghost sm" type="button" (click)="rowMenu.set(rowMenu() === h.projectId ? null : h.projectId)" [attr.aria-expanded]="rowMenu() === h.projectId">Actions ▾</button>
                            @if (rowMenu() === h.projectId) {
                              <div class="menu right" role="menu">
                                <button role="menuitem" type="button" (click)="request('run', h.hospital)">Run now (current week)</button>
                                <button role="menuitem" type="button" (click)="ask('backfill', h.hospital, 'Backfill', 'Pull every week of the backfill again for ' + name(h.hospital) + '?')">Backfill (pull all weeks again)</button>
                                <button role="menuitem" type="button" (click)="request('retry-failed', h.hospital)">Retry failed</button>
                                @if (h.mode === 'Paused') { <button role="menuitem" type="button" (click)="resume(h.projectId)">Resume</button> }
                                @else { <button role="menuitem" type="button" (click)="openMode(h.projectId, 'Paused', true)">Pause…</button> }
                                <button role="menuitem" type="button" (click)="setHospital(h.projectId, { enabled: !h.enabled }, h.enabled ? name(h.hospital) + ' is turned off.' : name(h.hospital) + ' is turned on.')">{{ h.enabled ? 'Turn off' : 'Turn on' }}</button>
                                <div class="menu-sep">Reports</div>
                                @for (c of h.sources; track c.source) {
                                  <label class="chk mi"><input type="checkbox" [checked]="hospitalSourceOn(h.projectId, c.source)" (change)="setSource(h.projectId, c.source, $any($event.target).checked)" /> {{ label[c.source] }}</label>
                                }
                                <label class="chk mi"><input type="checkbox" [checked]="h.applyToDashboards" (change)="setHospital(h.projectId, { applyToDashboards: $any($event.target).checked }, 'Saved.')" /> Apply to dashboards</label>
                              </div>
                            }
                          </div>
                        </td>
                      </tr>
                      @if (open() === h.hospital) {
                        <tr class="sub"><td></td><td [attr.colspan]="7">
                          @if (!weeks()) { <span class="faint">Loading…</span> } @else {
                            <div class="scroll tall">
                              <table class="tg inner">
                                <thead><tr><th>Week</th><th>KPI week</th>@for (k of sources; track k) { <th>{{ label[k] }}</th> }<th class="act"></th></tr></thead>
                                <tbody>
                                  @for (w of weeks()!; track w.weekStart) {
                                    <tr>
                                      <td class="nowrap">{{ weekRange(w.weekStart) }}</td>
                                      <td>@if (w.week; as kw) { <a [routerLink]="['/weeks', kw.id]">{{ kw.title }}</a> <span class="badge" [class]="originCls(kw.origin)">{{ originLabel(kw.origin) }}</span>
                                        @if (kw.syncedAt) { <div class="faint small">synced {{ ago(kw.syncedAt) }}</div> } } @else { <span class="faint">—</span> }</td>
                                      @for (c of w.sources; track c.source) {
                                        <td [title]="c.error || ''"><span class="badge" [class]="cellCls(c.job || c.status)">{{ c.job || c.status || 'Not pulled' }}</span>
                                          @if (c.status) { <div class="faint small">{{ c.rowCount }} rows · {{ ago(c.lastCheckedAt) }}</div> }</td>
                                      }
                                      <td class="act nowrap">
                                        <button class="btn ghost sm" type="button" (click)="request('run', h.hospital, null, w.weekStart)" [disabled]="busy()">Re-sync</button>
                                        @if (w.week && w.week.origin === 'upload' && !w.week.imported) {
                                          <button class="btn ghost sm" type="button" (click)="switchToSync(w.week.id, w.week.title)" [disabled]="busy()">Switch to HIS sync</button>
                                        }
                                      </td>
                                    </tr>
                                  }
                                </tbody>
                              </table>
                            </div>
                          }
                        </td></tr>
                      }
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>

          <div class="split">
            <section class="card">
              <h2>Now syncing <span class="faint">{{ running()?.total ?? 0 }} running · {{ queued()?.total ?? 0 }} queued{{ triggerText() }}</span></h2>
              @if (running()?.jobs?.length) {
                <table class="tg"><thead><tr><th>Hospital</th><th>Report</th><th>Week</th><th>Trigger</th><th>Started</th></tr></thead><tbody>
                  @for (j of running()!.jobs; track j.id) { <tr><td>{{ name(j.hospital) }}</td><td>{{ label[j.source] }}</td><td class="nowrap">{{ weekRange(j.weekStart) }}</td><td>{{ j.trigger }}</td><td>{{ ago(j.startedAt) }}</td></tr> }
                </tbody></table>
              } @else { <p class="faint">Nothing is running.</p> }
              @if (queued()?.jobs?.length) {
                <h3>Next in the queue</h3>
                <table class="tg"><tbody>
                  @for (j of queued()!.jobs; track j.id) { <tr><td>{{ name(j.hospital) }}</td><td>{{ label[j.source] }}</td><td class="nowrap">{{ weekRange(j.weekStart) }}</td><td>{{ j.trigger }}</td></tr> }
                </tbody></table>
              }
            </section>

            <section class="card">
              <h2>Needs attention</h2>
              @if (!failing().length && !locked().length && !missing().length) { <p class="faint">Nothing needs attention.</p> }
              @if (missing().length) {
                <h3>Not found in HIS</h3>
                @for (m of missing(); track m) { <div class="bad-t">{{ m }}</div> }
              }
              @if (failing().length) {
                <h3 class="row">Failed weeks <span class="sp"></span><button class="btn ghost sm" type="button" (click)="request('retry-failed', null)" [disabled]="busy()">Retry all</button></h3>
                <div class="scroll tall"><table class="tg"><tbody>
                  @for (f of failing(); track f.hospitalSlug + f.source + f.weekStart) {
                    <tr><td>{{ name(f.hospitalSlug) }}<div class="faint small">{{ label[f.source] }} · {{ weekRange(f.weekStart) }}</div></td>
                      <td class="bad-t">{{ f.error }}<div class="faint small">{{ f.attempts }} failed in a row · next retry {{ when(f.nextRetryAt) }}</div></td>
                      <td class="act"><button class="btn ghost sm" type="button" (click)="request('run', f.hospitalSlug, f.source, f.weekStart)" [disabled]="busy()">Retry</button></td></tr>
                  }
                </tbody></table></div>
              }
              @if (locked().length) {
                <h3>Uploaded weeks HIS also has</h3>
                <p class="help">The sync leaves weeks uploaded by hand alone. Switch one to HIS sync to have its rows replaced by HIS's.</p>
                <table class="tg"><tbody>
                  @for (w of locked(); track w.id) {
                    <tr><td><a [routerLink]="['/weeks', w.id]">{{ w.title }}</a><div class="faint small">{{ w.hospitalName }} · uploaded by {{ w.createdBy }}</div></td>
                      <td class="act"><button class="btn ghost sm" type="button" (click)="switchToSync(w.id, w.title)" [disabled]="busy()">Switch to HIS sync</button></td></tr>
                  }
                </tbody></table>
              }
            </section>
          </div>

          <div class="split">
            <section class="card">
              <h2>Recently applied <span class="faint">by the KPI app, last batch</span></h2>
              @if (data()!.apply?.lastBatch?.length) {
                <table class="tg"><tbody>
                  @for (b of data()!.apply!.lastBatch; track b.hospital) {
                    <tr><td><b>{{ name(b.hospital) }}</b></td><td>{{ b.created }} created · {{ b.updated }} updated · {{ b.unchanged }} unchanged
                      @for (x of b.locked; track x) { <div class="faint small">Locked: {{ x }}</div> }
                      @for (x of b.rejected; track x) { <div class="bad-t">Rejected: {{ x }}</div> }
                      @for (x of b.waiting; track x) { <div class="faint small">{{ x }}</div> }</td></tr>
                  }
                </tbody></table>
              } @else { <p class="faint">No weeks applied yet.</p> }
            </section>
            <section class="card">
              <h2>Recent sync jobs</h2>
              <div class="scroll tall"><table class="tg"><tbody>
                @for (j of recent(); track j.id) {
                  <tr><td class="nowrap">{{ when(j.finishedAt) }}</td><td>{{ name(j.hospital) }}<div class="faint small">{{ label[j.source] }} · {{ weekRange(j.weekStart) }}</div></td>
                    <td><span class="badge" [class]="cellCls(j.status)">{{ j.status === 'Done' ? (j.changed ? 'Changed' : 'Unchanged') : j.status }}</span>
                      @if (j.error) { <div class="bad-t">{{ j.error }}</div> }</td><td class="small">{{ j.rowCount ?? '—' }} rows</td></tr>
                } @empty { <tr><td class="faint">No jobs yet.</td></tr> }
              </tbody></table></div>
              @if (requests().length) {
                <h3>Requests</h3>
                <table class="tg"><tbody>
                  @for (r of requests(); track r.id) {
                    <tr><td class="nowrap">{{ when(r.createdAt) }}</td><td>{{ r.requestedBy }}</td><td>{{ requestText(r) }}</td>
                      <td>@if (r.doneAt) { <span class="badge green">Done</span><div class="faint small">{{ r.result }}</div> } @else { <span class="badge grey">Waiting for the worker</span> }</td></tr>
                  }
                </tbody></table>
              }
            </section>
          </div>
        } @else {
          <!-- Settings -->
          @if (controls(); as c) {
            <section class="card">
              <h2>Hospitals to sync <span class="faint">HIS project (STP_Project) → KPI hospital</span></h2>
              <p class="help">Only these hospitals are pulled. A new one starts paused: check it, then resume it to start its backfill. Removing one keeps its synced weeks, which are then no longer refreshed.</p>
              <div class="row" style="margin-bottom:10px">
                <button class="btn primary" type="button" (click)="openAdd()" [disabled]="busy()">Add hospital</button>
                <button class="btn" type="button" (click)="request('refresh-hospitals', null)" [disabled]="busy()">Refresh hospitals</button>
                <span class="faint small">HIS hospital list read {{ ago(o()?.worker?.lastDirectoryRefreshAt) }}</span>
              </div>
              <div class="scroll"><table class="tg">
                <thead><tr><th>ProjectId</th><th>HIS name</th><th>SetupId</th><th>KPI hospital</th><th>State</th><th>In HIS</th><th class="act"></th></tr></thead>
                <tbody>
                  @for (h of c.hospitals; track h.projectId) {
                    <tr>
                      <td><code>{{ h.projectId }}</code></td>
                      <td>{{ view(h.projectId)?.hisName || '—' }}</td>
                      <td>{{ view(h.projectId)?.setupId || '—' }}</td>
                      <td>{{ name(h.hospitalSlug) }}</td>
                      <td>@if (!h.enabled) { <span class="badge off">Off</span> } @else if (h.mode === 'Paused') { <span class="badge grey">Paused</span> } @else { <span class="badge green">Running</span> }</td>
                      <td>@if (view(h.projectId)?.foundInHis) { <span class="badge green">Found</span> <span class="faint small">{{ ago(view(h.projectId)?.hisSeenAt) }}</span> }
                        @else { <span class="badge red">Not found in STP_Project</span> }</td>
                      <td class="act"><button class="btn ghost sm danger" type="button" (click)="removeHospital(h)" [disabled]="busy()">Remove</button></td>
                    </tr>
                  } @empty { <tr><td colspan="7" class="faint">No hospitals to sync yet.</td></tr> }
                </tbody>
              </table></div>
            </section>

            @if (g(); as d) {
              <section class="card">
                <h2>Whole sync @if (c.control?.updatedBy) { <span class="faint">changed by {{ c.control!.updatedBy }} {{ ago(c.control!.updatedAt) }}</span> }</h2>
                <div class="row" style="margin-bottom:12px">
                  <span>Mode: <b>{{ c.control?.mode }}</b>@if (c.control?.pausedUntil) { until {{ when(c.control!.pausedUntil) }} }@if (c.control?.reason) { · {{ c.control!.reason }} }</span>
                  @if (c.control?.mode === 'Running') {
                    <button class="btn sm" type="button" (click)="openMode('global', 'Paused', true)">Pause…</button>
                    <button class="btn sm danger" type="button" (click)="openMode('global', 'Stopped', false)">Stop now…</button>
                  } @else { <button class="btn sm primary" type="button" (click)="resume('global')">Resume</button> }
                </div>
                <div class="grid2">
                  <label class="field">Current week every (minutes)
                    <input type="number" [min]="c.limits.currentWeekMinutes.min" [max]="c.limits.currentWeekMinutes.max" [ngModel]="d.currentWeekMinutes" (ngModelChange)="patchG({ currentWeekMinutes: +$event })" />
                    <span class="hint">{{ c.limits.currentWeekMinutes.min }}–{{ c.limits.currentWeekMinutes.max }} · default {{ c.defaults?.currentWeekMinutes }}</span></label>
                  <label class="field">Recent weeks pulled nightly
                    <input type="number" [min]="c.limits.recentWeeks.min" [max]="c.limits.recentWeeks.max" [ngModel]="d.recentWeeks" (ngModelChange)="patchG({ recentWeeks: +$event })" />
                    <span class="hint">{{ c.limits.recentWeeks.min }}–{{ c.limits.recentWeeks.max }} closed weeks · default {{ c.defaults?.recentWeeks }}</span></label>
                  <label class="field">Recent weeks at
                    <input type="time" [ngModel]="d.recentWeeksAt" (ngModelChange)="patchG({ recentWeeksAt: $event })" />
                    <span class="hint">server time · default {{ c.defaults ? hhmm(c.defaults.recentWeeksAtMinute) : '—' }}</span></label>
                  <label class="field">Backfill weeks
                    <input type="number" [min]="c.limits.backfillWeeks.min" [max]="c.limits.backfillWeeks.max" [ngModel]="d.backfillWeeks" (ngModelChange)="patchG({ backfillWeeks: +$event })" />
                    <span class="hint">how far back · raising it queues the extra weeks; lowering it deletes nothing · default {{ c.defaults?.backfillWeeks }}</span></label>
                  <div class="field">Backfill window
                    <label class="chk"><input type="checkbox" [ngModel]="d.backfillAnyTime" (ngModelChange)="patchG({ backfillAnyTime: $event })" /> Any time</label>
                    @if (!d.backfillAnyTime) {
                      <span class="row">from <input type="number" min="0" max="23" class="hr" [ngModel]="d.backfillFromHour" (ngModelChange)="patchG({ backfillFromHour: +$event })" />:00
                        to <input type="number" min="0" max="23" class="hr" [ngModel]="d.backfillToHour" (ngModelChange)="patchG({ backfillToHour: +$event })" />:00</span>
                    }
                    <span class="hint">server time; may wrap midnight</span></div>
                  <label class="field">Max parallel hospitals
                    <input type="number" [min]="c.limits.maxParallelHospitals.min" [max]="c.limits.maxParallelHospitals.max" [ngModel]="d.maxParallelHospitals" (ngModelChange)="patchG({ maxParallelHospitals: +$event })" />
                    <span class="hint">{{ c.limits.maxParallelHospitals.min }}–{{ c.limits.maxParallelHospitals.max }} · load on the network and HIS · default {{ c.defaults?.maxParallelHospitals }}</span></label>
                  <label class="chk wide"><input type="checkbox" [ngModel]="d.applyToDashboards" (ngModelChange)="patchG({ applyToDashboards: $event })" />
                    <span><b>Apply to dashboards</b> — off: the sync keeps pulling, but weeks do not change until it is on again (e.g. during month-end reporting).</span></label>
                  <label class="field wide">Reason for the change <span class="faint">(optional, in the change log)</span><input [(ngModel)]="gReason" maxlength="500" /></label>
                </div>
                <div class="row">
                  <button class="btn primary" type="button" (click)="saveGlobal()" [disabled]="busy() || !gDirty()">Save</button>
                  <button class="btn" type="button" (click)="resetG()" [disabled]="busy() || !gDirty()">Undo</button>
                  <span class="sp"></span>
                  <button class="btn ghost" type="button" (click)="resetDefaults()" [disabled]="busy()">Reset to defaults</button>
                </div>
              </section>
            }

            @for (h of c.hospitals; track h.projectId) {
              <section class="card">
                <h2>{{ name(h.hospitalSlug) }} <span class="faint">ProjectId {{ h.projectId }}@if (h.updatedBy) { · changed by {{ h.updatedBy }} {{ ago(h.updatedAt) }} }</span></h2>
                <div class="row" style="margin-bottom:10px">
                  <label class="chk"><input type="checkbox" [checked]="h.enabled" (change)="setHospital(h.projectId, { enabled: $any($event.target).checked }, 'Saved.')" /> Enabled</label>
                  <span>Mode: <b>{{ h.mode }}</b>@if (h.pausedUntil) { until {{ when(h.pausedUntil) }} }@if (h.reason) { · {{ h.reason }} }</span>
                  @if (h.mode === 'Paused') { <button class="btn sm primary" type="button" (click)="resume(h.projectId)" [disabled]="busy()">Resume</button> }
                  @else { <button class="btn sm" type="button" (click)="openMode(h.projectId, 'Paused', true)" [disabled]="busy()">Pause…</button> }
                </div>
                <div class="row" style="margin-bottom:10px">
                  <span class="faint">Reports:</span>
                  @for (k of sources; track k) {
                    <label class="chk"><input type="checkbox" [checked]="srcOn(h, k)" (change)="setSource(h.projectId, k, $any($event.target).checked)" /> {{ label[k] }}</label>
                  }
                  <label class="chk"><input type="checkbox" [checked]="h.applyToDashboards" (change)="setHospital(h.projectId, { applyToDashboards: $any($event.target).checked }, 'Saved.')" /> Apply to dashboards</label>
                </div>
                @if (hd()[h.projectId]; as d) {
                  <div class="grid2">
                    <label class="field">KPI hospital
                      <select [ngModel]="d.hospital" (ngModelChange)="patchH(h.projectId, { hospital: $event })" [disabled]="h.mode !== 'Paused'">
                        @for (k of data()!.kpiHospitals; track k.slug) { <option [value]="k.slug">{{ k.name }}</option> }
                      </select>
                      <span class="hint">{{ h.mode !== 'Paused' ? 'Pause the hospital to change it.' : 'Weeks already synced stay with the old hospital.' }}</span></label>
                    <label class="field">Backfill from
                      <input type="date" [ngModel]="d.backfillFrom" (ngModelChange)="patchH(h.projectId, { backfillFrom: $event })" />
                      <span class="hint">blank = the whole backfill · e.g. when the hospital went live on HIS</span></label>
                  </div>
                  <button class="btn sm primary" type="button" (click)="saveHospital(h)" [disabled]="busy() || !hDirty(h)">Save</button>
                }
              </section>
            }

            <section class="card">
              <h2>Reports <span class="faint">for every hospital</span></h2>
              <table class="tg"><thead><tr><th>Report</th><th>Enabled</th><th>Command timeout (s)</th><th></th></tr></thead><tbody>
                @for (s of c.sources; track s.kind) {
                  <tr><td>{{ label[s.kind] }}</td>
                    <td><input type="checkbox" [checked]="s.enabled" (change)="saveSource(s.kind, { enabled: $any($event.target).checked })" /></td>
                    <td><input type="number" class="num-in" [min]="c.limits.commandTimeoutSec.min" [max]="c.limits.commandTimeoutSec.max" [value]="s.commandTimeoutSec" #to />
                      <span class="hint">default {{ s.defaultCommandTimeoutSec }}</span></td>
                    <td><button class="btn ghost sm" type="button" (click)="saveSource(s.kind, { commandTimeoutSec: +to.value })" [disabled]="busy() || +to.value === s.commandTimeoutSec">Save</button></td></tr>
                }
              </tbody></table>
            </section>

            <section class="card">
              <h2 class="row">Change log <span class="sp"></span>
                <select [ngModel]="logScope()" (ngModelChange)="logScope.set($event); loadControls()">
                  <option value="">All</option><option value="global">Whole sync</option>
                  @for (h of c.hospitals; track h.projectId) { <option [value]="'hospital:' + h.projectId">{{ name(h.hospitalSlug) }}</option> }
                  @for (k of sources; track k) { <option [value]="'source:' + k">{{ label[k] }}</option> }
                </select></h2>
              <div class="scroll tall"><table class="tg"><tbody>
                @for (l of c.log; track l.id) {
                  <tr><td class="nowrap">{{ when(l.at) }}</td><td>{{ l.userName }}</td><td>{{ scopeText(l.scope) }}</td>
                    <td>{{ l.setting }}: {{ l.oldValue ?? '—' }} → <b>{{ l.newValue ?? '—' }}</b>@if (l.reason) { <div class="faint small">{{ l.reason }}</div> }</td></tr>
                } @empty { <tr><td class="faint">No changes yet.</td></tr> }
              </tbody></table></div>
            </section>
          } @else { <div class="v-loading faint"><span class="v-spin" aria-hidden="true"></span>Loading…</div> }
        }
      }
    </v-page>

    <!-- Pause / stop -->
    <dialog #modeDlg class="form-dlg" aria-label="Pause the sync" (close)="modeForm.set(null)">
      @if (modeForm(); as f) {
        <form (ngSubmit)="submitMode()">
          <div class="d-head"><h2>{{ f.mode === 'Stopped' ? 'Stop' : 'Pause' }} {{ f.label }}</h2><button type="button" class="icon" (click)="closeMode()" aria-label="Close">×</button></div>
          <div class="d-body">
            <p class="help">@if (f.mode === 'Stopped') { Running pulls ({{ o()?.counts?.running ?? 0 }} now) are cancelled and the queue is cleared. On resume, the sync works out again what is due. }
              @else { No new pulls start; running ones finish and the queue is kept. Nothing is lost: on resume, what is due is queued again. }</p>
            <div class="grid2">
              <label class="field">Until <span class="faint">(optional: resumes on its own)</span><input type="datetime-local" name="until" [(ngModel)]="f.until" /></label>
              <label class="field wide">Reason <span class="faint">(shown on both status pages)</span><input name="reason" [(ngModel)]="f.reason" maxlength="500" placeholder="e.g. HIS maintenance window" /></label>
            </div>
          </div>
          <div class="d-foot">
            <button type="button" class="btn" (click)="closeMode()">Cancel</button>
            <button type="submit" class="btn primary" [class.danger-b]="f.mode === 'Stopped'" [disabled]="busy()">{{ f.mode === 'Stopped' ? 'Stop now' : 'Pause' }}</button>
          </div>
        </form>
      }
    </dialog>

    <!-- Add hospital -->
    <dialog #addDlg class="form-dlg" aria-label="Add a hospital to sync" (close)="adding.set(false)">
      @if (adding()) {
        <form (ngSubmit)="submitAdd()">
          <div class="d-head"><h2>Add a hospital to sync</h2><button type="button" class="icon" (click)="closeAdd()" aria-label="Close">×</button></div>
          <div class="d-body">
            <label class="field">HIS project <span class="faint">(from STP_Project, read {{ ago(o()?.worker?.lastDirectoryRefreshAt) }})</span>
              <input name="q" [(ngModel)]="projectQuery" (ngModelChange)="searchProjects()" placeholder="Search by name, ProjectId or SetupId" autocomplete="off" /></label>
            <div class="pick">
              @for (p of projects(); track p.projectId) {
                <button type="button" class="pick-row" [class.on]="addProject() === p.projectId" [disabled]="!!p.usedBy" (click)="addProject.set(p.projectId)">
                  <b>{{ p.name || '(no name)' }}</b> <span class="faint">ProjectId {{ p.projectId }}@if (p.setupId) { · SetupId {{ p.setupId }} }</span>
                  @if (p.usedBy) { <span class="faint"> · already feeds {{ name(p.usedBy) }}</span> }
                  @if (!p.current) { <span class="bad-t"> · not in STP_Project at the last refresh</span> }
                </button>
              } @empty { <p class="faint">No HIS project found. Use Refresh hospitals, or type a ProjectId below.</p> }
            </div>
            <div class="grid2">
              <label class="field">ProjectId <input name="pid" [ngModel]="addProject()" (ngModelChange)="addProject.set($event)" maxlength="50" required autocomplete="off" /></label>
              <label class="field">KPI hospital it feeds
                <select name="slug" [ngModel]="addSlug()" (ngModelChange)="addSlug.set($event)" required>
                  <option value="" disabled>Choose…</option>
                  @for (k of data()?.kpiHospitals ?? []; track k.slug) { <option [value]="k.slug" [disabled]="usedSlug(k.slug)">{{ k.name }}{{ usedSlug(k.slug) ? ' (already fed)' : '' }}</option> }
                </select></label>
            </div>
            @if (addError()) { <p class="notice bad" role="alert">{{ addError() }}</p> }
          </div>
          <div class="d-foot">
            <button type="button" class="btn" (click)="request('refresh-hospitals', null)" [disabled]="busy()">Refresh hospitals</button>
            <span class="sp"></span>
            <button type="button" class="btn" (click)="closeAdd()">Cancel</button>
            <button type="submit" class="btn primary" [disabled]="busy() || !addProject().trim() || !addSlug()">Add (paused)</button>
          </div>
        </form>
      }
    </dialog>
  `,
  styles: STYLES + `
    .tabs { display: inline-flex; border: 1px solid var(--border); border-radius: 10px; overflow: hidden; }
    .tabs button { border: 0; background: var(--surface-solid); padding: 7px 16px; font: inherit; cursor: pointer; color: var(--text-2); }
    .tabs button.on { background: var(--accent-soft); color: var(--accent-strong); font-weight: 600; }
    .notice.warn { background: var(--warn-soft); color: var(--warn); border-radius: 10px; padding: 10px 14px; }
    .pipe { display: grid; grid-template-columns: 1fr auto 1fr auto 1fr; gap: 12px; align-items: start; }
    @media (max-width: 1000px) { .pipe { grid-template-columns: 1fr; } .pipe .arrow { display: none; } }
    .stage { display: flex; gap: 10px; align-items: flex-start; font-size: 13px; min-width: 0; }
    .stage > div { min-width: 0; }
    .stage b + span.faint, td > b + span.faint { margin-left: 6px; }
    .arrow { color: var(--text-3); font-size: 20px; padding-top: 2px; }
    .dot { width: 10px; height: 10px; border-radius: 50%; margin-top: 4px; flex: none; background: var(--text-3); }
    .dot.green { background: var(--good); } .dot.red { background: var(--bad); } .dot.amber { background: var(--warn); } .dot.blue { background: var(--info); }
    .pbar { height: 6px; background: var(--surface-3); border-radius: 99px; overflow: hidden; margin: 6px 0 4px; max-width: 320px; }
    .pbar > i { display: block; height: 100%; background: var(--accent); }
    .small { font-size: 12px; }
    .faint.small { margin-top: 2px; }
    .bad-t { color: var(--bad); font-size: 12px; overflow-wrap: anywhere; }
    .bar.top { position: static; margin: 0 0 14px; }
    .badge { display: inline-flex; align-items: center; gap: 5px; padding: 1px 8px; border-radius: 99px; font-size: 12px; white-space: nowrap; background: var(--surface-3); color: var(--text-2); }
    .badge::before { content: ""; width: 7px; height: 7px; border-radius: 50%; background: currentColor; }
    .badge.green { background: var(--good-soft); color: var(--good); } .badge.red { background: var(--bad-soft); color: var(--bad); }
    .badge.amber { background: var(--warn-soft); color: var(--warn); } .badge.blue { background: var(--info-soft); color: var(--info); }
    .badge.grey, .badge.off { background: var(--surface-3); color: var(--text-3); }
    .scroll { overflow-x: auto; } .scroll.tall { max-height: 420px; overflow-y: auto; }
    table.hs td { vertical-align: top; }
    tr.sub > td { background: var(--surface-2); }
    table.inner { background: var(--surface-solid); border-radius: 8px; }
    .act { text-align: right; white-space: nowrap; }
    .nowrap { white-space: nowrap; }
    .menu-wrap { position: relative; display: inline-block; }
    .menu { position: absolute; z-index: 20; top: calc(100% + 4px); left: 0; min-width: 220px; display: flex; flex-direction: column; padding: 6px;
      background: var(--surface-solid); border: 1px solid var(--border); border-radius: 10px; box-shadow: var(--shadow-lg); text-align: left; }
    .menu.right { left: auto; right: 0; }
    .menu > button { border: 0; background: none; font: inherit; text-align: left; padding: 7px 10px; border-radius: 6px; cursor: pointer; color: var(--text); }
    .menu > button:hover { background: var(--surface-hover); }
    .menu .danger, .btn.danger { color: var(--bad); }
    .menu .mi { padding: 5px 10px; }
    .menu-sep { font-size: 11px; color: var(--text-3); text-transform: uppercase; letter-spacing: .05em; padding: 8px 10px 2px; border-top: 1px solid var(--border); margin-top: 4px; }
    .btn.sm { padding: 4px 10px; font-size: 12.5px; }
    .btn.danger-b { background: var(--bad); border-color: var(--bad); color: var(--on-bad); }
    h3 { font-size: 13px; margin: 14px 0 6px; }
    .sp { flex: 1; }
    .field { display: flex; flex-direction: column; gap: 4px; font-size: 13px; font-weight: 600; }
    .hint { font-size: 12px; font-weight: 500; color: var(--text-3); }
    input.hr { width: 64px; } input.num-in { width: 90px; }
    .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    dialog.form-dlg { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg, 16px); background: var(--surface-solid); color: var(--text);
      box-shadow: var(--shadow-lg); width: min(680px, calc(100vw - 32px)); }
    dialog.form-dlg::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    .d-head { display: flex; align-items: center; gap: 10px; padding: 16px 20px; border-bottom: 1px solid var(--border); }
    .d-head h2 { margin: 0; flex: 1; font-size: 18px; }
    .d-body { padding: 16px 20px 4px; }
    .d-foot { display: flex; justify-content: flex-end; gap: 8px; padding: 12px 20px; border-top: 1px solid var(--border); }
    .pick { max-height: 240px; overflow: auto; border: 1px solid var(--border); border-radius: 10px; margin: 8px 0 12px; }
    .pick-row { display: block; width: 100%; text-align: left; border: 0; border-bottom: 1px solid var(--border); background: var(--surface-solid); padding: 8px 10px; font: inherit; cursor: pointer; color: var(--text); }
    .pick-row:last-child { border-bottom: 0; }
    .pick-row.on { background: var(--accent-soft); }
    .pick-row:disabled { opacity: .55; cursor: default; }
  `,
})
export class HisSyncPage {
  private api = inject(Api);
  private confirm = inject(Confirm);
  readonly sources = SOURCES;
  readonly label = SOURCE_LABEL;
  readonly when = when; readonly ago = ago; readonly weekRange = weekRange; readonly hhmm = hhmm;

  tab = signal<'status' | 'settings'>('status');
  data = signal<OverviewResponse | null>(null);
  o = computed(() => this.data()?.overview ?? null);
  running = signal<JobsPage | null>(null);
  queued = signal<JobsPage | null>(null);
  recent = signal<SyncJob[]>([]);
  failing = signal<FailingWeek[]>([]);
  requests = signal<SyncRequest[]>([]);
  locked = signal<LockedWeek[]>([]);
  controls = signal<ControlsResponse | null>(null);
  open = signal<string | null>(null);
  weeks = signal<HospitalWeek[] | null>(null);
  busy = signal(false);
  error = signal<string | null>(null);
  notice = signal<string | null>(null);
  pauseMenu = signal(false);
  rowMenu = signal<string | null>(null);
  logScope = signal('');
  /** Requests sent from this page that the worker has not done yet. */
  private sent = signal<number[]>([]);
  waiting = computed(() => this.requests().filter(r => this.sent().includes(r.id) && !r.doneAt));
  waitingText = computed(() => this.waiting().map(r => this.requestText(r)).join('; '));

  constructor() {
    void this.load();
    const timer = setInterval(() => void this.load(true), 10_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  // ── Loading ──
  async load(quiet = false): Promise<void> {
    try {
      const d = await firstValueFrom(this.api.get<OverviewResponse>('kpi/sync/overview'));
      this.data.set(d);
      if (!d.configured || d.error) return;
      const [running, queued, recent, failing, requests, locked] = await Promise.all([
        firstValueFrom(this.api.get<JobsPage>('kpi/sync/jobs', { status: 'Running', take: 50 })),
        firstValueFrom(this.api.get<JobsPage>('kpi/sync/jobs', { status: 'Queued', take: 10 })),
        firstValueFrom(this.api.get<JobsPage>('kpi/sync/jobs', { take: 20 })),
        firstValueFrom(this.api.get<FailingWeek[]>('kpi/sync/failing', { take: 50 })),
        firstValueFrom(this.api.get<SyncRequest[]>('kpi/sync/requests', { take: 10 })),
        firstValueFrom(this.api.get<LockedWeek[]>('kpi/sync/locked')),
      ]);
      this.running.set(running); this.queued.set(queued); this.recent.set(recent.jobs.filter(j => j.finishedAt));
      this.failing.set(failing); this.requests.set(requests); this.locked.set(locked);
      if (!this.controls() || !quiet) await this.loadControls();
      else if (!this.gDirty() && !this.anyHDirty()) await this.loadControls();
      if (this.open()) await this.loadWeeks(this.open()!);
      if (!quiet) this.error.set(null);
    } catch (e) { if (!quiet || !this.data()) this.error.set(toApiError(e).message); }
  }

  async loadControls(): Promise<void> {
    const c = await firstValueFrom(this.api.get<ControlsResponse>('kpi/sync/controls', { scope: this.logScope(), take: 100 }));
    this.controls.set(c);
    if (!this.gDirty()) this.resetG();
    const hd: Record<string, HospitalDraft> = {};
    for (const h of c.hospitals) hd[h.projectId] = this.hDirty(h) ? this.hd()[h.projectId] : { hospital: h.hospitalSlug, backfillFrom: h.backfillFrom?.slice(0, 10) ?? '' };
    this.hd.set(hd);
  }

  private async loadWeeks(slug: string): Promise<void> {
    this.weeks.set(await firstValueFrom(this.api.get<HospitalWeek[]>(`kpi/sync/hospitals/${encodeURIComponent(slug)}/weeks`, { weeks: 52 })));
  }

  async toggleWeeks(slug: string): Promise<void> {
    if (this.open() === slug) { this.open.set(null); return; }
    this.open.set(slug); this.weeks.set(null);
    try { await this.loadWeeks(slug); } catch (e) { this.error.set(toApiError(e).message); }
  }

  // ── Helpers for the template ──
  name = (slug: string | null) => this.data()?.kpiHospitals.find(h => h.slug === slug)?.name ?? slug ?? '—';
  view = (projectId: string): SyncHospitalView | undefined => this.o()?.hospitals.find(h => h.projectId === projectId);
  backfillPct = computed(() => { const w = this.o()?.worker; return w && w.backfillTotal ? Math.round(100 * w.backfillDone / w.backfillTotal) : 0; });
  reachable = computed(() => (this.o()?.hospitals ?? []).filter(h => h.foundInHis && !h.problems.some(p => /unreachable/i.test(p))).length);
  hisDot = computed(() => {
    const o = this.o();
    if (!o) return 'grey';
    if (o.worker.directoryError) return 'red';
    return o.hospitals.length && this.reachable() < o.hospitals.length ? 'amber' : 'green';
  });
  applyDot = computed(() => {
    const d = this.data();
    if (d?.apply?.lastError) return 'red';
    if (!this.o()?.control.applyToDashboards) return 'amber';
    return (d?.apply?.pending ?? 0) > 0 ? 'blue' : 'green';
  });
  missing = computed(() => (this.o()?.hospitals ?? []).flatMap(h => h.problems.filter(p => /STP_Project/.test(p)).map(p => `${this.name(h.hospital)}: ${p}`)));
  triggerText = computed(() => { const by = this.queued()?.queuedByTrigger ?? {}; const t = Object.entries(by).map(([k, v]) => `${k} ${v}`).join(' · '); return t ? ' (' + t + ')' : ''; });
  originText(slug: string): string {
    const o = this.data()?.weeksByOrigin?.[slug] ?? {};
    return [['sync', 'synced'], ['upload', 'uploaded'], ['imported', 'imported']].filter(([k]) => o[k]).map(([k, l]) => `${o[k]} ${l}`).join(' · ') || '—';
  }
  originLabel = (o: string) => o === 'sync' ? 'Synced' : o === 'imported' ? 'Imported' : 'Uploaded';
  originCls = (o: string) => o === 'sync' ? 'green' : o === 'imported' ? 'grey' : 'amber';
  cellCls = (s: string | null) => ({ Done: 'green', Failed: 'red', Running: 'blue', Queued: 'grey', Cancelled: 'grey' } as Record<string, string>)[s ?? ''] ?? 'grey';
  requestText(r: SyncRequest): string {
    const what = ({ run: 'Run', backfill: 'Backfill', 'retry-failed': 'Retry failed', 'refresh-hospitals': 'Refresh hospitals', 'cancel-running': 'Cancel running' } as Record<string, string>)[r.kind] ?? r.kind;
    return [what, r.hospitalSlug && this.name(r.hospitalSlug), r.source && this.label[r.source], r.fromWeek && weekRange(r.fromWeek)].filter(Boolean).join(' · ');
  }
  scopeText(scope: string): string {
    if (scope === 'global') return 'Whole sync';
    if (scope.startsWith('source:')) return this.label[scope.slice(7)] ?? scope;
    const pid = scope.replace('hospital:', '');
    const h = this.controls()?.hospitals.find(x => x.projectId === pid);
    return h ? this.name(h.hospitalSlug) : 'ProjectId ' + pid;
  }
  hospitalSourceOn(projectId: string, k: SourceKind): boolean {
    const h = this.controls()?.hospitals.find(x => x.projectId === projectId);
    return h ? this.srcOn(h, k) : true;
  }
  srcOn = (h: HospitalControl, k: SourceKind) => (h as unknown as Record<string, boolean>)[k + 'On'];
  usedSlug = (slug: string) => !!this.controls()?.hospitals.some(h => h.hospitalSlug === slug);

  // ── Actions ──
  private async act(done: string | null, call: () => Promise<unknown>): Promise<boolean> {
    this.busy.set(true); this.error.set(null); this.notice.set(null); this.pauseMenu.set(false); this.rowMenu.set(null);
    try { await call(); if (done) this.notice.set(done); await this.load(true); return true; }
    catch (e) { this.error.set(toApiError(e).message); return false; }
    finally { this.busy.set(false); }
  }

  async request(kind: string, hospital: string | null, source: string | null = null, week: string | null = null): Promise<void> {
    await this.act(null, async () => {
      const r = await firstValueFrom(this.api.post<SyncRequest>('kpi/sync/requests', { kind, hospital, source, fromWeek: week, toWeek: week }));
      this.sent.update(s => [...s, r.id]);
    });
  }

  async ask(kind: string, hospital: string | null, title: string, message: string): Promise<void> {
    this.pauseMenu.set(false); this.rowMenu.set(null);
    if (!await this.confirm.ask({ title, message, ok: title })) return;
    await this.request(kind, hospital);
  }

  applyNow(): void { void this.act('The KPI app is applying the synced weeks now.', () => firstValueFrom(this.api.post('kpi/sync/apply-now', {}))); }

  async switchToSync(id: string, title: string): Promise<void> {
    if (!await this.confirm.ask({ title: `Switch ${title} to HIS sync?`, ok: 'Switch to HIS sync',
      message: `${title} was uploaded by hand. From now on the sync replaces its rows with HIS's and keeps them current; replacing its files by hand is no longer possible.` })) return;
    await this.act(`${title} now comes from HIS: the next apply replaces its rows.`, () => firstValueFrom(this.api.post(`kpi/sync/weeks/${id}/origin`, {})));
  }

  // Pause, stop, resume
  modeForm = signal<ModeForm | null>(null);
  private modeDlg = viewChild.required<ElementRef<HTMLDialogElement>>('modeDlg');
  openMode(scope: 'global' | string, mode: 'Paused' | 'Stopped', _withUntil: boolean): void {
    this.pauseMenu.set(false); this.rowMenu.set(null);
    const h = scope === 'global' ? null : this.controls()?.hospitals.find(x => x.projectId === scope);
    this.modeForm.set({ scope, mode, until: '', reason: '', label: h ? this.name(h.hospitalSlug) : 'the whole sync' });
    this.modeDlg().nativeElement.showModal();
  }
  closeMode(): void { this.modeDlg().nativeElement.close(); }
  async submitMode(): Promise<void> {
    const f = this.modeForm();
    if (!f) return;
    if (f.mode === 'Stopped') {
      const n = this.o()?.counts.running ?? 0;
      if (!await this.confirm.ask({ title: 'Stop the sync now?', ok: 'Stop now', danger: true,
        message: `${n} running pull${n === 1 ? '' : 's'} will be cancelled and the queue cleared.` })) return;
    }
    const body = { mode: f.mode, pausedUntil: localToIso(f.until), reason: f.reason.trim() || null };
    const ok = await this.act(f.mode === 'Stopped' ? 'The sync is stopping.' : `${f.label === 'the whole sync' ? 'The sync' : f.label} is paused.`, () =>
      f.scope === 'global' ? firstValueFrom(this.api.put('kpi/sync/controls', body))
        : firstValueFrom(this.api.put(`kpi/sync/controls/hospitals/${encodeURIComponent(f.scope)}`, body)));
    if (ok) this.closeMode();
  }
  async resume(scope: 'global' | string): Promise<void> {
    await this.act('Resumed: the sync picks it up within a minute.', () => scope === 'global'
      ? firstValueFrom(this.api.put('kpi/sync/controls', { mode: 'Running' }))
      : firstValueFrom(this.api.put(`kpi/sync/controls/hospitals/${encodeURIComponent(scope)}`, { mode: 'Running' })));
  }

  setHospital(projectId: string, edit: Record<string, unknown>, done: string): void {
    void this.act(done, () => firstValueFrom(this.api.put(`kpi/sync/controls/hospitals/${encodeURIComponent(projectId)}`, edit)));
  }
  setSource(projectId: string, k: SourceKind, on: boolean): void {
    this.setHospital(projectId, { sources: { [k]: on } }, `${this.label[k]} is turned ${on ? 'on' : 'off'}.`);
  }

  // Global settings
  g = signal<GlobalDraft | null>(null);
  gReason = '';
  private gFrom(c: ControlsResponse['control']): GlobalDraft | null {
    if (!c) return null;
    return {
      applyToDashboards: c.applyToDashboards, currentWeekMinutes: c.currentWeekMinutes, recentWeeks: c.recentWeeks, recentWeeksAt: hhmm(c.recentWeeksAtMinute),
      backfillWeeks: c.backfillWeeks, backfillAnyTime: c.backfillFromHour === null, backfillFromHour: c.backfillFromHour ?? 22, backfillToHour: c.backfillToHour ?? 6,
      maxParallelHospitals: c.maxParallelHospitals,
    };
  }
  gDirty = computed(() => { const a = this.g(), b = this.gFrom(this.controls()?.control ?? null); return !!a && !!b && JSON.stringify(a) !== JSON.stringify(b); });
  patchG(p: Partial<GlobalDraft>): void { this.g.update(d => (d ? { ...d, ...p } : d)); }
  resetG(): void { this.g.set(this.gFrom(this.controls()?.control ?? null)); this.gReason = ''; }
  async saveGlobal(): Promise<void> {
    const d = this.g(), c = this.controls()?.control;
    if (!d || !c) return;
    const b = this.gFrom(c)!;
    const body: Record<string, unknown> = { changeReason: this.gReason.trim() || null };
    for (const k of ['applyToDashboards', 'currentWeekMinutes', 'recentWeeks', 'recentWeeksAt', 'backfillWeeks', 'maxParallelHospitals'] as const)
      if (d[k] !== b[k]) body[k] = d[k];
    if (d.backfillAnyTime && !b.backfillAnyTime) body['backfillAnyTime'] = true;
    else if (!d.backfillAnyTime && (b.backfillAnyTime || d.backfillFromHour !== b.backfillFromHour || d.backfillToHour !== b.backfillToHour)) {
      body['backfillFromHour'] = d.backfillFromHour; body['backfillToHour'] = d.backfillToHour;
    }
    const ok = await this.act('The sync settings are saved: they apply within a minute.', () => firstValueFrom(this.api.put('kpi/sync/controls', body)));
    if (ok) { await this.loadControls(); this.resetG(); }
  }
  async resetDefaults(): Promise<void> {
    if (!await this.confirm.ask({ title: 'Reset to defaults?', ok: 'Reset',
      message: 'The schedule, backfill, parallel limit and report timeouts go back to the sync service\'s defaults, and every report is turned on. The mode and the hospitals are not changed.' })) return;
    if (await this.act('The settings are back to their defaults.', () => firstValueFrom(this.api.post('kpi/sync/controls/reset', {})))) { await this.loadControls(); this.resetG(); }
  }

  // Per hospital
  hd = signal<Record<string, HospitalDraft>>({});
  patchH(projectId: string, p: Partial<HospitalDraft>): void { this.hd.update(m => ({ ...m, [projectId]: { ...m[projectId], ...p } })); }
  hDirty(h: HospitalControl): boolean {
    const d = this.hd()[h.projectId];
    return !!d && (d.hospital !== h.hospitalSlug || d.backfillFrom !== (h.backfillFrom?.slice(0, 10) ?? ''));
  }
  private anyHDirty(): boolean { return (this.controls()?.hospitals ?? []).some(h => this.hDirty(h)); }
  async saveHospital(h: HospitalControl): Promise<void> {
    const d = this.hd()[h.projectId];
    const body: Record<string, unknown> = {};
    if (d.hospital !== h.hospitalSlug) {
      if (!await this.confirm.ask({ title: `Feed ${this.name(d.hospital)} from ProjectId ${h.projectId}?`, ok: 'Change',
        message: `Weeks already synced stay with ${this.name(h.hospitalSlug)}. ${this.name(d.hospital)} gets its own backfill when the hospital is resumed.` })) return;
      body['hospital'] = d.hospital;
    }
    if (d.backfillFrom !== (h.backfillFrom?.slice(0, 10) ?? '')) { if (d.backfillFrom) body['backfillFrom'] = d.backfillFrom; else body['clearBackfillFrom'] = true; }
    await this.act('Saved.', () => firstValueFrom(this.api.put(`kpi/sync/controls/hospitals/${encodeURIComponent(h.projectId)}`, body)));
    await this.loadControls();
  }
  async removeHospital(h: HospitalControl): Promise<void> {
    if (!await this.confirm.ask({ title: `Stop syncing ${this.name(h.hospitalSlug)}?`, ok: 'Remove', danger: true,
      message: `ProjectId ${h.projectId} leaves the hospitals to sync and its queued pulls are dropped. Its synced weeks are kept and stay "Synced", but are no longer refreshed. Add it back to pick up where it left off.` })) return;
    await this.act(`${this.name(h.hospitalSlug)} is no longer synced.`, () => firstValueFrom(this.api.delete(`kpi/sync/controls/hospitals/${encodeURIComponent(h.projectId)}`)));
    await this.loadControls();
  }

  saveSource(kind: SourceKind, edit: { enabled?: boolean; commandTimeoutSec?: number }): void {
    void this.act('Saved.', () => firstValueFrom(this.api.put(`kpi/sync/controls/sources/${kind}`, edit)));
  }

  // Add a hospital
  adding = signal(false);
  projects = signal<HisProject[]>([]);
  projectQuery = '';
  addProject = signal('');
  addSlug = signal('');
  addError = signal<string | null>(null);
  private addDlg = viewChild.required<ElementRef<HTMLDialogElement>>('addDlg');
  private searchTimer: ReturnType<typeof setTimeout> | undefined;
  async openAdd(): Promise<void> {
    this.adding.set(true); this.addProject.set(''); this.addSlug.set(''); this.addError.set(null); this.projectQuery = '';
    this.addDlg().nativeElement.showModal();
    await this.loadProjects();
  }
  closeAdd(): void { this.addDlg().nativeElement.close(); }
  searchProjects(): void { clearTimeout(this.searchTimer); this.searchTimer = setTimeout(() => void this.loadProjects(), 300); }
  private async loadProjects(): Promise<void> {
    try { this.projects.set((await firstValueFrom(this.api.get<{ projects: HisProject[] }>('kpi/sync/his-projects', { q: this.projectQuery }))).projects); }
    catch (e) { this.addError.set(toApiError(e).message); }
  }
  async submitAdd(): Promise<void> {
    this.busy.set(true); this.addError.set(null);
    try {
      await firstValueFrom(this.api.post('kpi/sync/controls/hospitals', { projectId: this.addProject().trim(), hospital: this.addSlug() }));
      this.notice.set(`ProjectId ${this.addProject().trim()} is added, paused. Check it, then resume it to start its backfill.`);
      this.closeAdd();
      await this.load(true);
      await this.loadControls();
    } catch (e) { this.addError.set(toApiError(e).message); }
    finally { this.busy.set(false); }
  }

  protected readonly utc = utc;
}
