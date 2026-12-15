using System.Security.Claims;
using System.Text;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Api;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // the .xls exports use Windows code pages

var builder = WebApplication.CreateBuilder(args);

// Everything the app keeps lives in one folder: kpi.db and uploads/. Set "DataFolder" to move it.
var dataRoot = Path.GetFullPath(builder.Configuration["DataFolder"] ?? Path.Combine(builder.Environment.ContentRootPath, "data"));
Directory.CreateDirectory(dataRoot);
builder.Services.AddSingleton(new DataPaths(dataRoot));
// The keys that sign the sign-in cookie live with the data, so a restart (or a new container) keeps people signed in.
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataRoot, "keys"))).SetApplicationName("KpiWorkbook");
builder.Services.AddDbContext<KpiDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dataRoot, "kpi.db")}"));
builder.Services.AddScoped<KpiService>();
builder.Services.AddScoped<KpiFormulaService>();
builder.Services.AddScoped<KpiDashboards>();
builder.Services.AddScoped<KpiTrendsLayout>();
builder.Services.AddScoped<UserService>();
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = Endpoints.MaxUpload);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = Endpoints.MaxUpload);
builder.Services.Configure<Microsoft.AspNetCore.Builder.IISServerOptions>(o => o.MaxRequestBodySize = Endpoints.MaxUpload); // IIS in-process ignores the Kestrel limit
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

// Sign-in: a cookie that ends after 60 idle minutes, 8 hours after sign-in, or when the user is changed or deleted.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "kpi.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(60);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = async ctx =>
    {
        var issued = DateTime.TryParse(ctx.Principal?.FindFirstValue("issued"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.MinValue;
        var id = Guid.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
        var db = ctx.HttpContext.RequestServices.GetRequiredService<KpiDbContext>();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        // A "sign in as" session also needs the group admin behind it to be unchanged.
        var actorOk = !Guid.TryParse(ctx.Principal?.FindFirstValue(Endpoints.ActorClaim), out var actorId)
            || (Endpoints.ActorWithinLimit(ctx.Principal!, DateTime.UtcNow)
                && Endpoints.ActorStillValid(await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actorId), ctx.Principal!));
        if (DateTime.UtcNow - issued > TimeSpan.FromHours(8) || user is null || UserService.Stamp(user) != ctx.Principal?.FindFirstValue("stamp") || !actorOk)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Roles.GroupAdmin, p => p.RequireRole(Roles.Admin).RequireAssertion(c => string.IsNullOrEmpty(c.User.FindFirstValue(Roles.HospitalClaim))));

var app = builder.Build();

// First start: create the database, the admin user (no password) and the default settings.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KpiDbContext>();
    await db.Database.EnsureCreatedAsync();
    await SchemaUpgrade.RunAsync(db);
    var users = scope.ServiceProvider.GetRequiredService<UserService>();
    await users.SeedAsync(default);
    var kpiService = scope.ServiceProvider.GetRequiredService<KpiService>();
    await kpiService.SeedAsync(default);
    await KpiFormulaSeed.RunAsync(db); // the KPI formulas held in the database (Settings → KPI formulas)
    await KpiDashboards.SeedPagesAsync(db, default); // the custom dashboards, once: copies of the app's own pages
    await kpiService.RecalculateOutdatedAsync(default); // weeks calculated by an earlier version
    if (args.Contains("--reset-admin"))
    {
        var name = await users.ResetAdminAsync(default);
        Console.WriteLine($"The password of {name} was cleared. Start the app and open it in a browser to set a new one.");
        return;
    }
}

// Errors the user can act on come back as { error: { code, message } }, with their status.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (AppError e) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = e.Status;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = e.Code, message = e.Message, weekId = e.WeekId } });
    }
    catch (BadHttpRequestException e) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = e.StatusCode;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "INVALID", message = e.StatusCode == 413 ? "The file is too large (100 MB at most)." : "The request could not be read." } });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
// A "sign in as" session only looks: nothing is changed under another user's name. Signing out still works.
app.Use(async (ctx, next) =>
{
    if (ctx.User.HasClaim(c => c.Type == Endpoints.ActorClaim) && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && !ctx.Request.Path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase))
        throw AppError.Forbidden("You are signed in as another user to look only: sign out, then sign in as yourself to make changes.");
    await next();
});
app.MapApi();
app.MapFallback("/api/{**rest}", () => Results.NotFound(new { error = new { code = "NOT_FOUND", message = "No such API route." } }));
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
