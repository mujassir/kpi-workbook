import { KpiGroupsPage } from './features/kpi-groups';
import { Routes } from '@angular/router';
import { addWeekGuard, adminGuard, authGuard, groupAdminGuard, syncPageGuard, groupGuard } from './core/auth';
import { Dashboard, GroupPage } from './features/dashboards';
import { TrendsPage } from './features/trends';
import { SettingsImportPage } from './features/settings-import';
import { HisSyncPage } from './features/his-sync';
import { CustomDashboardPage } from './features/custom-dashboard';
import { CustomDashboardsSettingsPage } from './features/custom-dashboards-settings';
import { KpiDatasetEditorPage, KpiDatasetsPage, KpiFormulaEditorPage, KpiEngineConfigPage, KpiFormulasPage, KpiParametersPage } from './features/kpi-formulas';
import { KpiNewPage } from './features/kpi-new';
import { unsavedGuard } from './core/unsaved';
import { CancellationRulesPage, ClinicsPage, HospitalsPage, RulesPage, SurgeonsPage, TargetsPage, UsersPage } from './features/settings';
import { NewWeekPage, WeekDetailsPage, WeeksPage } from './features/weeks';
import { PastWeeksPage } from './features/past-weeks';
import { Login, Setup } from './layout/login';
import { Shell } from './layout/shell';

export const routes: Routes = [
  { path: 'login', component: Login, title: 'Sign in · OR Performance Dashboard' },
  { path: 'setup', component: Setup, title: 'Set up · OR Performance Dashboard' },
  {
    path: '', component: Shell, canActivate: [authGuard], children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboards/overview' },
      { path: 'group', component: GroupPage, canActivate: [groupGuard], title: 'Group overview · OR Performance Dashboard' },
      { path: 'dashboards/trends', component: TrendsPage, canDeactivate: [unsavedGuard], title: 'Trends · OR Performance Dashboard' },
      // The dashboards (Settings → Dashboards), at /dashboards/<key>; Trends above keeps its own page. Old /custom/<key> links still work.
      { path: 'dashboards/:key', component: CustomDashboardPage, canDeactivate: [unsavedGuard], title: 'Dashboard · OR Performance Dashboard' },
      { path: 'custom/:key', redirectTo: 'dashboards/:key' },
      { path: 'weeks', component: WeeksPage, title: 'Week history · OR Performance Dashboard' },
      { path: 'weeks/new', component: NewWeekPage, canActivate: [addWeekGuard], title: 'Add week · OR Performance Dashboard' },
      { path: 'weeks/import', component: PastWeeksPage, canActivate: [addWeekGuard], title: 'Import past weeks · OR Performance Dashboard' },
      { path: 'weeks/:id', component: WeekDetailsPage, title: 'Week · OR Performance Dashboard' },
      { path: 'data-checks', component: Dashboard, data: { view: 'checks' }, title: 'Data checks · OR Performance Dashboard' },
      { path: 'kpi-engine', canActivate: [groupAdminGuard], children: [
        { path: '', pathMatch: 'full', redirectTo: 'kpis' },
        { path: 'kpis', component: KpiFormulasPage, title: 'KPIs · KPI Engine · OR Performance Dashboard' },
        { path: 'kpis/new', component: KpiNewPage, canDeactivate: [unsavedGuard], title: 'New KPI · KPI Engine · OR Performance Dashboard' },
        { path: 'kpis/:code', component: KpiFormulaEditorPage, canDeactivate: [unsavedGuard], title: 'KPI formula · KPI Engine · OR Performance Dashboard' },
        { path: 'groups', component: KpiGroupsPage, canDeactivate: [unsavedGuard], title: 'KPI groups · KPI Engine · OR Performance Dashboard' },
        { path: 'datasets', component: KpiDatasetsPage, title: 'Datasets · KPI Engine · OR Performance Dashboard' },
        { path: 'datasets/:key', component: KpiDatasetEditorPage, canDeactivate: [unsavedGuard], title: 'Dataset · KPI Engine · OR Performance Dashboard' },
        { path: 'parameters', component: KpiParametersPage, canDeactivate: [unsavedGuard], title: 'Parameters · KPI Engine · OR Performance Dashboard' },
        { path: 'settings', component: KpiEngineConfigPage, title: 'Engine settings · KPI Engine · OR Performance Dashboard' },
      ] },
      { path: 'settings', canActivate: [adminGuard], children: [
        { path: '', pathMatch: 'full', redirectTo: 'hospitals' },
        { path: 'hospitals', component: HospitalsPage, title: 'Hospitals · OR Performance Dashboard' },
        { path: 'clinics', component: ClinicsPage, canDeactivate: [unsavedGuard], canActivate: [groupAdminGuard], title: 'Clinics · OR Performance Dashboard' },
        { path: 'targets', component: TargetsPage, canDeactivate: [unsavedGuard], title: 'Baselines and targets · OR Performance Dashboard' },
        { path: 'rules', component: RulesPage, canDeactivate: [unsavedGuard], canActivate: [groupAdminGuard], title: 'Rejection mapping · OR Performance Dashboard' },
        { path: 'cancellation-rules', component: CancellationRulesPage, canDeactivate: [unsavedGuard], canActivate: [groupAdminGuard], title: 'Cancellation mapping · OR Performance Dashboard' },
        { path: 'surgeons', component: SurgeonsPage, title: 'Surgeon roster · OR Performance Dashboard' },
        { path: 'users', component: UsersPage, canActivate: [groupAdminGuard], title: 'Users · OR Performance Dashboard' },
        { path: 'dashboards', component: CustomDashboardsSettingsPage, canActivate: [groupAdminGuard], title: 'Dashboards · OR Performance Dashboard' },
        { path: 'custom-dashboards', redirectTo: 'dashboards' },
        { path: 'import', component: SettingsImportPage, canActivate: [groupAdminGuard], title: 'Import settings · OR Performance Dashboard' },
        { path: 'sync', component: HisSyncPage, canActivate: [syncPageGuard], title: 'HIS sync · OR Performance Dashboard' },
      ] },
    ],
  },
  { path: '**', redirectTo: '' },
];
