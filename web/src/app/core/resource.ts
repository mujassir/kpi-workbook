import { httpResource } from '@angular/common/http';
import { computed, Signal } from '@angular/core';
import { API, Params } from './api';

/**
 * A resource's value() throws once its request has failed, and a template reads it even inside a
 * closed v-state, which would stop the page rendering before the error shows. Read as empty instead.
 */
function readable<R extends { value: Signal<unknown>; error: Signal<unknown> }>(res: R): R {
  const value = res.value;
  (res as { value: Signal<unknown> }).value = computed(() => (res.error() ? undefined : value()));
  return res;
}

function clean(p: Params): Record<string, string> {
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(p)) if (v !== null && v !== undefined && v !== '') out[k] = String(v);
  return out;
}

/** A GET that re-fetches when its path or parameters change; no path means no request. */
export function apiResource<T>(path: () => string | null | undefined, extra?: () => Params) {
  return readable(httpResource<T>(() => {
    const p = path();
    if (!p) return undefined;
    return { url: `${API}/${p}`, params: clean(extra?.() ?? {}) };
  }));
}
