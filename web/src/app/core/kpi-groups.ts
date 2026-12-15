import { Injectable, computed } from '@angular/core';
import { GROUP_NAMES } from './models';
import { apiResource } from './resource';

/** A KPI group as the KPI Engine's Groups page edits it. */
export interface KpiGroupDto {
  key: string; name: string; sortOrder: number; builtIn: boolean; kpis: string[]; updatedBy: string; updatedAt: string;
}

/**
 * The KPI groups, their names and their order, read once for the whole app: the dashboards, settings and KPI Engine list
 * KPIs under them. Until they load (or if they fail to), the built-in names stand in.
 */
@Injectable({ providedIn: 'root' })
export class KpiGroups {
  res = apiResource<KpiGroupDto[]>(() => 'kpi/groups');
  private list = computed<KpiGroupDto[]>(() => this.res.value()
    ?? ['A', 'C', 'D', 'B'].map((key, i) => ({ key, name: GROUP_NAMES[key], sortOrder: i + 1, builtIn: true, kpis: [], updatedBy: '', updatedAt: '' })));
  private names = computed(() => new Map(this.list().map(g => [g.key, g.name])));
  /** The group keys in order. */
  keys = computed(() => this.list().map(g => g.key));
  all = computed(() => this.list());
  name(key: string): string { return this.names().get(key) ?? GROUP_NAMES[key] ?? key; }
  /** "A · Headline KPIs". */
  label(key: string): string { return `${key} · ${this.name(key)}`; }
  /** Group keys in order, followed by any key the list has that the groups do not (so no KPI is ever hidden). */
  ordered(present: Iterable<string>): string[] {
    const keys = this.keys();
    return [...keys, ...[...new Set(present)].filter(k => !keys.includes(k))];
  }
  reload(): void { this.res.reload(); }
}
