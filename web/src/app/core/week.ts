import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router } from '@angular/router';
import { filter, map } from 'rxjs';
import { HospitalStore } from './hospital';
import { KpiWeekResult, KpiWeekSummary, WeekComparison } from './models';
import { apiResource } from './resource';

/**
 * The week the dashboards show: ?week=<id> in the URL, or the hospital's latest week when none is chosen.
 * The hospital's weeks, the selected week's stored result and its comparison with the week before are loaded once
 * and shared by every dashboard.
 */
@Injectable({ providedIn: 'root' })
export class WeekStore {
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  readonly hospitals = inject(HospitalStore);
  private url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)), { initialValue: this.router.url });
  private version = signal(0);

  readonly weeks = apiResource<KpiWeekSummary[]>(() => { this.version(); return this.hospitals.slug() ? 'kpi/weeks' : null; }, () => ({ hospital: this.hospitals.slug() }));
  readonly chosenId = computed(() => { this.url(); return this.router.parseUrl(this.router.url).queryParams['week'] as string | undefined; });
  readonly selectedId = computed(() => this.chosenId() ?? this.weeks.value()?.[0]?.id ?? null);
  readonly result = apiResource<KpiWeekResult>(() => { this.version(); const id = this.selectedId(); return id ? `kpi/weeks/${id}` : null; });
  readonly comparison = apiResource<WeekComparison>(() => { this.version(); const id = this.selectedId(); return id ? `kpi/weeks/${id}/comparison` : null; });

  constructor() {
    // Weeks may be added by another user or another tab: load again whenever this tab comes back into view.
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') this.refresh(); });
    // A week opened by its link (e.g. from the group overview) brings its hospital along.
    effect(() => { const h = this.result.value()?.week.hospital.slug; if (h) this.hospitals.remember(h); });
  }

  /** Something changed (a week added, saved or deleted, settings saved): load again. */
  refresh(): void { this.version.update(v => v + 1); }

  choose(id: string): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { week: id }, queryParamsHandling: 'merge' });
  }
}
