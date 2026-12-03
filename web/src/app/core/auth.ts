import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, throwError } from 'rxjs';
import { Api } from './api';

export interface Me { userName: string; displayName: string; role: 'admin' | 'office'; }
export interface AuthStatus { setupNeeded: boolean; missing: string[]; minPasswordLength: number; user: Me | null; }
export interface ApiError { code: string; message: string; status: number; weekId?: string | null; }

export function toApiError(e: unknown): ApiError {
  if (e instanceof HttpErrorResponse) {
    const err = (e.error as { error?: { code: string; message: string; weekId?: string | null } } | null)?.error;
    if (err) return { code: err.code, message: err.message || 'Request failed.', status: e.status, weekId: err.weekId ?? null };
    return { code: 'NETWORK', message: e.status === 0 ? 'The app is not reachable.' : `Request failed (${e.status}).`, status: e.status };
  }
  return { code: 'UNKNOWN', message: String(e), status: 0 };
}

/** Who is signed in. The session itself is an HttpOnly cookie; this only mirrors it for the UI. */
@Injectable({ providedIn: 'root' })
export class Auth {
  private api = inject(Api);
  private router = inject(Router);
  readonly user = signal<Me | null>(null);
  readonly isAdmin = computed(() => this.user()?.role === 'admin');
  private checked: Promise<AuthStatus> | null = null;

  /** Ask the server once per page load who is signed in and whether setup is still open. */
  status(force = false): Promise<AuthStatus> {
    if (!this.checked || force) {
      this.checked = firstValueFrom(this.api.get<AuthStatus>('auth/status')).then(s => { this.user.set(s.user); return s; });
      this.checked.catch(() => { this.checked = null; });
    }
    return this.checked;
  }

  async login(userName: string, password: string): Promise<void> {
    const me = await firstValueFrom(this.api.post<Me>('auth/login', { userName, password }));
    this.user.set(me);
    this.checked = Promise.resolve({ setupNeeded: false, missing: [], minPasswordLength: 10, user: me });
  }

  async setup(passwords: Record<string, string>): Promise<void> {
    await firstValueFrom(this.api.post('auth/setup', { passwords }));
    this.checked = null;
  }

  async logout(): Promise<void> {
    try { await firstValueFrom(this.api.post('auth/logout', {})); } catch { /* signed out anyway */ }
    this.clear();
    await this.router.navigate(['/login']);
  }

  clear(): void {
    this.user.set(null);
    this.checked = null;
  }
}

/** A 401 means the session ended (idle, 8 hours, or password changed): back to the sign-in page. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(Auth);
  const router = inject(Router);
  return next(req).pipe(
    catchError((e: unknown) => {
      if (e instanceof HttpErrorResponse && e.status === 401 && !req.url.includes('/auth/')) {
        auth.clear();
        void router.navigate(['/login'], { queryParams: { next: router.url } });
      }
      return throwError(() => e);
    }),
  );
};

export const authGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(Auth);
  const router = inject(Router);
  try {
    const s = await auth.status();
    if (s.setupNeeded) return router.parseUrl('/setup');
    if (s.user) return true;
  } catch { /* not reachable: the login page says so */ }
  return router.createUrlTree(['/login'], { queryParams: { next: state.url } });
};

export const adminGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.user?.role === 'admin' ? true : router.parseUrl('/dashboards/overview');
};
