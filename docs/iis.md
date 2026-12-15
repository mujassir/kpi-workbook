# Running OR Performance Dashboard on Windows IIS

## Build the package

On a machine with the .NET 8 SDK and Docker:

```bash
./scripts/publish-iis.sh
```

This writes the site folder to `publish/iis/` and the same thing zipped to `publish/kpi-workbook-iis.zip`.
The web app is built in a `node:24-alpine` container. To use this machine's Node instead (Angular needs 22.22.3+ or 24.15+), run `WEB_BUILD=local ./scripts/publish-iis.sh`.

The package is framework-dependent for win-x64. It contains no data: the database is created on first start.

## Server, once

1. Install the **ASP.NET Core 8 Hosting Bundle** (it adds the ASP.NET Core Module to IIS), then run `iisreset`.
2. Create an application pool with **.NET CLR version: No Managed Code**.
3. Create a **site** (not a sub-application: the app calls `/api` from the site root) pointing at the folder you unzip into, using that pool. Add an HTTPS binding.
4. Give the pool identity (`IIS AppPool\<pool name>`) **Modify** rights on the data folder:
   by default `<site folder>\data`, or the folder set as `DataFolder` in `web.config`.
   Keeping data outside the site folder is safer: it survives a redeploy that clears the site.

## Deploy or update

1. Stop the site (or drop an `app_offline.htm` in the site folder) so the DLLs are not locked.
2. Back up the data folder: copy `kpi.db` (with `kpi.db-wal` and `kpi.db-shm` if they are there) somewhere safe.
   The site is stopped, so the copy is complete.
3. Unzip `kpi-workbook-iis.zip` into the site folder, over the old files. Keep `data\` and your edited `web.config` if you changed it.
4. Start the site and open it. A new install asks for the admin password on the first visit.

### The database updates itself

There is nothing to run by hand. On start, the app brings an older `kpi.db` up to date and keeps every week, setting and user:
it adds the new columns, moves old data into place and recalculates weeks made by an older version. The first start after
an update can take a little longer while that runs.

The update that brought user access (group or one hospital; roles admin, editor, viewer) also:

- gives every existing user group access: they see every hospital, as before;
- keeps `admin` an admin and turns `office` into a **viewer** (it reads only and no longer uploads weeks). To let that
  user keep uploading, make them an admin, or a hospital editor, in Settings › Users;
- signs everyone out once.

The update that brought the **KPI Engine** (KPI Engine menu, group admins only):

- adds its tables: `KpiDefinitions`, `KpiFormulas`, `KpiDatasets`, `KpiDatasetSteps`, `KpiParameters`, `KpiFields`,
  `KpiParityResults` and `KpiEngineSettings`, and the column `KpiWeeks.CodedKpisJson`. Nothing existing is changed or removed;
- loads the KPI Engine's starting data, built into the app: 29 KPI definitions with their formulas (version 1, published),
  15 datasets, 17 parameters and the field list. A later update refreshes only the rows nobody has edited, so an admin's
  changes are kept;
- leaves **Engine settings → Calculation source** on **Built-in code**: the dashboards show exactly the figures they showed
  before. To move them to the KPI Engine formulas, run the parity check first (every KPI should match), then switch;
  every stored week is recalculated then, which takes a few seconds.

Checked on a copy of a database from the previous release (8b5d6bd, 12 weeks): it starts, adds the tables and the data
above, keeps every week's stored result and every row and setting as it was, and a second start changes nothing.

To go back to the previous version, stop the site, put the old files and the backed-up `kpi.db` back, and start it.
The new version's database is not meant for the old version.

The update that brought the **change log** and **Export to Excel** on Engine settings adds one table, `KpiEngineChanges`;
nothing existing is changed. The change log starts empty: it records changes from then on. The app's own time stamps
(last changed, published, last sign-in) are now sent as UTC, so pages show them in the viewer's local time; the times
from the hospital files are unchanged.

The update that brought **created and cloned KPIs**, **Edit KPI widgets** on the dashboards and **KPI groups** adds two
tables, `KpiDashboardLayouts` and `KpiGroups`; nothing existing is changed. The groups start as A to D with the names the
dashboards already showed, and every dashboard page shows its usual KPI widgets until a group admin edits them.

## PUT, PATCH and DELETE (WebDAV)

The API uses PUT, PATCH and DELETE (users, settings, weeks). When the IIS **WebDAV Publishing** feature is installed, its module and handler catch PUT and DELETE first and answer 405 Method Not Allowed (or 401), so saving settings or deleting a week or user fails.

The `web.config` in the package removes `WebDAVModule` and the `WebDAV` handler for this site only, and allows PUT, PATCH and DELETE in request filtering in case the server denies them. If they still fail:

- Check that the server allows these sections to be set per site. A 500.19 error means a section is locked at server level: in IIS Manager, open **Configuration Editor** at the server level and choose **Unlock Section** for `system.webServer/modules`, `system.webServer/handlers` and `system.webServer/security/requestFiltering`.
- Or, if nothing else on the server needs it, uninstall **WebDAV Publishing** (Server Manager > Web Server > Common HTTP Features).

## Uploads

Uploads go up to 100 MB. `web.config` raises the IIS request filtering limit (30 MB by default) to match, and the app raises the in-process server's own limit.

## Logs and troubleshooting

- A 500.30 or 502.5 error on start: set `stdoutLogEnabled="true"` in `web.config`, reload, and read `logs\stdout_*.log`. Turn it off again afterwards.
- The Windows Event Log (Application, source "IIS AspNetCore Module V2") also records start failures.

## Forgot the admin password

On the server, in the site folder, as a user who can write the data folder:

```bat
KpiWorkbook.Api.exe --reset-admin
```

If `web.config` sets `DataFolder`, set it in the console first (`set DataFolder=D:\KpiWorkbook\data`), since the console does not read `web.config`.
