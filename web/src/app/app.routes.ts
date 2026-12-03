import { Routes } from '@angular/router';
import { adminGuard, authGuard } from './core/auth';
import { Dashboard, TrendsPage } from './features/dashboards';
import { SettingsImportPage } from './features/settings-import';
import { ClinicsPage, RulesPage, SurgeonsPage, TargetsPage, UsersPage } from './features/settings';
import { NewWeekPage, WeekDetailsPage, WeeksPage } from './features/weeks';
import { Login, Setup } from './layout/login';
import { Shell } from './layout/shell';

export const routes: Routes = [
  { path: 'login', component: Login, title: 'Sign in · KPI Workbook' },
  { path: 'setup', component: Setup, title: 'Set up · KPI Workbook' },
  {
    path: '', component: Shell, canActivate: [authGuard], children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboards/overview' },
      { path: 'dashboards/overview', component: Dashboard, data: { view: 'overview' }, title: 'Overview · KPI Workbook' },
      { path: 'dashboards/opd', component: Dashboard, data: { view: 'opd' }, title: 'OPD to OR · KPI Workbook' },
      { path: 'dashboards/er', component: Dashboard, data: { view: 'er' }, title: 'ER to OR · KPI Workbook' },
      { path: 'dashboards/booking', component: Dashboard, data: { view: 'booking' }, title: 'Booking · KPI Workbook' },
      { path: 'dashboards/cancellations', component: Dashboard, data: { view: 'cancellations' }, title: 'Cancellations · KPI Workbook' },
      { path: 'dashboards/rejections', component: Dashboard, data: { view: 'rejections' }, title: 'Insurance rejections · KPI Workbook' },
      { path: 'dashboards/above-target', component: Dashboard, data: { view: 'above' }, title: 'Above-target cases · KPI Workbook' },
      { path: 'dashboards/trends', component: TrendsPage, title: 'Trends · KPI Workbook' },
      { path: 'weeks', component: WeeksPage, title: 'Weeks · KPI Workbook' },
      { path: 'weeks/new', component: NewWeekPage, title: 'New week · KPI Workbook' },
      { path: 'weeks/:id', component: WeekDetailsPage, title: 'Week · KPI Workbook' },
      { path: 'data-checks', component: Dashboard, data: { view: 'checks' }, title: 'Data checks · KPI Workbook' },
      { path: 'settings', canActivate: [adminGuard], children: [
        { path: '', pathMatch: 'full', redirectTo: 'clinics' },
        { path: 'clinics', component: ClinicsPage, title: 'Clinics · KPI Workbook' },
        { path: 'targets', component: TargetsPage, title: 'Baselines and targets · KPI Workbook' },
        { path: 'rules', component: RulesPage, title: 'Rejection mapping · KPI Workbook' },
        { path: 'surgeons', component: SurgeonsPage, title: 'Surgeon roster · KPI Workbook' },
        { path: 'users', component: UsersPage, title: 'Users · KPI Workbook' },
        { path: 'import', component: SettingsImportPage, title: 'Import settings · KPI Workbook' },
      ] },
    ],
  },
  { path: '**', redirectTo: '' },
];
