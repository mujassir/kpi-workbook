import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Auth, toApiError } from '../core/auth';

const SHARED_STYLES = `
  :host { position: relative; display: grid; place-items: center; min-height: 100vh; padding: 24px; box-sizing: border-box; overflow: hidden; }
  :host::before { content: ""; position: absolute; inset: -20% -10% auto; height: 70%; pointer-events: none;
                  background: radial-gradient(600px 320px at 30% 40%, var(--accent-soft), transparent 70%), radial-gradient(520px 300px at 75% 30%, var(--bg-grad-2), transparent 70%); }
  .wrap { position: relative; width: min(420px, 100%); display: grid; gap: 18px; }
  .brand { display: flex; align-items: center; gap: 12px; justify-content: center; font-weight: 750; font-size: 16px; letter-spacing: -0.01em; }
  .brand small { display: block; font-size: 12px; font-weight: 550; color: var(--text-3); letter-spacing: .01em; }
  .mark { width: 42px; height: 42px; border-radius: 12px; display: grid; place-items: center; color: #fff; background: var(--mark-grad);
          box-shadow: inset 0 1px 0 rgba(255,255,255,.25), 0 8px 20px -8px color-mix(in srgb, var(--accent) 70%, transparent); }
  .box { display: grid; gap: 16px; padding: 30px 30px 26px; margin: 0; border-radius: var(--radius-lg); box-shadow: var(--shadow-lg); }
  h1 { font-size: 22px; margin: 0; }
  p { margin: 0; }
  .lead { margin-top: -10px; }
  label { display: grid; gap: 6px; font-size: 13px; font-weight: 600; color: var(--text-2); }
  label span { font-weight: 400; font-size: 12px; }
  input { width: 100%; min-height: 40px; }
  .btn.primary { min-height: 40px; width: 100%; font-size: 14.5px; }
  .foot { font-size: 12.5px; text-align: center; line-height: 1.5; }
  fieldset { border: 1px solid var(--border); border-radius: var(--radius-sm); padding: 14px; display: grid; gap: 10px; margin: 0; background: var(--surface-2); }
  legend { font-weight: 700; font-size: 13px; padding: 0 4px; }
`;
const BRAND = `<div class="brand"><span class="mark" aria-hidden="true"><svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="2"/><path d="M3 9h18M3 15h18M9 3v18"/></svg></span><span>OR Performance<small>Dashboard · weekly KPIs</small></span></div>`;

@Component({
  selector: 'v-login',
  imports: [FormsModule],
  template: `
    <div class="wrap">
    ${BRAND}
    <form class="card box" (submit)="submit($event)">
      <h1>Sign in</h1>
      <p class="muted lead">Sign in to see the weekly KPIs.</p>
      <label>User name <input name="u" [(ngModel)]="userName" autocomplete="username" required /></label>
      <label>Password <input name="p" type="password" [(ngModel)]="password" autocomplete="current-password" required /></label>
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      <button class="btn primary" type="submit" [disabled]="busy()">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
    </form>
    <p class="faint foot">Ask your administrator for a user. Forgot the admin password? Run the app once with <code>--reset-admin</code>.</p>
    </div>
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
    <div class="wrap">
    ${BRAND}
    <form class="card box" (submit)="submit($event)">
      <h1>Set up OR Performance Dashboard</h1>
      <p class="muted">No password ships with the app. Choose one for each user below: at least {{ min() }} characters. Keep them somewhere safe.</p>
      @for (u of missing(); track u) {
        <fieldset>
          <legend>{{ u === 'admin' ? 'admin — group admin: every hospital, Settings and users' : u }}</legend>
          <label>Password <input type="password" [name]="u + '1'" [(ngModel)]="pw[u]" autocomplete="new-password" [minlength]="min()" required /></label>
          <label>Repeat it <input type="password" [name]="u + '2'" [(ngModel)]="again[u]" autocomplete="new-password" required /></label>
        </fieldset>
      }
      @if (error()) { <p class="notice bad" role="alert">{{ error() }}</p> }
      <button class="btn primary" type="submit" [disabled]="busy() || !missing().length">{{ busy() ? 'Saving…' : 'Save and go to sign-in' }}</button>
    </form>
    </div>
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
