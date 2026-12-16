using System.Text;
using KpiWorkbook.Sync;
using KpiWorkbook.Sync.ErrorLog;
using KpiWorkbook.SyncData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// The HIS sync service. It pulls each hospital's four report procedures into the sync schema of the KPI SQL Server
// database, and shows what it is doing on read-only pages. It never calls the KPI app, and the KPI app never calls it:
// the sync tables are the whole interface. Every action and setting is made in the KPI app (Settings → HIS sync).

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<SyncOptions>(builder.Configuration);
var kpiDb = builder.Configuration.GetConnectionString("Kpi");
if (string.IsNullOrWhiteSpace(kpiDb)) throw new InvalidOperationException("Set ConnectionStrings:Kpi: the KPI SQL Server database that holds the sync schema.");
builder.Services.AddDbContextFactory<SyncDbContext>(o => SyncDbContext.Configure(o, kpiDb));
builder.Services.AddSingleton<HospitalDirectory>();
builder.Services.AddSingleton<SourcePuller>();
builder.Services.AddSingleton<SyncWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SyncWorker>());
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
builder.AddDbErrorLog();

var app = builder.Build();

// The sync schema, and the settings' first values from appsettings.
await using (var db = await app.Services.GetRequiredService<IDbContextFactory<SyncDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
    var o = app.Services.GetRequiredService<IOptions<SyncOptions>>().Value;
    var defaults = o.Defaults.ToControl();
    var row0 = await db.Controls.FirstOrDefaultAsync(c => c.Id == 0);
    if (row0 is null) db.Controls.Add(row0 = new SyncControl { Id = 0 });
    (row0.CurrentWeekMinutes, row0.RecentWeeks, row0.RecentWeeksAtMinute, row0.BackfillWeeks, row0.BackfillFromHour, row0.BackfillToHour, row0.MaxParallelHospitals) =
        (defaults.CurrentWeekMinutes, defaults.RecentWeeks, defaults.RecentWeeksAtMinute, defaults.BackfillWeeks, defaults.BackfillFromHour, defaults.BackfillToHour, defaults.MaxParallelHospitals);
    if (!await db.Controls.AnyAsync(c => c.Id == 1))
    {
        defaults.Id = 1;
        defaults.UpdatedBy = "sync (first start)";
        defaults.UpdatedAt = DateTime.UtcNow;
        db.Controls.Add(defaults);
    }
    foreach (var kind in SyncSources.All)
    {
        var timeout = Math.Clamp(o.Sources.GetValueOrDefault(kind)?.CommandTimeoutSec ?? 120, SyncLimits.CommandTimeoutSec.Min, SyncLimits.CommandTimeoutSec.Max);
        var s = await db.SourceControls.FirstOrDefaultAsync(x => x.Kind == kind);
        if (s is null) db.SourceControls.Add(s = new SyncSourceControl { Kind = kind, Enabled = true, CommandTimeoutSec = timeout });
        s.DefaultCommandTimeoutSec = timeout;
    }
    await db.SaveChangesAsync();
}

// Optional password for the status pages (HTTP Basic, any user name). Without it, rely on the network or IIS Windows auth.
var password = app.Configuration["Ui:Password"];
if (!string.IsNullOrEmpty(password))
    app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/health")) { await next(); return; }
        var header = ctx.Request.Headers.Authorization.ToString();
        var ok = false;
        if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var pair = Encoding.UTF8.GetString(Convert.FromBase64String(header[6..].Trim()));
                var given = pair[(pair.IndexOf(':') + 1)..];
                ok = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(password));
            }
            catch (FormatException) { }
        }
        if (!ok)
        {
            ctx.Response.StatusCode = 401;
            ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"HIS sync\"";
            return;
        }
        await next();
    });

// Read-only: nothing here changes anything. Actions and settings are in the KPI app.
app.Use(async (ctx, next) =>
{
    if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method))
    {
        ctx.Response.StatusCode = 405;
        ctx.Response.Headers.Allow = "GET, HEAD";
        await ctx.Response.WriteAsJsonAsync(new { error = "The sync service is read-only. Make changes in the KPI app: Settings → HIS sync." });
        return;
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", async (SyncDbContext db, CancellationToken ct) =>
{
    try
    {
        var s = await db.WorkerStatus.AsNoTracking().FirstOrDefaultAsync(w => w.Id == 1, ct);
        var alive = s is not null && DateTime.UtcNow - s.LastTickAt < SyncReads.OfflineAfter;
        return Results.Json(new { status = alive ? "ok" : "starting", database = "ok", lastTickAt = s?.LastTickAt, state = s?.State }, statusCode: alive || s is null ? 200 : 503);
    }
    catch (Exception)
    {
        return Results.Json(new { status = "error", database = "unreachable" }, statusCode: 503);
    }
});

var api = app.MapGroup("/api/sync");
Task<SyncOverview> Overview(SyncDbContext db, CancellationToken ct) => SyncReads.OverviewAsync(db, DateTime.UtcNow, null, ct);
api.MapGet("/overview", async (SyncDbContext db, CancellationToken ct) => Results.Json(await Overview(db, ct), SyncReads.Json));
api.MapGet("/status", async (SyncDbContext db, CancellationToken ct) => Results.Json(await Overview(db, ct), SyncReads.Json));
api.MapGet("/jobs", async (string? status, string? hospital, string? source, int? take, int? skip, SyncDbContext db, CancellationToken ct) =>
    Results.Json(await SyncReads.JobsAsync(db, status, hospital, source, take ?? 50, skip ?? 0, ct), SyncReads.Json));
api.MapGet("/hospitals/{slug}/weeks", async (string slug, string? source, int? weeks, SyncDbContext db, CancellationToken ct) =>
    Results.Json(await SyncReads.WeeksAsync(db, slug, source, weeks ?? 52, DateTime.UtcNow, ct), SyncReads.Json));
api.MapGet("/controls", async (SyncDbContext db, CancellationToken ct) => Results.Json(new
{
    control = await db.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct),
    defaults = await db.Controls.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 0, ct),
    hospitals = await db.HospitalControls.AsNoTracking().OrderBy(h => h.HospitalSlug).ToListAsync(ct),
    sources = await db.SourceControls.AsNoTracking().ToListAsync(ct),
    log = await SyncReads.ControlLogAsync(db, null, 20, ct),
}, SyncReads.Json));
api.MapGet("/failing", async (string? hospital, int? take, SyncDbContext db, CancellationToken ct) =>
    Results.Json(await SyncReads.FailingAsync(db, hospital, take ?? 100, ct), SyncReads.Json));
api.MapGet("/requests", async (int? take, SyncDbContext db, CancellationToken ct) => Results.Json(await SyncReads.RequestsAsync(db, take ?? 20, ct), SyncReads.Json));

// The hospital database's procedures (metadata only), to find and check each report's procedure.
app.MapGet("/api/discover/{slug}", async (string slug, string? filter, SyncDbContext db, HospitalDirectory dir, SourcePuller puller, CancellationToken ct) =>
{
    var h = await db.HospitalControls.AsNoTracking().FirstOrDefaultAsync(x => x.HospitalSlug == slug, ct);
    if (h is null) return Results.NotFound(new { error = $"\"{slug}\" is not in the hospitals to sync." });
    var his = dir.Get(h.ProjectId);
    if (his is null) return Results.NotFound(new { error = $"No connection for ProjectId {h.ProjectId}: it is turned off or not found in STP_Project." });
    try { return Results.Json(await puller.DiscoverAsync(slug, his, filter, ct), SyncReads.Json); }
    catch (Exception e) when (e is not OperationCanceledException)
    {
        return Results.Json(new { error = SyncSecrets.Mask(e.Message, dir.Secrets) }, statusCode: 502);
    }
});

app.MapErrorLog();
app.Run();

public partial class Program;
