# HIS sync service: pull the 4 KPI sources from every hospital, 1 year back and kept current

## Context
Today each week of the OR Performance Dashboard is built by hand: someone exports 4 reports per hospital (Consolidated
Admission Requests, Approval Desk, Same-day cancellations, SSI) and uploads them (`KpiService.CreateAsync`,
`src/KpiWorkbook.Api/Kpi/KpiService.cs:78`). The goal is to stop the uploads: a background service reads the HIS
group DB for each hospital's connection string, calls each hospital's stored procedures for the 4 sources, backfills
the last 52 weeks and then keeps the current and recent weeks in sync. The KPI app turns that data into weeks
automatically.

Decisions taken:
- **A separate sync service**: a small ASP.NET Core API with a BackgroundService.
- **SQL Server** on the HIS group DB, the hospital DBs and (per mujassir/kpi-workbook#22) the KPI app's own DB.
- **All 4 sources** come from HIS stored procedures (cancellations included).
- **Sync owns synced weeks.** A week uploaded by hand is never overwritten unless an admin switches it to sync.

### What the SQL Server move (#22) changes here
With SQL Server there is no single-writer limit any more. So the two services hand data over **through the database,
not HTTP**:
- The sync service writes its own tables in a **`sync` schema** in the KPI SQL Server DB. They have their own
  DbContext, their own EF migrations, and their own history table `sync.__EFMigrationsHistory`.
- The KPI app reads the changed snapshots from `sync.*` and builds the weeks itself, because it owns the parsers and
  the recalculation.

This drops the API key, the changes/weeks HTTP endpoints and the typed client. Turn on `READ_COMMITTED_SNAPSHOT` on
the DB so that reads and the sync's writes don't block each other.

**Order:** the KPI-app side (Part 2) lands on top of #22's EF migrations: its schema change is a migration, not
`SchemaUpgrade` DDL. The sync service (Part 1) has no dependency on #22 and can be built in parallel.

## Architecture
```
HIS group DB ──(hospital list + conn strings)──┐
Hospital DB 1..N ──(4 stored procs per week)───┤→ KpiWorkbook.Sync (API + BackgroundService)
                                               │        writes  sync.SyncState / sync.Snapshot / sync.SyncJob
                                               │        reads   sync.RunRequest (queue)
KPI SQL Server DB ─────────────────────────────┘
KpiWorkbook.Api: SyncApplier (BackgroundService) compares each week's snapshot hashes with KpiWeek.SyncHash
                 → KpiService.UpsertSyncedWeeksAsync → existing parsers → recalculate once per hospital
```

**Assumption: each stored procedure returns the same output as the Excel file imported today.** That means the same
column names, the same column order and the same values: one result set per sheet the parser reads. So each source
is stored as it comes back from the procedure (its result sets, as tables), and the KPI app turns each result set
into a `KpiSheet` (`KpiFileReader.cs:9`). It then runs the **same parsers as the upload**: `ParseAdmissions`,
`ParseApprovals`, `ParseCancellations` and `ParseSsi` (`KpiService.cs:1049-1212`).

This means:
- no column mapping and no new parsing code;
- a synced week and an uploaded week of the same data give the same rows and KPIs;
- every column is kept, so the extra columns the KPIs read from `RowJson` (`KpiCalculator.cs:24`) still work.

The exact output each procedure must give is in "Procedure output contract" below.

## Part 1: new project `src/KpiWorkbook.Sync` (net8.0 minimal API)
Packages: Microsoft.Data.SqlClient (HIS procedures) and EF Core SqlServer (`sync` schema). *(As built: no Dapper, Polly or
Cronos; retries, the breaker and the schedule are a few lines in `SyncWorker`/`SyncPlanner`. Shared code (entities, the
snapshot codec, the contract check, the rules and the read queries) is in `src/KpiWorkbook.SyncData`, used by both apps.)*

**Config (`appsettings.json` + env/secrets):**
- `ConnectionStrings:Kpi`: the same KPI SQL Server DB (#22); the sync login has rights on the `sync` schema only.
  **This is the only link to the KPI app.** The sync service has no KPI URL and makes no HTTP calls to it, in
  either direction. Everything goes through the `sync` tables:
  - sync → KPI: `Snapshot`, `SyncJob`, `WorkerStatus`, `ErrorLog`, `HisProject`;
  - KPI → sync: `HospitalControl`, `Control`, `SourceControl`, `RunRequest`.
  The KPI app's `Sync:UiUrl` is only for a link to the status page.
- `GroupDb:ConnectionString`: the HIS group DB (from env/secrets, not in git).
- **The hospitals to sync are not in config.** The group admin picks them in the KPI app (Settings → HIS sync →
  Settings → "Hospitals to sync"). That stores them in `sync.HospitalControl` as ProjectId → KPI hospital (see "Sync
  controls"). A fresh install syncs nothing until a hospital is added there. Both UIs then say "No hospitals to sync
  yet: add them in the KPI app".
- The service reads **`STP_Project`** in two ways:
  - **All projects, without secrets**: every directory refresh (hourly, or on "Refresh hospitals") copies each
    project's ProjectId, SetupId and name into `sync.HisProject`, **without the connection string**. That way the
    KPI app can offer a list to pick from, without access to the group DB.
  - **The chosen ones, with their connection strings**: only for the ProjectIds in `sync.HospitalControl` that are
    enabled, kept in memory only.
- A chosen ProjectId that is no longer in `STP_Project` is reported on both UIs and skipped. `SetupId` is passed to
  the procedures when they take one (`@ProjectId`/`@SetupId` in `Sources[].Parameters`).
- The `STP_Project` column names live in config (`GroupDb:ProjectTable`, `GroupDb:Columns`), so they can be fixed
  once they are confirmed against the HIS DB.

```json
"GroupDb": { "ConnectionString": "<from env>", "ProjectTable": "STP_Project",
             "Columns": { "ProjectId": "ProjectId", "SetupId": "SetupId", "Name": "ProjectName", "ConnectionString": "ConnectionString" } }
```
- `Sources[]`: one per report, filled in from the procedure details you provide:
  `Kind` (admissions/approvals/cancellations/ssi), `Procedure`, `Parameters` (e.g. `@FromDate`, `@ToDate`,
  `@ProjectId`/`@SetupId`), `CommandTimeoutSec`, and `HasHeader` (false for SSI). There is no column map: the output
  is the export's. The procedure filters by the week through `@FromDate`/`@ToDate`, so the sync service never reads
  the columns itself.
- `Defaults` *(as built; first planned as cron expressions)*: `CurrentWeekMinutes` (30), `RecentWeeks` (4) at `RecentWeeksAt` (02:00, nightly),
  `BackfillWeeks` (52), `BackfillWindow` (off-peak hours, e.g. 22:00–06:00), `MaxParallelHospitals` (4),
  1 query at a time per hospital. These are only the **first-start defaults**: once a group admin changes a control
  (see "Sync controls"), the value in the `sync.Control*` tables wins. The group DB connection string stays in config only.
  The hospital list is never in config: it lives in `sync.HospitalControl`.

**Pieces:**
- `HospitalDirectory`: reads `STP_Project` from the group DB every hour (or on a "Refresh hospitals" request). It
  writes the project list without connection strings to `sync.HisProject`. It keeps the connection strings of the
  hospitals chosen in `sync.HospitalControl` in memory. Connection strings are never logged, stored or returned.
- `ProcDiscovery` (read-only, `GET /api/discover/{hospital}`) lists candidate procedures with their parameters and
  first result set, from `sys.procedures`, `sys.parameters` and `sys.dm_exec_describe_first_result_set`. It is for
  checking and confirming the procedure for each source.
- `SourcePuller`: runs one procedure for (hospital, source, week Sunday–Saturday, same rule as
  `KpiCalculator.Sunday`) on a read-only login with `CommandTimeout`. It reads **every result set** (`NextResult`) as
  column names + rows, with values kept typed (dates as dates, numbers as numbers), the way the Excel reader gives
  them. It hashes them (SHA-256 of the normalised values). It also runs a light **contract check** on every pull:
  the required columns are present, and for SSI there are at least 30 columns. A pull that fails the check is a
  Failed job ("Approval Desk procedure is missing column ApprovalType"), so the KPI weeks are never fed bad data.
- `SyncPlanner`: makes the work list.
  - **Backfill**: on first start (and for a new hospital), every (hospital, source, week) for the last 52 weeks,
    newest first. It runs only inside `BackfillWindow` and resumes from the state table.
  - **Rolling**: the current week every 30 min. The last 4 closed weeks nightly (approvals, SSI and cancellations
    are completed late). A week becomes "settled" after 4 weeks and is then re-pulled only on request.
  - **On request**: rows in `sync.RunRequest` (written only by the KPI app's group-admin page).
- `SyncWorker` (BackgroundService): takes the planner's work and runs it with a global limit plus one query at a
  time per hospital. It retries with backoff, and a per-hospital circuit breaker means an offline hospital doesn't
  stall the rest. If the hash is unchanged, it only records `LastCheckedAt`. If the hash changed, it upserts the
  snapshot and its hash. *(As built: no `Version` column; the KPI app compares hashes, see Part 2.)*
- **Tables (`sync` schema):**
  - `SyncState(HospitalCode, HospitalSlug, Source, WeekStart, Status, Hash, RowCount, LastCheckedAt, LastChangedAt, Attempts, Error)`
  - `Snapshot(HospitalSlug, Source, WeekStart, ResultSetsJson nvarchar(max), Hash, RowCount, PulledAt)`: the latest
    snapshot only. `ResultSetsJson` is `[{columns: [...], types: [...], rows: [[...]]}, ...]`, one entry per result set;
    each value keeps its type (numbers and booleans as JSON's own, text as strings, dates as `{"d": "ISO"}`), so the
    parsers see what the Excel reader gives them.
  - `SyncJob(Id, HospitalSlug, Source, WeekStart, Trigger, Status, QueuedAt, StartedAt, FinishedAt, RowCount, Changed, Error, DurationMs)`:
    one row per pull. `Trigger` is backfill, rolling or request. `Status` is Queued → Running → Done (Changed or
    Unchanged) or Failed. This table drives the status UI. It keeps 30 days of finished jobs, cleared nightly.
  - `RunRequest(Id, Kind, HospitalSlug?, Source?, From?, To?, RequestedBy, CreatedAt, DoneAt, Result)`. `Kind` is
    run, backfill, retry-failed, refresh-hospitals or cancel-running. These are one-off actions. Standing settings
    (pause, enable, schedules) live in the control tables below.
  - `Control`, `HospitalControl`, `SourceControl` and `ControlLog`: the group admin's sync settings and their audit
    log (see "Sync controls"). `HospitalControl` is also **the list of hospitals to sync** (ProjectId → KPI hospital).
  - `HisProject(ProjectId, SetupId, Name, SeenAt)`: the `STP_Project` list, with no connection strings, for the KPI
    app's picker.
  - `ErrorLog`: the sync service's warnings and exceptions (see "Exception log").
  - `WorkerStatus` is a single row: State (Running / Paused / Stopped, plus who set it, why, and until when),
    LastTickAt (heartbeat), StartedAt, BackfillDone,
    BackfillTotal, LastDirectoryRefreshAt, NextCurrentWeekRun, NextRecentWeeksRun, and the ProjectIds missing from
    `STP_Project`. The worker updates it every tick. The KPI app reads it to show "offline" when the heartbeat is
    more than 2 minutes old.
- **Endpoints: all GET, read-only.** They sit behind the internal network or IIS Windows auth: `GET /health`,
  `GET /api/sync/status`, `GET /api/discover/{hospital}`, plus the UI's endpoints below. The sync service has **no**
  endpoint that changes anything. Every action and setting comes from the KPI app through the `sync` tables.

### Status UI (served by the sync service at `/`): read-only
A monitoring page only. It has **no buttons, forms or settings**: it only shows what the worker is doing. Every
action (run, backfill, retry, pause, stop, refresh) and every setting is in the KPI app's group-admin page.

This is a plain page: `wwwroot/index.html` with vanilla JS and CSS, so there is no build step and the sync project
stays a single .NET project. It refreshes every 5 s from JSON endpoints. Access is the same as the API: internal
network, or IIS Windows auth. If neither applies, a `Ui:Password` from config guards it with a cookie.

**Sections, top to bottom:**
1. **Summary bar**:
   - service state (Running / Paused / Stopped) and uptime. When paused, it shows who paused it, why and until when
     (as set in the KPI app);
   - whether the backfill window is open now;
   - overall backfill progress, e.g. "Backfill 412 / 624 weeks (66%)" with a progress bar;
   - the last directory refresh from `STP_Project`;
   - next scheduled runs (current week, recent weeks);
   - counts: running, queued, failed in the last 24 h.
2. **In progress**: the jobs running now (hospital, source, week, trigger, started, elapsed time), live.
3. **Queue**: queued jobs grouped by trigger (backfill, rolling, request), with a count and the next 20 in order.
4. **Hospitals × sources grid**: one row per configured hospital, one column per source (Admissions, Approval Desk,
   Cancellations, SSI). Each cell shows the weeks synced out of 52, the last change, and a colour: green (up to
   date), blue (running), grey (queued or not started), amber (behind schedule), red (last pull failed). Hospital
   rows also show problems, e.g. "ProjectId 104 not found in STP_Project" or "hospital DB unreachable, retrying at
   14:20" (circuit breaker open).
5. **Week drill-down**: click a cell to see that hospital × source as a week-by-week list for the last 52 weeks,
   each with its status, rows, hash changed or not, last checked and last changed.
6. **Recent jobs**: the last 100 finished jobs (time, hospital, source, week, Changed / Unchanged / Failed, rows,
   duration). You can filter by hospital, source and status.
7. **Errors**: failing (hospital, source, week) with the error message, attempts and next retry.
8. **Current settings** (view only): the effective values of the sync controls (global, per hospital, per source),
   and the last 20 entries of the change log. A note says "Change these in the KPI app → Settings → HIS sync".
9. **Requests**: the latest `RunRequest`s from the KPI app (who, what, when, done or pending, result), so an ops
   person can see that a requested run was picked up.

### Sync controls (set by the group admin)
The worker reads these at the start of every tick (at most 30 s), so a change takes effect within a minute without
a restart. Every change is written to `sync.ControlLog` (who, when, which setting, old value → new value, reason).

**Whole sync (`sync.Control`, one row):**
| Setting | Values | What it does |
|---|---|---|
| Mode | Running / Paused / Stopped | **Paused**: no new jobs start, running jobs finish, the queue is kept. **Stopped**: running jobs are cancelled (marked Cancelled) and the queue is cleared; on resume the planner works out again what is due. |
| Paused until | date-time or blank | Resumes on its own at that time (e.g. a HIS maintenance window). |
| Reason | text | Shown on both UIs next to the paused state. |
| Apply to dashboards | on / off | Off: the sync keeps pulling into staging, but the KPI app stops changing weeks (e.g. during month-end reporting). Snapshots wait and are applied when it is turned back on. |
| Current week every | 5–240 min (default 30) | How often the current week is re-pulled. |
| Recent weeks | 0–12 (default 4), run at a time of day (default 02:00) | How many closed weeks are re-pulled nightly, and when. |
| Backfill weeks | 0–104 (default 52) | How far back to go. Raising it queues the extra weeks; lowering it doesn't delete data. |
| Backfill window | from–to hours, or "any time" | When the backfill may run. |
| Max parallel hospitals | 1–8 (default 4) | Load on the network and HIS. |

**Hospitals to sync (`sync.HospitalControl`, one row per hospital, added and removed by the group admin):**
- **Add**: pick a HIS project (ProjectId, with its name and SetupId, from `sync.HisProject`) and the KPI hospital it
  feeds (from the KPI app's Hospitals). Each ProjectId and each KPI hospital can be used once only. If the HIS
  project isn't in the list yet, there is a "Refresh hospitals" button. A ProjectId can also be typed in by hand: it
  stays "Not found in STP_Project" until a refresh finds it.
- **New hospitals start Enabled and Paused**, so nothing is pulled until the admin checks the row and presses Resume.
  On Resume its backfill is queued.
- **Change the KPI hospital**: only while the row is Paused, after a confirmation that its synced weeks stay with the
  old hospital.
- **Remove**: deletes the row. Its queued jobs are dropped. Its snapshots and KPI weeks are kept, and the weeks stay
  "Synced" but are no longer refreshed. Adding it back picks up where it left off.

**Per hospital settings (same row):**
| Setting | Values | What it does |
|---|---|---|
| Enabled | on / off | Off: the hospital is left out completely. Its queued jobs are dropped, and its data and weeks are kept. |
| Mode | Running / Paused (+ until, reason) | Pauses just this hospital, e.g. its DB is being migrated. Other hospitals carry on. |
| Sources | Admissions / Approval Desk / Cancellations / SSI, each on/off | E.g. turn SSI off for a hospital whose SSI procedure isn't ready. Weeks still apply, without that source (as an upload without that file does today). |
| Apply to dashboards | on / off | Freeze one hospital's weeks while still pulling. |
| Backfill from | date or blank | Start that hospital later than the global backfill, e.g. when it went live on HIS. |

**Per source (`sync.SourceControl`):** Enabled (for every hospital), and the command timeout (30–600 s).

**Rules:**
- Hospital controls work inside the global ones: global Paused/Stopped overrides any hospital set to Running.
- A paused or disabled hospital shows as grey "Paused by <user>: <reason>, until <time>" in the grid, not as red.
  It doesn't count as failing.
- On resume, nothing is lost: the planner sees which weeks are due and queues them. Rolling weeks come first, then
  the backfill.
- Stopping and cancelling running jobs ask for confirmation, and give the number of jobs that will be cancelled.

**JSON endpoints for the UI:**
- `GET /api/sync/overview`: the summary bar and the grid.
- `GET /api/sync/jobs?status=running|queued|done|failed&hospital=&source=&take=`
- `GET /api/sync/hospitals/{slug}/{source}/weeks`: the drill-down.
- `GET /api/sync/controls`: the effective settings and the recent change log.
- `GET /api/sync/requests?take=`: the recent requests and their results.

Error messages never show connection strings: `SqlException` text is cleaned before it is stored.

### Exception log (sync app page `/errors`): read-only, can be retired later
This is a second page of the sync app, linked from the status page header ("Exceptions: 12 in 24 h"). Like the status
page, it only shows data: it has no actions.

**How errors get in:**
- A small `ILoggerProvider` (`DbErrorLogProvider`) takes every log entry at **Warning and above** from any part of
  the service: the directory, planner, puller, worker, control reader, and unhandled exceptions in endpoints and in
  the BackgroundService.
- It hands them to a bounded channel, and one background writer batches them into `sync.ErrorLog`. Logging never
  waits on the DB. If the DB is down, entries go to the console/file log only, and a dropped-entries count is kept.
- The code just uses the normal `ILogger` with structured fields (`HospitalSlug`, `Source`, `WeekStart`, `JobId`).
  Nothing calls the error log directly.

**`sync.ErrorLog` columns:**
- `Id`, `At`, `Level` (Warning / Error / Critical), `Component` (logger category, e.g. `SourcePuller`).
- Context: `HospitalSlug?`, `Source?`, `WeekStart?`, `JobId?`.
- `ExceptionType`, `Message`, `StackTrace`, `Inner` (the inner exceptions, flattened), `SqlErrorNumber?`.
- `Fingerprint`: a hash of the type + component + message with the numbers and ids taken out, so repeats of the
  same error group together. `MachineName`.

Messages and stack traces are cleaned before they are stored. Connection strings, `Password=`, `User ID=` and
server names from `STP_Project` are masked. Rows are kept for 30 days (`ErrorLog:RetentionDays`) and cleared
nightly.

**The page, top to bottom:**
1. **Filters**: date range (default the last 24 h), level, component, hospital, source, and a text search over the
   message and type.
2. **Grouped view** (the default): one row per fingerprint. It shows the type, a short message, the count, first
   seen, last seen, the hospitals affected, and a small 24 h sparkline. This makes a repeating failure (one hospital
   DB down) one line, not hundreds.
3. **List view**: each entry, newest first, paged 50 at a time.
4. **Detail panel** (click a row): the full message, stack trace and inner exceptions. It also shows the context
   (hospital, source, week), and links to the job on the status page when `JobId` is set. A "Copy" button copies the
   details as text to share with a developer. Copying is only on the client side and doesn't change anything.

**Endpoints (GET):**
- `GET /api/sync/errors?from=&to=&level=&component=&hospital=&source=&q=&page=`
- `GET /api/sync/errors/groups?…`
- `GET /api/sync/errors/{id}`

**Making it easy to retire:** everything for this feature lives in one folder (`ErrorLog/`: the provider, writer,
endpoints and `errors.html`). The service turns it on with one line, `builder.AddDbErrorLog()`. It is also behind
`ErrorLog:Enabled` (default true). Because the rest of the code only uses `ILogger`, retiring it means:
- turning the flag off, or deleting the folder and that one line;
- optionally sending logs to Serilog / Seq / Application Insights instead, with no changes elsewhere;
- dropping the `sync.ErrorLog` table in a migration.

The status page's "Exceptions" link and the KPI app's error count both hide when the table isn't there.

## Part 2: KPI app (`src/KpiWorkbook.Api`) applies the sync (after #22)
> **As built (before #22):** the KPI app still runs on SQLite, so it reads and writes the sync tables through a second
> connection, `ConnectionStrings:Sync` (SQL Server), with the shared `SyncDbContext`. Turn it on with `Sync:Enabled`.
> After #22 both point at the same database. `KpiWeek.Origin`, `SyncHash` and `SyncedAt` are added by `SchemaUpgrade`
> today (an EF migration after #22). There is **no cursor**: each pass compares every (hospital, week)'s snapshot
> hashes (`WeekHash`) with the hash the KPI week was built from (`KpiWeek.SyncHash`) and applies the weeks that differ.
> That also catches up on weeks held back while "apply to dashboards" was off, or while a hospital was frozen.
- **EF migration**: `KpiWeek.Origin` ("upload" | "sync" | "imported"), `SyncHash`, `SyncedAt`. ~~A `KpiEngineSettings`
  row `syncCursor` holds the last `sync.Snapshot.Version` applied.~~ The KPI migrations never touch the `sync` schema.
- `SyncApplier` (BackgroundService, every 1–2 min; off when `Sync:Enabled` is false). It takes `sp_getapplock` so
  only one KPI instance applies at a time.
  1. It finds the (hospital, week)s whose snapshot hashes differ from `KpiWeek.SyncHash` (uploaded weeks left out),
     and loads all the sources of those weeks (at most `Sync:BatchWeeks` per hospital per pass).
  2. It calls the new **`KpiService.UpsertSyncedWeeksAsync(slug, weeks)`**, which:
     - turns each result set into a `KpiSheet`: a header row (the column names) + data rows. For SSI there is no
       header row, as in the file. Then it runs the same parser the upload uses (`ParseAdmissions/Approvals/Cancellations/Ssi`).
       A `KpiFileException` from a parser marks that week "sync data rejected", with the message on the HIS sync
       page. It doesn't stop the other weeks;
     - finds the week by hospital + `WeekStart`. A week with Origin=upload is skipped and shown as "locked". A
       values-only imported week is replaced (as an upload replaces it today). A sync week has its rows replaced
       through the existing `StoreAsync`. A new week gets an automatic title ("Week 07–13 Dec") and
       `WeekStartFixed = true`;
     - runs `RecalculateHospitalAsync` **once per hospital per batch** (it recalculates every week of the hospital,
       and a backfill brings in 52).
  3. Each week is written in its own transaction with its new `SyncHash`, so a failed week is simply retried next pass.
- `CreateAsync`/`ReplaceFileAsync`: set `Origin = upload`. Replacing a file on a synced week is refused with
  "This week comes from HIS. Re-sync it instead".
- The applier records how it is doing in `KpiEngineSettings`: `sync.lastRunAt`, `sync.lastAppliedAt`, `sync.lastApplyError`,
  `sync.pending` and `sync.lastBatch` (weeks created, updated, unchanged, locked, rejected or waiting).
- **Group-admin endpoints** (`RequireAuthorization(Roles.GroupAdmin)`, under `/api/kpi/sync`). These read the `sync`
  schema directly, with no HTTP call to the sync service:
  - `GET /overview`: the worker status (from `sync.WorkerStatus`, with offline worked out from the heartbeat), the
    applier status, the weeks waiting to apply, and a grid row per hospital.
  - `GET /jobs?status=running|queued|failed|done&hospital=&take=` (from `sync.SyncJob`).
  - `GET /hospitals/{slug}/weeks`: the last 52 weeks of one hospital. For each week: the KPI week (Origin, title,
    SyncedAt) next to the 4 sources' sync state.
  - `GET /locked`: uploaded weeks the sync has data for.
  - `POST /requests` `{kind, hospital?, source?, from?, to?}` → inserts a `sync.RunRequest` with RequestedBy = the user.
  - `GET /his-projects?q=`: the HIS project list (from `sync.HisProject`) for the picker.
  - `POST /controls/hospitals` `{projectId, hospital}` (add), `DELETE /controls/hospitals/{projectId}` (remove).
    Both check that the ProjectId and KPI hospital are unique, and that the KPI hospital exists.
  - `GET /controls`, `PUT /controls` (global), `PUT /controls/hospitals/{projectId}`, `PUT /controls/sources/{kind}`,
    `POST /controls/reset`, `GET /controls/log`. Values are checked against the ranges above (400 with a message
    when out of range). Each change and its log entry are written in one transaction.
  - `POST /weeks/{id}/origin` (switch an uploaded week to sync), and `POST /apply-now` (wakes the applier).
- **Web** (`web/src/app/features/`): the weeks list gets a "Synced · 10 min ago" / "Uploaded" badge. Week detail gets
  "Re-sync now" (sync weeks) or "Switch to HIS sync" (uploaded weeks, admin).

### KPI web page: Settings → HIS sync (group admin only)
Route `settings/sync` (`HisSyncPage`, `web/src/app/features/his-sync.ts`), with `groupAdminGuard` and a nav entry
in the shell's Settings section shown only to group admins. Hospital users and editors don't see it. They only see
the Synced/Uploaded badges on their weeks. The page refreshes every 10 s while it is open.

**From top to bottom:**
1. **Pipeline strip**: the 3 stages left to right, each with a status dot.
   - **HIS** (hospitals configured / reachable).
   - **Sync service** (Running / Paused / Offline, last heartbeat, backfill progress bar "412 / 624 weeks", next
     scheduled runs).
   - **KPI app** (snapshots waiting to apply, last applied, last apply error).
   - Under the strip: "Sync exceptions: 12 in the last 24 h", read from `sync.ErrorLog`. When `Sync:UiUrl` is set,
     it links to the sync app's `/errors` page. It is hidden when the exception log is retired.
   It answers "is data flowing, and where is it stuck?" at a glance.
2. **Hospitals table**: one row per configured hospital (ProjectId → KPI hospital). The columns are:
   - each source's weeks synced out of 52, with its colour (same colours as the sync UI);
   - KPI weeks by origin (Synced / Uploaded-locked / Imported);
   - the last change;
   - the hospital's problem, if any ("Not in STP_Project", "DB unreachable, retry 14:20", "3 failed weeks").
   Row actions: Run now, Backfill.
3. **Hospital weeks** (expand a row): the last 52 weeks. Each shows the KPI week title and origin, the 4 sources'
   status icons, and when it was synced. Actions per week: Re-sync, Open week, and "Switch to HIS sync" on uploaded
   weeks.
4. **Now syncing**: the running jobs and the queue size by trigger (backfill, rolling, request), with the next 10
   queued.
5. **Needs attention**:
   - failed jobs (error, attempts, next retry), with Retry / Retry all;
   - locked uploaded weeks the sync has data for, with "Switch to HIS sync";
   - ProjectIds that weren't found.
6. **Recent activity**: the last 20 weeks the KPI app applied (created / updated / skipped-locked), and the last 20
   finished sync jobs.

**Header actions:** Pause ▾ (pause all / pause until… / stop now) or Resume, Run all now, Retry failed, Refresh
hospitals, Apply now, and "Open sync service" (a link to its status UI, from config `Sync:UiUrl`, shown only when
set). Pause, Stop, Run and Retry each ask for confirmation first (with a reason box for Pause and Stop), then show
"Requested, the worker picks it up within a minute" until the worker confirms. A paused or stopped sync shows a
banner across the page: "Sync paused by <user> at <time>: <reason>. Resumes <time>" with a Resume button.

**Per-hospital row actions:** Pause / Resume (with until + reason), Enable / Disable, and Sources on/off — all in a
small menu on the hospital row.

**Settings tab** (a second tab on the same page, "Status | Settings"): a form for every setting in "Sync controls".
It opens with **Hospitals to sync**: a table of ProjectId, HIS name, SetupId, KPI hospital, Enabled, state, and
whether the project was found in `STP_Project` (with when that was last checked). It has **Add hospital** (a
searchable HIS project picker + a KPI hospital dropdown), Remove, and Refresh hospitals. After that come the global
section, one card per hospital, and the per-source settings. Each field has its range and
default, and it shows who changed it last and when. Save writes only the changed fields, with an optional reason.
"Reset to defaults" brings back the values from `appsettings`. Below the form is a **Change log**: the last 100
`sync.ControlLog` entries, which you can filter by hospital.

When the sync isn't set up (`Sync:Enabled` is false, or there is no `sync` schema), the page shows one panel instead:
"HIS sync is not set up", with the config keys to set.

## Part 3: deployment
- `docker-compose.yml` (on top of #22's SQL Server container): add `kpi-sync`, which uses the same
  `ConnectionStrings__Kpi` (sync login) and a `GroupDb__ConnectionString` from an env file that is not in git.
- IIS: a second site/app pool for the sync service, set to *AlwaysRunning* + preload so the BackgroundService doesn't
  idle out. `scripts/publish-iis.sh` also builds `kpi-sync-iis.zip`. `docs/iis.md` gets a section on this.
- SQL logins:
  - HIS: read-only, EXECUTE on the 4 procedures (+ VIEW DEFINITION for discovery).
  - KPI DB: the sync login owns the `sync` schema; the app login can SELECT from `sync.*`, INSERT into
    `sync.RunRequest` and `sync.ControlLog`, UPDATE `sync.Control` and `sync.SourceControl`, and
    INSERT/UPDATE/DELETE `sync.HospitalControl` (the hospital list). It can't touch the snapshots or jobs.

## Procedure output contract (same as the Excel files)
Each procedure takes the week (`@FromDate` = Sunday, `@ToDate` = Saturday, inclusive) and the hospital
(`@ProjectId`/`@SetupId`, if it needs one). It returns what the export for that week holds. The column names below
are the ones the parsers look for today. Anything else the export has should be returned too: it is kept in
`RowJson`.

| Source | Result sets | Must have (as named in the export) | Also read |
|---|---|---|---|
| **Consolidated Admission Requests** | 1 | `AdmissionRequestNo`, `AdmissionRequestDate`, `Clinic Name`, `Admitted From ER` | `PatientName`, `PatientID`, `Admission Requester Doctor`, `CompannyName` (sic; `CompanyName` also works), `Approval Request Date`, `Anaesthesia Clearance Time stamp`, `OR Reservation Start Date&Time`, `OR Room`, `Operation Start Time` |
| **Approval Desk** | 1, or 2 | 1st (sheet "All"): `ApprovalStatus`, `ApprovalType`, `Clinic Name` | `ApprovalNo`, `ApprovalDate`, `PatientId`, `Doctor Name`, `Company Name`, `Last Remark`, `AdmissionRequestNo`. Optional 2nd result set: `AdmissionRequestNo`, `Category` (the rejection reason category, as the report's second sheet) |
| **Same-day cancellations** | 1 | Either layout the upload takes. **OR Data layout, by name**: `DATE`, `FILE NUMBER`, and a column whose name has both CANCEL and REASON (e.g. `Canceled Reason`). Also read: `SURGEON`, `SPECIALITY`, `PROCEDURE CODE`, `Status`, and a reschedule column (any name with RESCH). Names are matched in any case. Or **the form layout, by position**: A date, B patient name, C patient ID, D surgeon, E procedure, (F), G specify reason, H reason, I rescheduled, with the first column named `DATE`. | — |
| **SSI report** | 1 | **By position, not name** (the export has no header row): at least 30 columns in the export's order. A record ID, B surgery date (a date), C patient ID, D AdmissionNo, E OTReservationID, F OR room, G procedure code, H procedure, I specialty, J status (Hold / Deleted), O surgeon, Q anaesthetist, V/W room in, X/Y room out, AA/AB anaesthesia start/end, AC/AD operation start/end (HHMM) | Columns in between are kept in `RowJson` by letter |

Notes:
- **Dates come back as `datetime`**, not text. So the DD/MM vs MM/DD question of the uploads (`KpiDateFormat`) goes
  away for synced weeks. Text dates still work, read day-first.
- Which rows belong to the week is up to the procedure. That is the same rule the export uses today: admission
  request date for admissions, approval date for the Approval Desk, cancellation date, and surgery date for SSI.
- If a procedure differs from the export, fix the procedure (or wrap it in a view/proc that matches). Don't add
  mapping in the sync service: the contract check names what's missing.

## Inputs needed from you (before Part 1 step 2)
For each of the 4 sources: the procedure name and its parameters, and a confirmation that its output matches the
table above (or a sample week's output to check against the Excel file). Also: the exact `STP_Project` column names
(ProjectId, SetupId, name, connection string), and whether the connection string is stored plain
or encrypted. The discovery endpoint can draft this
from a live hospital DB for you to confirm.

## Build order
1. Sync project skeleton, config, `sync` schema + migrations, `HospitalDirectory`, discovery endpoint.
2. `SourcePuller` + sources config (from your procedure details) → manual run for one hospital/week.
3. `SyncPlanner` + `SyncWorker` (backfill, rolling, run requests, retries, limits) + `SyncJob` + status endpoints.
3b. Read-only sync status UI (`wwwroot/index.html`) + its GET endpoints.
3c. Exception log: `ErrorLog/` folder (logger provider, batched writer, `sync.ErrorLog` migration, cleaning,
    retention, `/errors` page and its GET endpoints).
4. *(after #22 is merged)* KPI app: migration, `UpsertSyncedWeeksAsync`, `SyncApplier`, upload lock, admin endpoints.
5. Web: weeks badges, week detail actions, and the group-admin **Settings → HIS sync** page (Status and Settings tabs)
   with its `/api/kpi/sync/*` endpoints. Sync controls: the `sync.Control*` tables, the worker reading them every
   tick, and the endpoints to change them.
6. Docker + IIS packaging, docs.

## Verification
- **Unit tests** (`tests/KpiWorkbook.Tests`; new `tests/KpiWorkbook.Sync.Tests`):
  - week window planning (Sunday–Saturday, 52-week backfill, rolling set);
  - hash unchanged → no new version;
  - the contract check: a missing required column or SSI under 30 columns gives a Failed job with the column named;
  - result sets → `KpiSheet` → existing parsers give the same rows as the `sample-data/` files (header row added;
    none for SSI; a 2nd Approval Desk result set is read as the reasons sheet; typed dates read the same as Excel's);
  - `UpsertSyncedWeeksAsync` creates, replaces, skips locked uploaded weeks, and replaces imported weeks.
- **Parity**: read each `sample-data/week-*` file with `KpiFileReader`. Turn each sheet into a "procedure result
  set" (its header row becomes the column names), then into a snapshot, and apply it. The synced week's stored rows
  and KPIs must equal the uploaded week's, value for value (as in `SampleWeeksTests`). The end-to-end stub
  procedures return these same rows, so they meet the same contract.
- **Against HIS** (once the procedures exist): for one week of one hospital, compare a pull with that week's Excel
  export. Use the discovery endpoint to compare the columns, and the parity check to compare the KPIs.
- **SQL Server run** (Testcontainers, as #22 sets up): migrations for both the KPI and `sync` schemas, then the
  applier picks up the snapshots and the weeks' `SyncHash` follow them.
- **End to end**: the compose SQL Server holds a fake group DB and 2 hospital DBs whose stub procedures return the
  sample rows. Then `docker compose up -d --build`, and check that `/api/sync/status` fills up, the KPI app at
  localhost:5240 shows "Synced" weeks for both hospitals, editing a stub row changes the dashboard within one cycle,
  and an uploaded week stays untouched. The sync UI shows the backfill progress moving, the job running now in
  "In progress", a stopped hospital DB as red with its retry time, and the paused state (set from the KPI app) holding across a restart.
  The sync UI has no buttons or forms, and every non-GET request to the sync service returns 405.
  Exception log:
  - stopping a hospital DB fills `/errors` with one grouped row whose count goes up, with the hospital and source
    filled in;
  - the detail shows the stack trace, with no connection string or password in it;
  - stopping the KPI SQL Server doesn't block the worker (entries go to the console and the dropped count rises);
  - with `ErrorLog:Enabled=false`, the page, the link and the KPI count all disappear.
  Unit tests cover the masking (connection strings and passwords) and the fingerprint grouping.
  Controls, from the KPI Settings tab:
  - pause all → no new jobs start within a minute, and the running one finishes;
  - stop now → the running job shows Cancelled;
  - pause one hospital → only that hospital stops, and its grid cells show grey with the reason;
  - "paused until" resumes on its own;
  - turning SSI off for one hospital → its weeks apply without SSI;
  - "Apply to dashboards" off → snapshots pile up and the weeks don't change, then they apply when it is turned back on;
  - every change shows in the change log;
  - out-of-range values are refused. In the KPI
  app, signed in as group admin, Settings → HIS sync shows the same progress and running jobs. Stopping the sync
  container turns it "Offline" within 2 minutes. "Run now" on a hospital creates a job that shows up as running.
  "Switch to HIS sync" on an uploaded week makes the next apply replace it. A hospital user gets 403 on
  `/api/kpi/sync/*` and sees no nav entry (covered in `AccessTests`). Unit tests cover the control rules: global over hospital,
  paused until, disabled sources, and stop cancelling running jobs.
  Hospitals to sync:
  - a fresh install syncs nothing and says so;
  - after a refresh, the picker lists the `STP_Project` projects, and no connection string ever reaches `sync.HisProject`
    or the KPI API;
  - adding a hospital makes a Paused row, and Resume starts its backfill;
  - the same ProjectId or KPI hospital can't be added twice;
  - removing a hospital stops its jobs and keeps its weeks;
  - a typed ProjectId that isn't in HIS shows "Not found in STP_Project". Rebuild localhost:5240 after each change.


## As built (Dec 2026)
- Projects: `src/KpiWorkbook.SyncData` (shared), `src/KpiWorkbook.Sync` (the service), `tests/KpiWorkbook.Sync.Tests`;
  in the KPI app `HisSync/` (applier, controls, endpoints) and `Kpi/KpiServiceSync.cs`; the web page
  `web/src/app/features/his-sync.ts` (Settings → HIS sync).
- Local test run: `docker compose up -d --build`, then `scripts/his-stub/load.sh` loads a stand-in HIS (group DB with
  `STP_Project` 101–103 and one DB per sample hospital whose `dbo.KPI_*` procedures return the `samples/` weeks).
  Sync status: http://localhost:5260 (exceptions: `/errors`). KPI app: http://localhost:5240 → Settings → HIS sync.
- Parity: `SyncApplyTests` turns every sample week into procedure result sets, through the snapshot codec, and checks
  the synced week's rows, KPIs and data checks equal the uploaded week's.
- A finished pull wakes the worker, so a hospital's next queued pull starts at once (a 52-week backfill of the sample
  hospital takes under a minute) rather than one per tick.
