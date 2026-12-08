import { Injectable, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router } from '@angular/router';
import { filter, map } from 'rxjs';
import { Auth } from './auth';
import { HospitalDto } from './models';
import { apiResource } from './resource';

const KEY = 'kpi.hospital';

/**
 * The hospital the dashboards, weeks and trends show: ?hospital=<slug> in the URL, else the last one chosen
 * (kept in this browser), else the first. Every hospital has its own weeks; the KPIs are the same for all.
 * A hospital user always gets their own hospital (the server sends no other).
 */
@Injectable({ providedIn: 'root' })
export class HospitalStore {
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  private auth = inject(Auth);
  private url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)), { initialValue: this.router.url });
  private version = signal(0);
  private remembered = signal<string | null>(localStorage.getItem(KEY));

  readonly list = apiResource<HospitalDto[]>(() => { this.version(); return this.auth.user() ? 'hospitals' : undefined; });
  private inUrl = computed(() => { this.url(); return this.router.parseUrl(this.router.url).queryParams['hospital'] as string | undefined; });
  readonly slug = computed<string | null>(() => {
    const all = this.list.value() ?? [];
    const own = this.auth.hospital();
    if (own) return own;
    for (const s of [this.inUrl(), this.remembered()]) if (s && all.some(h => h.slug === s)) return s;
    return all[0]?.slug ?? null;
  });
  readonly current = computed(() => this.list.value()?.find(h => h.slug === this.slug()) ?? null);

  refresh(): void { this.version.update(v => v + 1); }

  /** Show another hospital: its latest week (the week in the URL belongs to the hospital before). */
  choose(slug: string): void {
    localStorage.setItem(KEY, slug);
    this.remembered.set(slug);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { hospital: slug, week: null }, queryParamsHandling: 'merge' });
  }

  /** Remember a hospital without navigating (a week of it was opened). */
  remember(slug: string): void {
    if (this.remembered() === slug) return;
    localStorage.setItem(KEY, slug);
    this.remembered.set(slug);
  }
}
