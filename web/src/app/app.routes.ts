import { Routes } from '@angular/router';
import { adminGuard, authGuard } from './core/auth';
import { Dashboard, TrendsPage } from './features/dashboards';
import { SettingsImportPage } from './features/settings-import';
import { ClinicsPage, RulesPage, SurgeonsPage, TargetsPage, UsersPage } from './features/settings';
import { NewWeekPage, WeekDetailsPage, WeeksPage } from './features/weeks';
import { Login, Setup } from './layout/login';
import { Shell } from './layout/shell';

export const routes: Routes = [
  { path: 'login', component: Login, title: 'Sign in · ORT Dashboard' },
  { path: 'setup', component: Setup, title: 'Set up · ORT Dashboard' },
  {
    path: '', component: Shell, canActivate: [authGuard], children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboards/overview' },
      { path: 'dashboards/overview', component: Dashboard, data: { view: 'overview' }, title: 'Overview · ORT Dashboard' },
      { path: 'dashboards/opd', component: Dashboard, data: { view: 'opd' }, title: 'OPD to OR · ORT Dashboard' },
      { path: 'dashboards/er', component: Dashboard, data: { view: 'er' }, title: 'ER to OR · ORT Dashboard' },
      { path: 'dashboards/booking', component: Dashboard, data: { view: 'booking' }, title: 'Booking · ORT Dashboard' },
      { path: 'dashboards/cancellations', component: Dashboard, data: { view: 'cancellations' }, title: 'Cancellations · ORT Dashboard' },
      { path: 'dashboards/rejections', component: Dashboard, data: { view: 'rejections' }, title: 'Insurance rejections · ORT Dashboard' },
      { path: 'dashboards/above-target', component: Dashboard, data: { view: 'above' }, title: 'Above-target cases · ORT Dashboard' },
      { path: 'dashboards/trends', component: TrendsPage, title: 'Trends · ORT Dashboard' },
      { path: 'weeks', component: WeeksPage, title: 'Weeks · ORT Dashboard' },
      { path: 'weeks/new', component: NewWeekPage, title: 'New week · ORT Dashboard' },
      { path: 'weeks/:id', component: WeekDetailsPage, title: 'Week · ORT Dashboard' },
      { path: 'data-checks', component: Dashboard, data: { view: 'checks' }, title: 'Data checks · ORT Dashboard' },
      { path: 'settings', canActivate: [adminGuard], children: [
        { path: '', pathMatch: 'full', redirectTo: 'clinics' },
        { path: 'clinics', component: ClinicsPage, title: 'Clinics · ORT Dashboard' },
        { path: 'targets', component: TargetsPage, title: 'Baselines and targets · ORT Dashboard' },
        { path: 'rules', component: RulesPage, title: 'Rejection mapping · ORT Dashboard' },
        { path: 'surgeons', component: SurgeonsPage, title: 'Surgeon roster · ORT Dashboard' },
        { path: 'users', component: UsersPage, title: 'Users · ORT Dashboard' },
        { path: 'import', component: SettingsImportPage, title: 'Import settings · ORT Dashboard' },
      ] },
    ],
  },
  { path: '**', redirectTo: '' },
];
