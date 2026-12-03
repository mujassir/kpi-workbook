using System.Globalization;
using System.Security.Claims;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Kpi;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace KpiWorkbook.Api.Api;

public static class Endpoints
{
    public sealed record LoginBody(string UserName, string Password);
    public sealed record SetupBody(Dictionary<string, string> Passwords);
    public sealed record WeekUpdate(string? Title, int? ElectiveCasesPerformed, string? WeekStart, bool WeekAutomatic);
    public sealed record SettingsUpdate(List<string>? Clinics, List<KpiTargetDto>? Targets, List<KpiSurgeonDto>? Surgeons, List<KpiRuleDto>? RejectionRules);
    public sealed record Me(string UserName, string DisplayName, string Role);

    public const long MaxUpload = 100_000_000;

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // ── Sign-in ──
        var auth = api.MapGroup("/auth");
        auth.MapGet("/status", async (HttpContext http, UserService users, CancellationToken ct) => new
        {
            SetupNeeded = (await users.MissingPasswordsAsync(ct)).Count > 0,
            Missing = await users.MissingPasswordsAsync(ct),
            MinPasswordLength = users.MinLength,
            User = http.User.Identity?.IsAuthenticated == true ? MeOf(http.User) : null,
        });
        auth.MapPost("/setup", async (SetupBody body, UserService users, CancellationToken ct) =>
        {
            await users.SetupAsync(body.Passwords ?? [], ct);
            return Results.NoContent();
        });
        auth.MapPost("/login", async (LoginBody body, HttpContext http, UserService users, CancellationToken ct) =>
        {
            var u = await users.SignInAsync(body.UserName, body.Password, ct);
            var id = new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
                new Claim(ClaimTypes.Name, u.UserName), new Claim("display", u.DisplayName), new Claim(ClaimTypes.Role, u.Role),
                new Claim("stamp", UserService.Stamp(u)),
                new Claim("issued", DateTime.UtcNow.ToString("O")),
            ], CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id));
            return new Me(u.UserName, u.DisplayName, u.Role);
        });
        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });
        auth.MapGet("/me", (ClaimsPrincipal user) => MeOf(user)).RequireAuthorization();

        // ── Users (admin) ──
        var users = api.MapGroup("/users").RequireAuthorization(Roles.Admin);
        users.MapGet("", (UserService s, CancellationToken ct) => s.ListAsync(ct));
        users.MapPost("", (UserEdit body, UserService s, CancellationToken ct) => s.AddAsync(body, ct));
        users.MapPut("/{id:guid}", (Guid id, UserEdit body, ClaimsPrincipal me, UserService s, CancellationToken ct) => s.UpdateAsync(id, MeId(me), body, ct));
        users.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal me, UserService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, MeId(me), ct);
            return Results.NoContent();
        });

        // ── Weeks ──
        var kpi = api.MapGroup("/kpi").RequireAuthorization();
        kpi.MapGet("/weeks", (KpiService s, CancellationToken ct) => s.ListAsync(ct));
        kpi.MapPost("/weeks", async (HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var files = new List<KpiUpload>();
            try
            {
                foreach (var kind in KpiService.Kinds)
                    if (form.Files.GetFile(kind) is { Length: > 0 } f) files.Add(new KpiUpload(kind, f.FileName, f.OpenReadStream()));
                int? elective = string.IsNullOrWhiteSpace(form["electiveCasesPerformed"]) ? null
                    : int.TryParse(form["electiveCasesPerformed"], out var n) ? n : throw AppError.Invalid("Elective cases performed must be a whole number.");
                var result = await s.CreateAsync(user.Identity!.Name!, form["title"].ToString(), ParseDate(form["weekStart"]), elective, files, ct);
                return Results.Json(result, KpiService.Json);
            }
            finally { foreach (var f in files) await f.Content.DisposeAsync(); }
        });
        kpi.MapPost("/weeks/inspect", async (HttpRequest req, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var files = new List<(string, Stream)>();
            try
            {
                foreach (var f in form.Files.Where(f => f.Length > 0)) files.Add((f.FileName, f.OpenReadStream()));
                return Results.Json(await s.InspectAsync(files, ct), KpiService.Json);
            }
            finally { foreach (var (_, st) in files) await st.DisposeAsync(); }
        });
        kpi.MapGet("/weeks/{id:guid}", async (Guid id, KpiService s, CancellationToken ct) =>
            Results.Content(await s.ResultJsonAsync(id, ct), "application/json"));
        kpi.MapPatch("/weeks/{id:guid}", (Guid id, WeekUpdate body, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
            s.UpdateAsync(user.Identity!.Name!, id, body.Title, body.ElectiveCasesPerformed, ParseDate(body.WeekStart), body.WeekAutomatic, ct));
        kpi.MapPost("/weeks/{id:guid}/files/{kind}", async (Guid id, string kind, HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose a file to upload.");
            await using var stream = file.OpenReadStream();
            return await s.ReplaceFileAsync(user.Identity!.Name!, id, new KpiUpload(kind, file.FileName, stream), ct);
        });
        kpi.MapGet("/weeks/{id:guid}/files/{kind}", async (Guid id, string kind, KpiService s, CancellationToken ct) =>
        {
            var (path, name) = await s.FileAsync(id, kind, ct);
            return Results.File(path, "application/octet-stream", name);
        });
        kpi.MapGet("/weeks/{id:guid}/export", async (Guid id, KpiService s, CancellationToken ct) =>
        {
            var (content, name) = await s.ExportAsync(id, ct);
            return Results.File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        });
        kpi.MapDelete("/weeks/{id:guid}", async (Guid id, KpiService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        }).RequireAuthorization(Roles.Admin);
        kpi.MapGet("/trends", (KpiService s, CancellationToken ct) => s.TrendsAsync(ct));

        // ── Settings: everyone signed in may read them (the dashboards show targets); only admin changes them ──
        kpi.MapGet("/settings", (KpiService s, CancellationToken ct) => s.SettingsAsync(ct));
        kpi.MapPut("/settings", (SettingsUpdate body, KpiService s, CancellationToken ct) =>
            s.SaveSettingsAsync(body.Clinics, body.Targets, body.Surgeons, body.RejectionRules, ct)).RequireAuthorization(Roles.Admin);
        kpi.MapPost("/settings/import/preview", async (HttpRequest req, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose the WDS workbook to import.");
            await using var stream = file.OpenReadStream();
            return await s.PreviewImportAsync(file.FileName, stream, ct);
        }).RequireAuthorization(Roles.Admin);
    }

    private static async Task<IFormCollection> ReadFormAsync(HttpRequest req, CancellationToken ct)
    {
        if (!req.HasFormContentType) throw AppError.Invalid("Send the files as a form upload.");
        return await req.ReadFormAsync(ct);
    }

    private static Guid MeId(ClaimsPrincipal u) => Guid.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private static Me MeOf(ClaimsPrincipal u) =>
        new(u.Identity!.Name!, u.FindFirstValue("display") ?? "", u.FindFirstValue(ClaimTypes.Role) ?? "");

    private static DateTime? ParseDate(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null
        : DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw AppError.Invalid("Week start must be a date (yyyy-mm-dd).");
}
