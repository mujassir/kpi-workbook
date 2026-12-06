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
2. Unzip `kpi-workbook-iis.zip` into the site folder, over the old files. Keep `data\` and your edited `web.config` if you changed it.
3. Start the site and open it. The first visit asks for the admin password.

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
