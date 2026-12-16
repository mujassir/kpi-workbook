import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, throwError } from 'rxjs';
import { Api } from './api';

export type Role = 'admin' | 'editor' | 'viewer';
/** The signed-in user. hospital: their hospital's slug; null = the group (every hospital). */
export interface Me {
  userName: string; displayName: string; role: Role; hospital: string | null;
  /** While a group admin is signed in as this user: the admin's name. */
  signedInBy?: string | null;
}
/** syncPage: Settings → HIS sync is shown (development only, Sync:ShowPage on the server). */
export interface AuthStatus { setupNeeded: boolean; missing: string[]; minPasswordLength: number; user: Me | null; syncPage: boolean; }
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
  /** An admin of the group or of a hospital: Settings (a hospital admin sees its own hospital's). */
  readonly isAdmin = computed(() => this.user()?.role === 'admin');
  /** The user's hospital (slug); null for a group user, who sees every hospital. */
  readonly hospital = computed(() => this.user()?.hospital ?? null);
  readonly isGroup = computed(() => !!this.user() && !this.user()!.hospital);
  /** Users, clinics, rejection mapping, group targets and the settings import. */
  readonly isGroupAdmin = computed(() => this.isAdmin() && this.isGroup());
  /** Admins and editors add weeks; viewers only read. */
  readonly canAddWeek = computed(() => this.user()?.role === 'admin' || this.user()?.role === 'editor');

  /** Change a week: admins, or the editor who added it. The server checks the same. */
  canEditWeek(createdBy: string): boolean {
    const u = this.user();
    return !!u && (u.role === 'admin' || (u.role === 'editor' && createdBy.toLowerCase() === u.userName.toLowerCase()));
  }

  /** "Group admin", "Al Rayan editor": who the user is, in words. */
  accessLabel(hospitalName?: string | null): string {
    const u = this.user();
    if (!u) return '';
    const role = u.role === 'admin' ? 'admin' : u.role === 'editor' ? 'editor' : 'viewer';
    return `${u.hospital ? (hospitalName ?? u.hospital) : 'Group'} ${role}`;
  }
  /** Settings → HIS sync is shown: development only (Sync:ShowPage on the server). */
  readonly syncPage = signal(false);
  private checked: Promise<AuthStatus> | null = null;

  /** Ask the server once per page load who is signed in and whether setup is still open. */
  status(force = false): Promise<AuthStatus> {
    if (!this.checked || force) {
      this.checked = firstValueFrom(this.api.get<AuthStatus>('auth/status')).then(s => { this.user.set(s.user); this.syncPage.set(!!s.syncPage); return s; });
      this.checked.catch(() => { this.checked = null; });
    }
    return this.checked;
  }

  async login(userName: string, password: string): Promise<void> {
    const me = await firstValueFrom(this.api.post<Me>('auth/login', { userName, password }));
    this.user.set(me);
    this.checked = Promise.resolve({ setupNeeded: false, missing: [], minPasswordLength: 10, user: me, syncPage: this.syncPage() });
  }

  /**
   * Group admin: sign in as another user, to see the app as they do (look only). The admin's own session is replaced: to
   * get back, sign out and sign in again. The page loads afresh, so nothing the admin had open stays in memory.
   */
  async signInAs(id: string): Promise<void> {
    await firstValueFrom(this.api.post<Me>(`auth/sign-in-as/${id}`, {}));
    window.location.assign('/');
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

/** Settings: admins (a hospital admin gets its own hospital's pages only, see groupAdminGuard). */
export const adminGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.user?.role === 'admin' ? true : router.parseUrl('/dashboards/overview');
};

/** Users, clinics, rejection mapping, settings import: group admins only. */
/** Settings → HIS sync: group admins, and only where the server shows the page (development). */
export const syncPageGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.syncPage && s.user?.role === 'admin' && !s.user.hospital ? true : router.parseUrl('/settings/hospitals');
};

export const groupAdminGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.user?.role === 'admin' && !s.user.hospital ? true : router.parseUrl('/settings/hospitals');
};

/** The group overview: group users only. */
export const groupGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.user && !s.user.hospital ? true : router.parseUrl('/dashboards/overview');
};

/** Add week: admins and editors. */
export const addWeekGuard: CanActivateFn = async () => {
  const auth = inject(Auth);
  const router = inject(Router);
  const s = await auth.status();
  return s.user?.role === 'admin' || s.user?.role === 'editor' ? true : router.parseUrl('/weeks');
};
