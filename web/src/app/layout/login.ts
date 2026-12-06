import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Auth, toApiError } from '../core/auth';

const SHARED_STYLES = `
  :host { display: grid; place-items: center; min-height: 100vh; padding: 24px; box-sizing: border-box; }
  .box { width: min(400px, 100%); display: grid; gap: 14px; padding: 28px; }
  h1 { font-size: 22px; margin: 0; }
  p { margin: 0; }
  label { display: grid; gap: 4px; font-size: 13px; font-weight: 600; color: var(--text-2); }
  label span { font-weight: 400; font-size: 12px; }
  fieldset { border: 1px solid var(--border); border-radius: var(--radius-sm); padding: 12px; display: grid; gap: 10px; margin: 0; }
  legend { font-weight: 700; font-size: 13px; padding: 0 4px; }
`;

@Component({
  selector: 'v-login',
  imports: [FormsModule],
  template: `
    <form class="card box" (submit)="submit($event)">
      <h1>OR Performance Dashboard</h1>
      <p class="muted">Sign in to see the weekly KPIs.</p>
      <label>User name <input name="u" [(ngModel)]="userName" autocomplete="username" required /></label>
      <label>Password <input name="p" type="password" [(ngModel)]="password" autocomplete="current-password" required /></label>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      <button class="btn primary" type="submit" [disabled]="busy()">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
      <p class="faint">Users: <strong>admin</strong> (everything) and <strong>office</strong> (dashboards and week data). Forgot the admin password? Run the app once with <code>--reset-admin</code>.</p>
    </form>
  `,
  styles: SHARED_STYLES,
})
export class Login {
  private auth = inject(Auth);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  userName = '';
  password = '';
  busy = signal(false);
  error = signal<string | null>(null);

  constructor() {
    void this.auth.status().then(s => { if (s.setupNeeded) void this.router.navigate(['/setup']); }).catch(() => this.error.set('The app is not reachable.'));
  }

  async submit(e: Event): Promise<void> {
    e.preventDefault();
    this.busy.set(true); this.error.set(null);
    try {
      await this.auth.login(this.userName.trim(), this.password);
      const next = this.route.snapshot.queryParamMap.get('next');
      await this.router.navigateByUrl(next && next.startsWith('/') && !next.startsWith('//') ? next : '/dashboards/overview');
    } catch (err) { this.error.set(toApiError(err).message); this.password = ''; }
    finally { this.busy.set(false); }
  }
}

/** First start (or after --reset-admin): choose the passwords no one has yet. */
@Component({
  selector: 'v-setup',
  imports: [FormsModule],
  template: `
    <form class="card box" (submit)="submit($event)">
      <h1>Set up OR Performance Dashboard</h1>
      <p class="muted">No password ships with the app. Choose one for each user below: at least {{ min() }} characters. Keep them somewhere safe.</p>
      @for (u of missing(); track u) {
        <fieldset>
          <legend>{{ u === 'admin' ? 'admin — everything, including Settings' : u === 'office' ? 'office — dashboards and week data' : u }}</legend>
          <label>Password <input type="password" [name]="u + '1'" [(ngModel)]="pw[u]" autocomplete="new-password" [minlength]="min()" required /></label>
          <label>Repeat it <input type="password" [name]="u + '2'" [(ngModel)]="again[u]" autocomplete="new-password" required /></label>
        </fieldset>
      }
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      <button class="btn primary" type="submit" [disabled]="busy() || !missing().length">{{ busy() ? 'Saving…' : 'Save and go to sign-in' }}</button>
    </form>
  `,
  styles: SHARED_STYLES,
})
export class Setup {
  private auth = inject(Auth);
  private router = inject(Router);
  missing = signal<string[]>([]);
  min = signal(10);
  pw: Record<string, string> = {};
  again: Record<string, string> = {};
  busy = signal(false);
  error = signal<string | null>(null);

  constructor() {
    void this.auth.status(true).then(s => {
      if (!s.setupNeeded) void this.router.navigate(['/login']);
      this.missing.set(s.missing);
      this.min.set(s.minPasswordLength);
    }).catch(() => this.error.set('The app is not reachable.'));
  }

  async submit(e: Event): Promise<void> {
    e.preventDefault();
    this.error.set(null);
    for (const u of this.missing()) {
      if ((this.pw[u] ?? '').length < this.min()) { this.error.set(`The password for ${u} needs at least ${this.min()} characters.`); return; }
      if (this.pw[u] !== this.again[u]) { this.error.set(`The two passwords for ${u} are not the same.`); return; }
    }
    this.busy.set(true);
    try {
      await this.auth.setup(this.pw);
      await this.router.navigate(['/login']);
    } catch (err) { this.error.set(toApiError(err).message); }
    finally { this.busy.set(false); }
  }
}
