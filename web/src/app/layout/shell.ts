import { Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Auth } from '../core/auth';
import { CustomDashboards } from '../core/custom-dashboards';
import { HospitalStore } from '../core/hospital';
import { Theme } from '../core/theme';
import { WeekStore } from '../core/week';
import { Icon } from '../shared/icon';
import { chipKind, weekLabel } from '../shared/kpi';
import { Chip } from '../shared/ui';

/** Who sees an item: group users only, adders of weeks (admins and editors), admins, group admins. Unset = everyone. */
type Need = 'group' | 'add' | 'admin' | 'groupAdmin';
interface NavItem { path: string; label: string; icon: string; need?: Need; }
interface NavGroup { label: string; items: NavItem[]; need?: Need; }

const GROUPS: NavGroup[] = [
  // Trends is open to everyone (a hospital user sees their hospital's), so the heading shows for every user; Group overview for group users only.
  { label: 'Group', items: [
    { path: '/group', label: 'Group overview', icon: 'hospital', need: 'group' },
    { path: '/dashboards/trends', label: 'Trends', icon: 'profitability' },
  ] },
  { label: 'Hospital dashboards', items: [
    { path: '/dashboards/overview', label: 'Overview', icon: 'dashboard' },
    { path: '/dashboards/opd', label: 'OPD to OR', icon: 'op-dashboard' },
    { path: '/dashboards/er', label: 'ER to surgery', icon: 'er-dashboard' },
    { path: '/dashboards/booking', label: 'Booking', icon: 'calendar' },
    { path: '/dashboards/intra-op', label: 'Intra-op', icon: 'periods' },
    { path: '/dashboards/supporting', label: 'Supporting KPIs', icon: 'data-quality' },
    { path: '/dashboards/cancellations', label: 'Cancellations', icon: 'list' },
    { path: '/dashboards/rejections', label: 'Insurance rejections', icon: 'shield' },
    { path: '/dashboards/above-target', label: 'Above-target cases', icon: 'info' },
  ] },
  { label: 'Weekly data', items: [
    { path: '/weeks', label: 'Week history', icon: 'periods' },
    { path: '/weeks/new', label: 'Add week', icon: 'data-import', need: 'add' },
    { path: '/data-checks', label: 'Data checks', icon: 'data-quality' },
  ] },
  { label: 'KPI Engine', need: 'groupAdmin', items: [
    { path: '/kpi-engine/kpis', label: 'KPIs', icon: 'layers' },
    { path: '/kpi-engine/groups', label: 'KPI groups', icon: 'list' },
    { path: '/kpi-engine/datasets', label: 'Datasets', icon: 'storage' },
    { path: '/kpi-engine/parameters', label: 'Parameters', icon: 'administration' },
    { path: '/kpi-engine/settings', label: 'Engine settings', icon: 'swap' },
  ] },
  { label: 'Settings', need: 'admin', items: [
    { path: '/settings/hospitals', label: 'Hospitals', icon: 'hospital' },
    { path: '/settings/clinics', label: 'Clinics', icon: 'list', need: 'groupAdmin' },
    { path: '/settings/targets', label: 'Baselines and targets', icon: 'star' },
    { path: '/settings/rules', label: 'Rejection mapping', icon: 'template', need: 'groupAdmin' },
    { path: '/settings/cancellation-rules', label: 'Cancellation mapping', icon: 'template', need: 'groupAdmin' },
    { path: '/settings/surgeons', label: 'Surgeon roster', icon: 'doctors' },
    { path: '/settings/custom-dashboards', label: 'Custom dashboards', icon: 'layers', need: 'groupAdmin' },
    { path: '/settings/import', label: 'Import Setting', icon: 'data-import', need: 'groupAdmin' },
    { path: '/settings/users', label: 'Users', icon: 'lock', need: 'groupAdmin' },
  ] },
];

/** The app frame: menus on the left; on dashboards, the week picker at the top. */
@Component({
  selector: 'v-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Chip, Icon],
  host: { '(document:keydown.escape)': 'menuOpen.set(false)' },
  template: `
    <a class="skip" href="#main">Skip to content</a>
    <div class="layout" [class.open]="menuOpen()" [class.rail]="rail()">
      <nav class="side" aria-label="Menu">
        <div class="brand-row">
          <a class="brand" routerLink="/dashboards/overview" [queryParams]="weekQuery()" [attr.title]="rail() ? 'OR Performance Dashboard' : null">
            <span class="mark" aria-hidden="true"><v-icon name="kpi-workbook" [size]="18" [stroke]="2" /></span>
            <span class="word">OR Performance<small>Dashboard · weekly KPIs</small></span>
          </a>
          <button class="icon-btn close" type="button" (click)="menuOpen.set(false)" aria-label="Close menu"><v-icon name="close" /></button>
        </div>
        <div class="nav-scroll" #navScroll (scroll)="saveNavScroll()">
          @for (g of groups(); track g.label) {
            <div class="group" role="presentation"><span>{{ g.label }}</span></div>
            @for (i of g.items; track i.path) {
              <a [routerLink]="i.path" routerLinkActive="active" ariaCurrentWhenActive="page" [routerLinkActiveOptions]="{ exact: i.path === '/weeks' }"
                 [attr.title]="rail() ? i.label : null"
                 [queryParams]="i.path.startsWith('/dashboards') || i.path === '/data-checks' ? weekQuery() : {}" (click)="menuOpen.set(false)">
                <v-icon [name]="i.icon" /><span class="lbl">{{ i.label }}</span>
              </a>
            }
          }
        </div>
        <div class="me">
          <span class="avatar" aria-hidden="true" [attr.title]="rail() ? auth.user()?.displayName : null">{{ initials() }}</span>
          <span class="who"><strong>{{ auth.user()?.displayName }}</strong><small>{{ auth.user()?.userName }} · {{ auth.accessLabel(hospitals.current()?.name) }}</small></span>
          <button class="icon-btn quiet" type="button" (click)="auth.logout()" aria-label="Sign out"
            [title]="auth.user()?.signedInBy ? 'Signed in as this user to look only. Sign out, then sign in as yourself' : 'Sign out'"><v-icon name="logout" /></button>
        </div>
      </nav>
      <div class="scrim" (click)="menuOpen.set(false)" aria-hidden="true"></div>

      <div class="main-col">
        <header class="ctx">
          <button class="icon-btn menu" type="button" (click)="menuOpen.set(!menuOpen())" [attr.aria-expanded]="menuOpen()" aria-label="Menu"><v-icon name="menu" /></button>
          <span class="mtitle" aria-hidden="true"><span class="mark sm"><v-icon name="kpi-workbook" [size]="14" [stroke]="2" /></span>OR Performance</span>
          <button class="icon-btn quiet collapse" type="button" (click)="toggleRail()" [attr.aria-pressed]="rail()"
                  [attr.aria-label]="rail() ? 'Expand the menu' : 'Collapse the menu'" [title]="rail() ? 'Expand the menu' : 'Collapse the menu'"><v-icon name="panel-left" /></button>
          <div class="scope">
            @if (usersScope()) {
              <div class="seg" role="group" aria-label="Users of">
                <button type="button" [class.on]="usersOf() === 'group'" [attr.aria-pressed]="usersOf() === 'group'" (click)="chooseUsers('group')">Group</button>
                @for (h of hospitals.list.value() ?? []; track h.slug) {
                  <button type="button" [class.on]="usersOf() === h.slug" [attr.aria-pressed]="usersOf() === h.slug" (click)="chooseUsers(h.slug)">{{ h.name }}</button>
                }
              </div>
            }
            @if (ownHospital()) {
              <span class="own" [title]="'You see ' + ownHospital() + ' only'"><v-icon name="hospital" [size]="16" /> {{ ownHospital() }}</span>
            }
            @if (hospitalPicker()) {
              @if (hospitals.list.value(); as hs) {
                <div class="seg" role="group" aria-label="Hospital">
                  @for (h of hs; track h.slug) {
                    <button type="button" [class.on]="h.slug === hospitals.slug()" [attr.aria-pressed]="h.slug === hospitals.slug()" (click)="hospitals.choose(h.slug)">{{ h.name }}</button>
                  }
                </div>
              }
            }
            @if (weekPicker()) {
              @if (weeks.weeks.value(); as list) {
                @if (list.length) {
                  <label class="pick">
                    <v-icon name="calendar" [size]="16" />
                    <span class="sr-only">Week</span>
                    <select [value]="weeks.selectedId()" (change)="weeks.choose($any($event.target).value)" aria-label="Week">
                      @for (w of list; track w.id) { <option [value]="w.id" [selected]="w.id === weeks.selectedId()">{{ w.title }} · {{ label(w) }}</option> }
                    </select>
                  </label>
                  @if (selected(); as s) { <v-chip [value]="s.status || '—'" [kind]="chip(s.status)" /> }
                } @else { <span class="faint">No week yet.@if (auth.canAddWeek()) { <a routerLink="/weeks/new" [queryParams]="{ hospital: hospitals.slug() }">Add the first week</a>.}</span> }
              }
            }
          </div>
          <button class="icon-btn quiet theme" type="button" (click)="theme.toggle()" [attr.aria-label]="theme.mode() === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'"
                  [title]="theme.mode() === 'dark' ? 'Light theme' : 'Dark theme'">
            <v-icon [name]="theme.mode() === 'dark' ? 'sun' : 'moon'" />
          </button>
        </header>
        <main id="main" tabindex="-1"><router-outlet /></main>
      </div>
    </div>
  `,
  styles: `
    .skip { position: absolute; left: -999px; } .skip:focus { left: 8px; top: 8px; z-index: 40; background: var(--surface-solid); padding: 8px 12px; border-radius: 8px; box-shadow: var(--shadow); }
    .layout { --side-w: 264px; display: grid; grid-template-columns: var(--side-w) minmax(0, 1fr); min-height: 100vh; transition: grid-template-columns .2s var(--ease); }
    .layout.rail { --side-w: 72px; }
    .side { position: sticky; top: 0; height: 100vh; display: flex; flex-direction: column; padding: 14px 12px 12px; overflow: hidden;
            background: var(--sidebar); border-right: 1px solid var(--border); z-index: 20; }
    .brand-row { display: flex; align-items: center; gap: 8px; padding: 2px 4px 14px; }
    .brand { display: flex; align-items: center; gap: 11px; min-width: 0; flex: 1; color: var(--text); border-radius: 10px; }
    .brand:hover { text-decoration: none; }
    .mark { width: 36px; height: 36px; border-radius: 10px; display: grid; place-items: center; color: #fff; background: var(--mark-grad); flex: none;
            box-shadow: inset 0 1px 0 rgba(255,255,255,.25), 0 4px 12px -4px color-mix(in srgb, var(--accent) 60%, transparent); }
    .word { font-size: 15px; font-weight: 750; letter-spacing: -0.01em; line-height: 1.1; white-space: nowrap; }
    .word small { display: block; font-size: 11px; font-weight: 550; letter-spacing: .02em; color: var(--text-3); margin-top: 3px; }
    .nav-scroll { flex: 1; overflow-y: auto; overflow-x: hidden; margin: 0 -6px; padding: 0 6px; }
    .group { font-size: 11px; font-weight: 650; text-transform: uppercase; letter-spacing: .08em; color: var(--text-3); padding: 16px 10px 6px; white-space: nowrap; }
    .nav-scroll a { position: relative; display: flex; align-items: center; gap: 11px; height: 36px; padding: 0 10px; margin: 1px 0; border-radius: 8px;
                    color: var(--text-2); font-weight: 520; white-space: nowrap; transition: background var(--fast), color var(--fast); }
    .nav-scroll a v-icon { color: var(--text-3); transition: color var(--fast); }
    .nav-scroll a:hover { background: var(--surface-hover); color: var(--text); text-decoration: none; }
    .nav-scroll a:hover v-icon { color: var(--text-2); }
    .nav-scroll a.active { background: var(--accent-soft); color: var(--accent-strong); font-weight: 620; }
    .nav-scroll a.active v-icon { color: var(--accent); }
    .nav-scroll a.active::before { content: ""; position: absolute; left: -6px; top: 8px; bottom: 8px; width: 3px; border-radius: 0 3px 3px 0; background: var(--accent); }
    .nav-scroll a:focus-visible { outline-offset: -2px; }
    .lbl { overflow: hidden; text-overflow: ellipsis; }
    .me { display: flex; align-items: center; gap: 10px; padding: 10px; margin-top: 10px; border: 1px solid var(--border); border-radius: 12px; background: var(--surface); }
    .avatar { width: 32px; height: 32px; border-radius: 50%; display: grid; place-items: center; flex: none; font-weight: 700; font-size: 12.5px; color: #fff; background: var(--mark-grad); }
    .who { display: flex; flex-direction: column; min-width: 0; flex: 1; line-height: 1.3; }
    .who strong { font-size: 13.5px; font-weight: 620; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .who small { color: var(--text-3); font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .icon-btn { width: 36px; height: 36px; flex: none; display: grid; place-items: center; border-radius: 8px; border: 1px solid var(--border); background: var(--surface-solid);
                color: var(--text-2); cursor: pointer; transition: background var(--fast), color var(--fast), border-color var(--fast); }
    .icon-btn.quiet { border-color: transparent; background: transparent; }
    .icon-btn:hover { color: var(--text); background: var(--surface-hover); border-color: var(--border); }
    .icon-btn:focus-visible { outline: none; box-shadow: var(--ring); }
    .layout.rail .word, .layout.rail .group span, .layout.rail .lbl, .layout.rail .who, .layout.rail .me .icon-btn { display: none; }
    .layout.rail .group { height: 1px; padding: 0; margin: 12px 8px; background: var(--border); }
    .layout.rail .nav-scroll a { justify-content: center; padding: 0; }
    .layout.rail .brand-row { justify-content: center; padding-inline: 0; }
    .layout.rail .brand { flex: none; }
    .layout.rail .me { justify-content: center; padding: 6px; border-color: transparent; background: none; }
    .main-col { min-width: 0; }
    .ctx { position: sticky; top: 0; z-index: 10; display: flex; gap: 10px; align-items: center; padding: 10px 28px; min-height: 60px;
           background: var(--header); backdrop-filter: saturate(1.6) blur(14px); -webkit-backdrop-filter: saturate(1.6) blur(14px); border-bottom: 1px solid var(--border); }
    .scope { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; flex: 1; min-width: 0; }
    .own { display: inline-flex; align-items: center; gap: 8px; font-weight: 650; font-size: 14px; color: var(--text); padding: 6px 12px; border-radius: 10px;
           background: var(--surface-solid); border: 1px solid var(--border); }
    .own v-icon { color: var(--accent); }
    .pick { position: relative; display: inline-flex; align-items: center; min-width: 0; }
    .pick v-icon { position: absolute; left: 11px; color: var(--text-3); pointer-events: none; }
    .pick select { max-width: min(440px, 70vw); padding-left: 34px; font-size: 13px; font-weight: 550; min-height: 34px; }
    main { padding: 28px 32px 56px; }
    .menu, .scrim, .close, .mtitle { display: none; }
    .mtitle { align-items: center; gap: 8px; font-weight: 700; font-size: 15px; letter-spacing: -0.01em; }
    .mark.sm { width: 26px; height: 26px; border-radius: 7px; }
    @media (max-width: 900px) {
      .layout, .layout.rail { grid-template-columns: minmax(0, 1fr); }
      .side { position: fixed; left: 0; width: min(288px, 86vw); transform: translateX(-100%); transition: transform .22s var(--ease); box-shadow: var(--shadow-lg); }
      .layout.open .side { transform: none; }
      .layout.open .scrim { display: block; position: fixed; inset: 0; background: var(--scrim); z-index: 15; }
      .layout.rail .word, .layout.rail .group span, .layout.rail .lbl, .layout.rail .who, .layout.rail .me .icon-btn { display: revert; }
      .layout.rail .group { height: auto; padding: 16px 10px 6px; margin: 0; background: none; }
      .layout.rail .nav-scroll a { justify-content: flex-start; padding: 0 10px; }
      .layout.rail .me { justify-content: flex-start; padding: 10px; border-color: var(--border); background: var(--surface); }
      .layout.rail .brand { flex: 1; }
      .menu, .close { display: grid; }
      .mtitle { display: inline-flex; }
      .collapse { display: none; }
      .ctx { flex-wrap: wrap; padding: 10px 16px; }
      .scope { order: 3; flex-basis: 100%; }
      .pick { flex: 1 1 200px; } .pick select { width: 100%; max-width: none; }
      .theme { margin-left: auto; }
      main { padding: 20px 16px 40px; }
    }
  `,
})
export class Shell {
  auth = inject(Auth);
  theme = inject(Theme);
  weeks = inject(WeekStore);
  hospitals = inject(HospitalStore);
  private router = inject(Router);
  menuOpen = signal(false);

  // ── The menu's scroll position, kept for this tab across page reloads ──
  private static readonly NavScrollKey = 'kpi.navScroll';
  private navScroll = viewChild<ElementRef<HTMLElement>>('navScroll');
  /** True while the saved position is being put back (the menu grows once the user is known): its scroll events are not saved. */
  private restoringNav = false;
  saveNavScroll(): void {
    const el = this.navScroll()?.nativeElement;
    if (!el || this.restoringNav) return;
    try { sessionStorage.setItem(Shell.NavScrollKey, String(Math.round(el.scrollTop))); } catch { /* storage unavailable */ }
  }
  private restoreNavScroll(): void {
    const el = this.navScroll()?.nativeElement;
    let want = 0;
    try { want = Number(sessionStorage.getItem(Shell.NavScrollKey)) || 0; } catch { /* storage unavailable */ }
    if (!el || want <= 0) return;
    this.restoringNav = true;
    // Apply it again as the menu's items appear, until it holds or the user scrolls it.
    const ro = new ResizeObserver(() => apply());
    const stop = () => {
      this.restoringNav = false;
      ro.disconnect();
      for (const t of ['wheel', 'touchstart', 'keydown', 'pointerdown']) el.removeEventListener(t, stop);
    };
    const apply = () => { el.scrollTop = want; if (Math.abs(el.scrollTop - want) < 1) stop(); };
    for (const t of ['wheel', 'touchstart', 'keydown', 'pointerdown']) el.addEventListener(t, stop, { passive: true });
    ro.observe(el);
    for (const c of Array.from(el.children)) ro.observe(c);
    apply();
    const timer = setTimeout(stop, 3000);
    this.destroyRef.onDestroy(() => { clearTimeout(timer); stop(); });
  }
  private destroyRef = inject(DestroyRef);
  private readonly navRestore = afterNextRender(() => this.restoreNavScroll());
  /** The menu shrunk to icons (wide screens), remembered per browser. */
  rail = signal(Shell.savedRail());
  private static savedRail(): boolean { try { return localStorage.getItem('kpi.rail') === '1'; } catch { return false; } }
  toggleRail(): void {
    this.rail.set(!this.rail());
    try { localStorage.setItem('kpi.rail', this.rail() ? '1' : '0'); } catch { /* storage unavailable */ }
  }
  label = weekLabel;
  chip = chipKind;
  private url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => (e as NavigationEnd).urlAfterRedirects)), { initialValue: this.router.url });
  private allowed(need?: Need): boolean {
    switch (need) {
      case 'group': return this.auth.isGroup();
      case 'add': return this.auth.canAddWeek();
      case 'admin': return this.auth.isAdmin();
      case 'groupAdmin': return this.auth.isGroupAdmin();
      default: return true;
    }
  }
  private customDashboards = inject(CustomDashboards);
  /** The menu, with the custom dashboards (those in use, in their order) under their own heading after the hospital dashboards. */
  groups = computed(() => {
    const custom: NavGroup = { label: 'Custom dashboards', items: this.customDashboards.active().map(p => ({ path: `/custom/${p.key}`, label: p.label, icon: p.icon })) };
    const all = GROUPS.flatMap(g => (g.label === 'Hospital dashboards' && custom.items.length ? [g, custom] : [g]));
    return all.filter(g => this.allowed(g.need)).map(g => ({ ...g, items: g.items.filter(i => this.allowed(i.need)) }));
  });
  /** The hospital tabs: group users only, on the pages that show one hospital. */
  hospitalPicker = computed(() => {
    if (!this.auth.isGroup()) return false;
    const u = this.url();
    return u.startsWith('/dashboards') || u.startsWith('/custom/') || u.startsWith('/data-checks') || u === '/weeks' || u.startsWith('/weeks?') || u.startsWith('/weeks/new')
      || u.startsWith('/settings/surgeons');
  });
  /** A hospital user sees their hospital's name in the header instead of tabs. */
  ownHospital = computed(() => this.auth.hospital() ? this.hospitals.current()?.name ?? '' : '');
  /** Settings › Users: Group and each hospital, as tabs in the header (?of=group|<slug>). */
  usersScope = computed(() => this.url().startsWith('/settings/users'));
  usersOf = computed(() => { this.url(); return (this.router.parseUrl(this.router.url).queryParams['of'] as string | undefined) ?? 'group'; });
  chooseUsers(of: string): void { void this.router.navigate(['/settings/users'], { queryParams: { of: of === 'group' ? null : of } }); }
  weekPicker = computed(() => { const u = this.url(); return (u.startsWith('/dashboards') && !u.startsWith('/dashboards/trends')) || u.startsWith('/custom/') || u.startsWith('/data-checks'); });
  selected = computed(() => this.weeks.weeks.value()?.find(w => w.id === this.weeks.selectedId()) ?? null);
  weekQuery = computed(() => { const id = this.weeks.chosenId(); return id ? { week: id } : {}; });
  initials = computed(() => (this.auth.user()?.displayName ?? '?').split(' ').map(p => p[0]).slice(0, 2).join('').toUpperCase());
}
