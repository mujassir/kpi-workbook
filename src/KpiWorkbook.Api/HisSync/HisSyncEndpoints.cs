using System.Security.Claims;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using KpiWorkbook.SyncData;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.HisSync;

/// <summary>
/// Settings → HIS sync, for group admins: the sync's status (read from the sync schema) and every action and setting
/// (written to it). There are no calls to the sync service: it picks the changes up from the database.
/// </summary>
public static class HisSyncEndpoints
{
    public static void AddHisSync(this WebApplicationBuilder builder)
    {
        var config = new HisSyncConfig(builder.Configuration);
        builder.Services.AddSingleton(config);
        if (!config.On) return;
        builder.Services.AddDbContext<SyncDbContext>(o => SyncDbContext.Configure(o, config.ConnectionString!));
        builder.Services.AddScoped<HisSyncControls>();
        builder.Services.AddSingleton<HisSyncApplier>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<HisSyncApplier>());
    }

    private static string Who(ClaimsPrincipal u) => u.Identity?.Name ?? "?";

    private static HisSyncControls Controls(IServiceProvider sp) => Ready(sp).GetRequiredService<HisSyncControls>();

    private static IServiceProvider Ready(IServiceProvider sp) =>
        sp.GetRequiredService<HisSyncConfig>().On ? sp : throw new AppError(409, "HIS sync is not set up: set Sync:Enabled and ConnectionStrings:Sync.");

    public static void MapHisSync(this RouteGroupBuilder kpi)
    {
        var g = kpi.MapGroup("/sync").RequireAuthorization(Roles.GroupAdmin)
            // Not there at all unless Sync:ShowPage is on (development only).
            .AddEndpointFilter(async (ctx, next) =>
                ctx.HttpContext.RequestServices.GetRequiredService<HisSyncConfig>().ShowPage ? await next(ctx) : Results.NotFound());

        g.MapGet("/overview", async (HttpContext ctx, HisSyncConfig config, KpiDbContext db, CancellationToken ct) =>
        {
            var hospitals = await db.Hospitals.AsNoTracking().OrderBy(h => h.SortOrder).Select(h => new { h.Id, h.Slug, h.Name }).ToListAsync(ct);
            if (!config.On)
                return Results.Json(new { configured = false, enabled = config.Enabled, hasConnection = config.ConnectionString is not null, kpiHospitals = hospitals }, SyncReads.Json);
            var sync = ctx.RequestServices.GetRequiredService<SyncDbContext>();
            SyncOverview? overview = null;
            string? error = null;
            try { overview = await SyncReads.OverviewAsync(sync, DateTime.UtcNow, slug => hospitals.FirstOrDefault(h => h.Slug == slug)?.Name, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { error = "Could not read the sync schema: " + SyncSecrets.Mask(e.Message); }
            var apply = await HisSyncApplier.StatusAsync(db, ct);
            var origins = (await db.KpiWeeks.AsNoTracking().GroupBy(w => new { w.HospitalId, w.Origin }).Select(x => new { x.Key.HospitalId, x.Key.Origin, N = x.Count() }).ToListAsync(ct))
                .GroupBy(x => hospitals.FirstOrDefault(h => h.Id == x.HospitalId)?.Slug ?? "?")
                .ToDictionary(x => x.Key, x => x.ToDictionary(y => y.Origin, y => y.N));
            return Results.Json(new { configured = true, uiUrl = config.UiUrl, error, overview, apply, weeksByOrigin = origins, kpiHospitals = hospitals }, SyncReads.Json);
        });

        g.MapGet("/jobs", async (string? status, string? hospital, string? source, int? take, int? skip, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await SyncReads.JobsAsync(Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>(), status, hospital, source, take ?? 20, skip ?? 0, ct), SyncReads.Json));

        g.MapGet("/failing", async (string? hospital, int? take, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await SyncReads.FailingAsync(Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>(), hospital, take ?? 50, ct), SyncReads.Json));

        g.MapGet("/requests", async (int? take, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await SyncReads.RequestsAsync(Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>(), take ?? 20, ct), SyncReads.Json));

        // A hospital's last weeks: each KPI week (title, origin) beside the four reports' sync state.
        g.MapGet("/hospitals/{slug}/weeks", async (string slug, int? weeks, HttpContext ctx, KpiDbContext db, CancellationToken ct) =>
        {
            var sync = Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>();
            var rows = await SyncReads.WeeksAsync(sync, slug, null, weeks ?? 52, DateTime.UtcNow, ct);
            var h = await db.Hospitals.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug, ct);
            var kpiWeeks = h is null ? [] : await db.KpiWeeks.AsNoTracking().Where(w => w.HospitalId == h.Id)
                .Select(w => new { w.Id, w.Title, w.WeekStart, w.Origin, w.Imported, w.SyncedAt }).ToListAsync(ct);
            return Results.Json(rows.Select(r => new
            {
                r.WeekStart, r.Title, r.Sources,
                week = kpiWeeks.Where(w => w.WeekStart.Date == r.WeekStart.Date).OrderBy(w => w.Imported).FirstOrDefault(),
            }), SyncReads.Json);
        });

        // Uploaded weeks the sync has data for: locked until a group admin switches them to sync.
        g.MapGet("/locked", async (HttpContext ctx, KpiDbContext db, CancellationToken ct) =>
        {
            var sync = Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>();
            var snaps = (await sync.Snapshots.AsNoTracking().Where(s => s.Source == SyncSources.Admissions).Select(s => new { s.HospitalSlug, s.WeekStart }).ToListAsync(ct))
                .Select(s => (s.HospitalSlug.ToLowerInvariant(), s.WeekStart.Date)).ToHashSet();
            var weeks = await db.KpiWeeks.AsNoTracking().Where(w => w.Origin == KpiOrigins.Upload && !w.Imported)
                .Join(db.Hospitals, w => w.HospitalId, h => h.Id, (w, h) => new { w.Id, w.Title, w.WeekStart, w.CreatedBy, w.UpdatedAt, Hospital = h.Slug, HospitalName = h.Name })
                .ToListAsync(ct);
            return Results.Json(weeks.Where(w => snaps.Contains((w.Hospital.ToLowerInvariant(), w.WeekStart.Date))).OrderByDescending(w => w.WeekStart), SyncReads.Json);
        });

        g.MapGet("/his-projects", async (string? q, HttpContext ctx, CancellationToken ct) =>
        {
            var sync = Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>();
            var used = await sync.HospitalControls.AsNoTracking().ToDictionaryAsync(h => h.ProjectId, h => h.HospitalSlug, ct);
            var query = sync.HisProjects.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(p => p.ProjectId.Contains(q) || (p.Name != null && p.Name.Contains(q)) || (p.SetupId != null && p.SetupId.Contains(q)));
            var list = await query.OrderBy(p => p.Name).ThenBy(p => p.ProjectId).Take(500).ToListAsync(ct);
            var lastRefresh = await sync.WorkerStatus.AsNoTracking().Where(w => w.Id == 1).Select(w => w.LastDirectoryRefreshAt).FirstOrDefaultAsync(ct);
            return Results.Json(new
            {
                lastRefresh,
                projects = list.Select(p => new { p.ProjectId, p.SetupId, p.Name, p.SeenAt, current = lastRefresh is null || p.SeenAt >= lastRefresh.Value.AddMinutes(-1), usedBy = used.GetValueOrDefault(p.ProjectId) }),
            }, SyncReads.Json);
        });

        g.MapGet("/controls", async (string? scope, int? take, HttpContext ctx, CancellationToken ct) =>
        {
            var sync = Ready(ctx.RequestServices).GetRequiredService<SyncDbContext>();
            return Results.Json(new
            {
                control = await sync.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct),
                defaults = await sync.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 0, ct),
                hospitals = await sync.HospitalControls.AsNoTracking().OrderBy(h => h.HospitalSlug).ToListAsync(ct),
                sources = (await sync.SourceControls.AsNoTracking().ToListAsync(ct)).OrderBy(s => Array.IndexOf(SyncSources.All, s.Kind)),
                limits = new
                {
                    SyncLimits.CurrentWeekMinutes, SyncLimits.RecentWeeks, SyncLimits.BackfillWeeks, SyncLimits.Hour, SyncLimits.MaxParallelHospitals, SyncLimits.CommandTimeoutSec,
                },
                log = await SyncReads.ControlLogAsync(sync, string.IsNullOrWhiteSpace(scope) ? null : scope, take ?? 100, ct),
            }, SyncReads.Json);
        });
        g.MapPut("/controls", async (SyncControlEdit e, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).UpdateAsync(Who(user), e, ct), SyncReads.Json));
        g.MapPost("/controls/reset", async (ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).ResetAsync(Who(user), ct), SyncReads.Json));
        g.MapPost("/controls/hospitals", async (SyncHospitalAdd a, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).AddHospitalAsync(Who(user), a, ct), SyncReads.Json));
        g.MapPut("/controls/hospitals/{projectId}", async (string projectId, SyncHospitalEdit e, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).UpdateHospitalAsync(Who(user), projectId, e, ct), SyncReads.Json));
        g.MapDelete("/controls/hospitals/{projectId}", async (string projectId, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
        {
            await Controls(ctx.RequestServices).RemoveHospitalAsync(Who(user), projectId, ct);
            return Results.NoContent();
        });
        g.MapPut("/controls/sources/{kind}", async (string kind, SyncSourceEdit e, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).UpdateSourceAsync(Who(user), kind, e, ct), SyncReads.Json));

        g.MapPost("/requests", async (SyncRequestAdd a, ClaimsPrincipal user, HttpContext ctx, CancellationToken ct) =>
            Results.Json(await Controls(ctx.RequestServices).RequestAsync(Who(user), a, ct), SyncReads.Json));

        g.MapPost("/weeks/{id:guid}/origin", async (Guid id, ClaimsPrincipal user, HttpContext ctx, KpiService s, CancellationToken ct) =>
        {
            var summary = await s.SwitchToSyncAsync(Who(user), id, ct);
            if (ctx.RequestServices.GetRequiredService<HisSyncConfig>().On) ctx.RequestServices.GetRequiredService<HisSyncApplier>().Wake();
            return Results.Json(summary, KpiService.Json);
        });

        g.MapPost("/apply-now", (HttpContext ctx) =>
        {
            Ready(ctx.RequestServices).GetRequiredService<HisSyncApplier>().Wake();
            return Results.Json(new { ok = true });
        });
    }
}
