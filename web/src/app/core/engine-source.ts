import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { EngineConfig } from '../features/kpi-formulas.models';
import { Api } from './api';
import { Auth } from './auth';

/**
 * Engine settings' calculation source (group admins only: the API refuses anyone else), loaded once and kept current when
 * the settings page saves it. The KPI Engine pages word their messages by it; the KPI tiles show their edit link only
 * when the dashboards use the formulas.
 */
@Injectable({ providedIn: 'root' })
export class EngineSource {
  private api = inject(Api);
  private auth = inject(Auth);
  readonly config = signal<EngineConfig | null>(null);
  /** True when the dashboards use the KPI Engine's formulas. */
  readonly live = computed(() => this.config()?.calculationSource === 'engine');
  private loading = false;

  load(force = false): void {
    if (!this.auth.isGroupAdmin() || this.loading || (this.config() && !force)) return;
    this.loading = true;
    firstValueFrom(this.api.get<EngineConfig>('kpi/engine-config')).then(c => this.config.set(c)).catch(() => {}).finally(() => this.loading = false);
  }
  set(c: EngineConfig): void { this.config.set(c); }
}
