import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Auth } from '../core/auth';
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
  { label: 'Group', need: 'group', items: [
    { path: '/group', label: 'Group overview', icon: 'hospital' },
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
    { path: '/dashboards/trends', label: 'Trends', icon: 'profitability' },
  ] },
  { label: 'Weekly data', items: [
    { path: '/weeks', label: 'Week history', icon: 'periods' },
    { path: '/weeks/new', label: 'Add week', icon: 'data-import', need: 'add' },
    { path: '/data-checks', label: 'Data checks', icon: 'data-quality' },
  ] },
  { label: 'Settings', need: 'admin', items: [
    { path: '/settings/hospitals', label: 'Hospitals', icon: 'hospital' },
    { path: '/settings/clinics', label: 'Clinics', icon: 'list', need: 'groupAdmin' },
    { path: '/settings/targets', label: 'Baselines and targets', icon: 'star' },
    { path: '/settings/rules', label: 'Rejection mapping', icon: 'template', need: 'groupAdmin' },
    { path: '/settings/cancellation-rules', label: 'Cancellation mapping', icon: 'template', need: 'groupAdmin' },
    { path: '/settings/surgeons', label: 'Surgeon roster', icon: 'doctors' },
    { path: '/settings/import', label: 'Import Setting', icon: 'data-import', need: 'groupAdmin' },
    { path: '/settings/users', label: 'Users', icon: 'lock', need: 'groupAdmin' },
  ] },
];

/** The app frame: menus on the left; on dashboards, the week picker at the top. */
@Component({
  selector: 'v-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Chip, Icon],
  template: `
    <a class="skip" href="#main">Skip to content</a>
    <div class="layout" [class.open]="menuOpen()">
      <nav class="side" aria-label="Menu">
        <a class="brand" routerLink="/dashboards/overview" [queryParams]="weekQuery()">
          <span class="mark" aria-hidden="true"><v-icon name="kpi-workbook" [size]="20" /></span>
          <span class="word">OR Performance<small>Dashboard · weekly KPIs</small></span>
        </a>
        <div class="nav-scroll">
          @for (g of groups(); track g.label) {
            <div class="group">{{ g.label }}</div>
            @for (i of g.items; track i.path) {
              <a [routerLink]="i.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: i.path === '/weeks' }"
                 [queryParams]="i.path.startsWith('/dashboards') || i.path === '/data-checks' ? weekQuery() : {}" (click)="menuOpen.set(false)">
                <v-icon [name]="i.icon" /><span>{{ i.label }}</span>
              </a>
            }
          }
        </div>
        <div class="me">
          <span class="avatar" aria-hidden="true">{{ initials() }}</span>
          <span class="who"><strong>{{ auth.user()?.displayName }}</strong><small>{{ auth.user()?.userName }} · {{ auth.accessLabel(hospitals.current()?.name) }}</small></span>
          <button class="icon-btn" type="button" (click)="auth.logout()" aria-label="Sign out" title="Sign out"><v-icon name="logout" /></button>
        </div>
      </nav>
      <div class="scrim" (click)="menuOpen.set(false)" aria-hidden="true"></div>

      <div class="main-col">
        <header class="ctx">
          <button class="icon-btn menu" type="button" (click)="menuOpen.set(!menuOpen())" [attr.aria-expanded]="menuOpen()" aria-label="Menu"><v-icon name="menu" /></button>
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
          <button class="icon-btn" type="button" (click)="theme.toggle()" [attr.aria-label]="theme.mode() === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'">
            <v-icon [name]="theme.mode() === 'dark' ? 'sun' : 'moon'" />
          </button>
        </header>
        <main id="main" tabindex="-1"><router-outlet /></main>
      </div>
    </div>
  `,
  styles: `
    .skip { position: absolute; left: -999px; } .skip:focus { left: 8px; top: 8px; z-index: 30; background: var(--surface-solid); padding: 6px 10px; border-radius: 8px; }
    .layout { display: grid; grid-template-columns: 252px 1fr; min-height: 100vh; }
    .side { position: sticky; top: 0; height: 100vh; display: flex; flex-direction: column; padding: 16px 12px; box-sizing: border-box;
            background: var(--surface); backdrop-filter: blur(18px); border-right: 1px solid var(--border); z-index: 20; }
    .brand { display: flex; align-items: center; gap: 10px; padding: 4px 8px 12px; color: var(--text); text-decoration: none; }
    .brand:hover { text-decoration: none; }
    .mark { width: 36px; height: 36px; border-radius: 11px; display: grid; place-items: center; color: #fff; background: linear-gradient(135deg, var(--accent), #6366f1); flex: none; }
    .word { font-size: 16px; font-weight: 800; letter-spacing: .02em; line-height: 1; }
    .word small { display: block; font-size: 10px; font-weight: 600; letter-spacing: .12em; text-transform: uppercase; color: var(--text-3); margin-top: 4px; }
    .nav-scroll { flex: 1; overflow-y: auto; margin: 0 -4px; padding: 0 4px; }
    .group { font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: .1em; color: var(--text-3); padding: 14px 10px 6px; }
    .nav-scroll a { display: flex; align-items: center; gap: 10px; padding: 7px 10px; margin: 1px 0; border-radius: 10px; color: var(--text-2); font-weight: 500; text-decoration: none; }
    .nav-scroll a v-icon { color: var(--text-3); }
    .nav-scroll a:hover { background: var(--surface-2); color: var(--text); }
    .nav-scroll a.active { background: var(--accent-soft); color: var(--accent-strong); font-weight: 600; }
    .nav-scroll a.active v-icon { color: var(--accent); }
    .me { display: flex; align-items: center; gap: 10px; padding: 12px 8px 4px; margin-top: 8px; border-top: 1px solid var(--border); }
    .avatar { width: 34px; height: 34px; border-radius: 50%; display: grid; place-items: center; flex: none; font-weight: 700; font-size: 13px; color: #fff;
              background: linear-gradient(135deg, var(--accent), #6366f1); }
    .who { display: flex; flex-direction: column; min-width: 0; flex: 1; line-height: 1.25; }
    .who strong { font-size: 13.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .who small { color: var(--text-3); font-size: 12px; }
    .icon-btn { width: 36px; height: 36px; flex: none; display: grid; place-items: center; border-radius: 10px; border: 1px solid var(--border); background: var(--surface-solid);
                color: var(--text-2); cursor: pointer; }
    .icon-btn:hover { color: var(--accent); border-color: var(--accent); }
    .main-col { min-width: 0; }
    .ctx { position: sticky; top: 0; z-index: 10; display: flex; gap: 12px; align-items: center; padding: 12px 28px; min-height: 38px;
           background: var(--surface); backdrop-filter: blur(18px); border-bottom: 1px solid var(--border); }
    .scope { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; flex: 1; min-width: 0; }
    .seg { display: inline-flex; border: 1px solid var(--border); border-radius: 999px; overflow: hidden; background: var(--surface-solid); }
    .seg button { all: unset; cursor: pointer; padding: 6px 14px; font-size: 13px; font-weight: 500; color: var(--text-2); white-space: nowrap; }
    .seg button + button { border-left: 1px solid var(--border); }
    .seg button.on { background: var(--accent); color: #fff; font-weight: 600; }
    .seg button:focus-visible { outline: 2px solid var(--accent); outline-offset: -2px; }
    .own { display: inline-flex; align-items: center; gap: 6px; font-weight: 700; font-size: 14px; color: var(--text); padding: 4px 2px; }
    .own v-icon { color: var(--accent); }
    .pick select { max-width: min(420px, 70vw); border-radius: 999px; padding: 6px 14px; font-size: 13px; }
    main { padding: 24px 28px 48px; }
    .menu, .scrim { display: none; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    @media (max-width: 900px) {
      .layout { grid-template-columns: 1fr; }
      .side { position: fixed; left: 0; width: 260px; transform: translateX(-100%); transition: transform .2s; }
      .layout.open .side { transform: none; }
      .layout.open .scrim { display: block; position: fixed; inset: 0; background: rgba(0,0,0,.3); z-index: 15; }
      .menu { display: grid; }
      main { padding: 16px; }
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
  groups = computed(() => GROUPS.filter(g => this.allowed(g.need)).map(g => ({ ...g, items: g.items.filter(i => this.allowed(i.need)) })));
  /** The hospital tabs: group users only, on the pages that show one hospital. */
  hospitalPicker = computed(() => {
    if (!this.auth.isGroup()) return false;
    const u = this.url();
    return u.startsWith('/dashboards') || u.startsWith('/data-checks') || u === '/weeks' || u.startsWith('/weeks?') || u.startsWith('/weeks/new')
      || u.startsWith('/settings/surgeons');
  });
  /** A hospital user sees their hospital's name in the header instead of tabs. */
  ownHospital = computed(() => this.auth.hospital() ? this.hospitals.current()?.name ?? '' : '');
  /** Settings › Users: Group and each hospital, as tabs in the header (?of=group|<slug>). */
  usersScope = computed(() => this.url().startsWith('/settings/users'));
  usersOf = computed(() => { this.url(); return (this.router.parseUrl(this.router.url).queryParams['of'] as string | undefined) ?? 'group'; });
  chooseUsers(of: string): void { void this.router.navigate(['/settings/users'], { queryParams: { of: of === 'group' ? null : of } }); }
  weekPicker = computed(() => { const u = this.url(); return (u.startsWith('/dashboards') && !u.startsWith('/dashboards/trends')) || u.startsWith('/data-checks'); });
  selected = computed(() => this.weeks.weeks.value()?.find(w => w.id === this.weeks.selectedId()) ?? null);
  weekQuery = computed(() => { const id = this.weeks.chosenId(); return id ? { week: id } : {}; });
  initials = computed(() => (this.auth.user()?.displayName ?? '?').split(' ').map(p => p[0]).slice(0, 2).join('').toUpperCase());
}
