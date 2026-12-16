using System.Globalization;
using System.Security.Claims;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.HisSync;
using KpiWorkbook.Api.Kpi;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Api;

public static class Endpoints
{
    public sealed record LoginBody(string UserName, string Password);
    public sealed record SetupBody(Dictionary<string, string> Passwords);
    public sealed record WeekUpdate(string? Title, int? ElectiveCasesPerformed, bool ElectiveSet, string? WeekStart, bool WeekAutomatic, KpiWeekEntries? Entries);
    public sealed record SettingsUpdate(string? Hospital, List<string>? ClinicsA, List<string>? ClinicsB, List<string>? Clinics,
        List<KpiTargetDto>? Targets, List<KpiSurgeonDto>? Surgeons, List<KpiRuleDto>? RejectionRules,
        List<string>? RejectionCategories = null, List<KpiCategoryDto>? CancellationCategories = null, List<KpiRuleDto>? CancellationRules = null);
    /// <summary>Which settings to delete (Hospitals page): each true one is cleared for the whole group.</summary>
    public sealed record SettingsClear(bool Clinics, bool Targets, bool RejectionRules, bool Surgeons, bool CancellationRules = false);
    public sealed record HospitalUpdate(string? Name, double? CapacityHours);
    /// <summary>The signed-in user. Hospital: their hospital's slug; null = the group.</summary>
    /// <param name="SignedInBy">Set while a group admin is signed in as this user ("sign in as"): the admin's display name.</param>
    public sealed record Me(string UserName, string DisplayName, string Role, string? Hospital, string? SignedInBy = null);

    public const long MaxUpload = 100_000_000;

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // ── Sign-in ──
        var auth = api.MapGroup("/auth");
        auth.MapGet("/status", async (HttpContext http, UserService users, KpiWorkbook.Api.HisSync.HisSyncConfig sync, CancellationToken ct) => new
        {
            SyncPage = sync.ShowPage,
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
            var hospital = await users.HospitalSlugAsync(u, ct);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, PrincipalOf(u, hospital, DateTime.UtcNow));
            return new Me(u.UserName, u.DisplayName, u.Role, hospital);
        });

        // Sign in as: a group admin sees the app as another user does (their role, hospital and rights), to look only: the
        // session changes nothing (Program.cs). There is no way back to the admin's own session: it is replaced, and the admin
        // signs in again. The session keeps who began it (claims "actor…"), checked on every request; it ends on sign out, 30
        // minutes after it began, or when the admin's account changes. Not as another group admin, nor from inside another one.
        auth.MapPost("/sign-in-as/{id:guid}", async (Guid id, HttpContext http, KpiWorkbook.Api.Data.KpiDbContext db, UserService users,
            ILoggerFactory log, CancellationToken ct) =>
        {
            if (http.User.HasClaim(c => c.Type == ActorClaim)) throw AppError.Forbidden("Sign out first, then sign in as yourself.");
            var me = MeId(http.User);
            if (id == me) throw AppError.Invalid("You are already signed in as yourself.");
            var actor = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == me, ct) ?? throw AppError.Forbidden("Sign in again.");
            var target = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw AppError.NotFound("The user");
            if (target.Role == Roles.Admin && target.HospitalId is null) throw AppError.Forbidden("You cannot sign in as another group admin.");
            var hospital = await users.HospitalSlugAsync(target, ct);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, PrincipalOf(target, hospital, IssuedOf(http.User), actor));
            log.CreateLogger("Auth").LogWarning("{Admin} signed in as {User}", actor.UserName, target.UserName);
            return new Me(target.UserName, target.DisplayName, target.Role, hospital, ActorName(actor));
        }).RequireAuthorization(Roles.GroupAdmin);
        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });
        auth.MapGet("/me", (ClaimsPrincipal user) => MeOf(user)).RequireAuthorization();

        // ── Users (group admin) ──
        var users = api.MapGroup("/users").RequireAuthorization(Roles.GroupAdmin);
        users.MapGet("", (UserService s, CancellationToken ct) => s.ListAsync(ct));
        users.MapPost("", (UserEdit body, UserService s, CancellationToken ct) => s.AddAsync(body, ct));
        users.MapPut("/{id:guid}", (Guid id, UserEdit body, ClaimsPrincipal me, UserService s, CancellationToken ct) => s.UpdateAsync(id, MeId(me), body, ct));
        users.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal me, UserService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, MeId(me), ct);
            return Results.NoContent();
        });

        // ── Hospitals: a group user reads every one, a hospital user their own. The group admin changes any; a hospital admin
        //    their own OR capacity (not its name). ──
        api.MapGet("/hospitals", async (ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var a = Access.Of(user);
            return (await s.HospitalsAsync(ct)).Where(h => a.IsGroup || h.Slug == a.Hospital).ToArray();
        }).RequireAuthorization();
        api.MapPut("/hospitals/{slug}", (string slug, HospitalUpdate body, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var a = Access.Of(user);
            a.CheckHospitalSettings(slug);
            return s.SaveHospitalAsync(slug, a.IsGroupAdmin ? body.Name : null, body.CapacityHours, ct);
        }).RequireAuthorization();

        // Every week of a hospital, with its patient rows and uploaded files: the group admin only (a hospital admin deletes
        // weeks one at a time).
        api.MapDelete("/hospitals/{slug}/weeks", async (string slug, KpiService s, CancellationToken ct) =>
            Results.Json(new { deleted = await s.DeleteHospitalWeeksAsync(slug, ct) })).RequireAuthorization(Roles.GroupAdmin);

        // ── Weeks ──
        var kpi = api.MapGroup("/kpi").RequireAuthorization();
        kpi.MapHisSync(); // Settings → HIS sync (group admins)
        kpi.MapGet("/weeks", (string? hospital, ClaimsPrincipal user, KpiService s, CancellationToken ct) => s.ListAsync(Access.Of(user).Read(hospital), ct));
        kpi.MapPost("/weeks", async (HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var files = new List<KpiUpload>();
            try
            {
                foreach (var kind in KpiService.Kinds)
                    if (form.Files.GetFile(kind) is { Length: > 0 } f)
                        files.Add(new KpiUpload(kind, f.FileName, f.OpenReadStream(), kind == KpiService.Cancellations ? form["cancellationDateFormat"].ToString() : null));
                int? elective = string.IsNullOrWhiteSpace(form["electiveCasesPerformed"]) ? null
                    : int.TryParse(form["electiveCasesPerformed"], out var n) ? n : throw AppError.Invalid("Elective cases performed must be a whole number.");
                var hospital = Access.Of(user).AddWeek(form["hospital"].ToString());
                var result = await s.CreateAsync(user.Identity!.Name!, hospital, form["title"].ToString(), ParseDate(form["weekStart"]), elective, files, ct);
                return Results.Json(result, KpiService.Json);
            }
            finally { foreach (var f in files) await f.Content.DisposeAsync(); }
        });
        kpi.MapPost("/weeks/inspect", async (HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var hospital = Access.Of(user).AddWeek(form["hospital"].ToString());
            var files = new List<(string, Stream)>();
            try
            {
                foreach (var f in form.Files.Where(f => f.Length > 0)) files.Add((f.FileName, f.OpenReadStream()));
                return Results.Json(await s.InspectAsync(hospital, files, form["cancellationDateFormat"].ToString(), ParseDate(form["weekStart"]), ct), KpiService.Json);
            }
            finally { foreach (var (_, st) in files) await st.DisposeAsync(); }
        });
        kpi.MapGet("/weeks/{id:guid}", async (Guid id, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanRead(id, user, s, ct);
            return Results.Content(await s.ResultJsonAsync(id, ct), "application/json");
        });
        kpi.MapPatch("/weeks/{id:guid}", async (Guid id, WeekUpdate body, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanEdit(id, user, s, ct);
            return await s.UpdateAsync(user.Identity!.Name!, id, body.Title, body.ElectiveCasesPerformed, body.ElectiveSet, ParseDate(body.WeekStart), body.WeekAutomatic, body.Entries, ct);
        });
        kpi.MapGet("/weeks/{id:guid}/comparison", async (Guid id, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanRead(id, user, s, ct);
            return Results.Json(await s.ComparisonAsync(id, ct), KpiService.Json);
        });
        kpi.MapPost("/weeks/{id:guid}/files/{kind}", async (Guid id, string kind, HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanEdit(id, user, s, ct);
            var form = await ReadFormAsync(req, ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose a file to upload.");
            await using var stream = file.OpenReadStream();
            return await s.ReplaceFileAsync(user.Identity!.Name!, id, new KpiUpload(kind, file.FileName, stream, form["dateFormat"].ToString()), ct);
        });
        // Past weeks from a compiled WDS workbook: the KPI values of its week columns, as weeks with no files.
        kpi.MapPost("/weeks/import/preview", async (HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var hospital = Access.Of(user).AddWeek(form["hospital"].ToString());
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose the compiled WDS workbook.");
            await using var stream = file.OpenReadStream();
            return Results.Json(await s.PreviewPastWeeksAsync(hospital, file.FileName, stream, ct), KpiService.Json);
        });
        kpi.MapPost("/weeks/import", async (HttpRequest req, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var hospital = Access.Of(user).AddWeek(form["hospital"].ToString());
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose the compiled WDS workbook.");
            List<PastWeekChoice> choices;
            try { choices = System.Text.Json.JsonSerializer.Deserialize<List<PastWeekChoice>>(form["weeks"].ToString(), KpiService.Json) ?? []; }
            catch (System.Text.Json.JsonException) { throw AppError.Invalid("The chosen weeks could not be read."); }
            await using var stream = file.OpenReadStream();
            return Results.Json(await s.ImportPastWeeksAsync(user.Identity!.Name!, hospital, file.FileName, stream, choices, ct), KpiService.Json);
        });
        kpi.MapGet("/weeks/{id:guid}/files/{kind}", async (Guid id, string kind, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanRead(id, user, s, ct);
            var (path, name) = await s.FileAsync(id, kind, ct);
            return Results.File(path, "application/octet-stream", name);
        });
        kpi.MapGet("/weeks/{id:guid}/export", async (Guid id, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            await CanRead(id, user, s, ct);
            var (content, name) = await s.ExportAsync(id, ct);
            return Results.File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        });
        kpi.MapDelete("/weeks/{id:guid}", async (Guid id, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            Access.Of(user).CheckDeleteWeek((await s.WeekOwnerAsync(id, ct)).Hospital);
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        kpi.MapGet("/trends", async (string? hospital, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
            Results.Json(await s.TrendsAsync(Access.Of(user).Read(hospital), ct), KpiService.Json));

        // ── Group overview: the three hospitals side by side for one reporting week ──
        kpi.MapGet("/group", async (string? weekStart, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            Access.Of(user).CheckGroup();
            return Results.Json(await s.GroupAsync(ParseDate(weekStart), ct), KpiService.Json);
        });
        kpi.MapGet("/group/export", async (string? weekStart, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            Access.Of(user).CheckGroup();
            var (content, name) = await s.GroupExportAsync(ParseDate(weekStart), ct);
            return Results.File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        });

        // ── Settings: everyone signed in reads them (the dashboards show targets), a hospital user their hospital's.
        //    The group admin changes any; a hospital admin their hospital's target overrides and roster, not the clinic lists or the mapping. ──
        kpi.MapGet("/settings", (string? hospital, ClaimsPrincipal user, KpiService s, CancellationToken ct) => s.SettingsAsync(Access.Of(user).Read(hospital), ct));
        kpi.MapPut("/settings", (SettingsUpdate body, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        {
            var a = Access.Of(user);
            a.CheckHospitalSettings(body.Hospital);
            if (!a.IsGroupAdmin && (body.ClinicsA ?? body.ClinicsB ?? body.Clinics ?? body.RejectionCategories ?? (object?)body.RejectionRules
                                    ?? (object?)body.CancellationCategories ?? body.CancellationRules) is not null)
                throw AppError.Forbidden("Only a group admin can change the clinic lists and the reason mappings.");
            return s.SaveSettingsAsync(body.Hospital, body.ClinicsA, body.ClinicsB, body.Clinics, body.Targets, body.Surgeons, body.RejectionRules, ct,
                body.RejectionCategories, body.CancellationCategories, body.CancellationRules);
        });
        // Delete settings: the group admin only, as the clinic lists and the mapping are shared by every hospital. The hospitals stay.
        kpi.MapGet("/settings/counts", (KpiService s, CancellationToken ct) => s.SettingsCountsAsync(ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPost("/settings/clear", (SettingsClear body, KpiService s, CancellationToken ct) =>
        {
            if (!(body.Clinics || body.Targets || body.RejectionRules || body.Surgeons || body.CancellationRules)) throw AppError.Invalid("Choose the settings to delete.");
            return s.ClearSettingsAsync(body.Clinics, body.Targets, body.RejectionRules, body.Surgeons, body.CancellationRules, ct);
        }).RequireAuthorization(Roles.GroupAdmin);
        // ── KPI formulas held in the database (group admin): definitions, versioned formulas and datasets, parameters, preview and
        //    the parity check. The dashboards keep using the coded calculation. ──
        var formulas = kpi.MapGroup("/formulas").RequireAuthorization(Roles.GroupAdmin);
        formulas.MapGet("", (KpiFormulaService s, CancellationToken ct) => s.ListAsync(ct));
        formulas.MapGet("/catalog", (KpiFormulaService s, CancellationToken ct) => s.CatalogAsync(ct));
        formulas.MapPost("/validate", (ValidateRequest body, KpiFormulaService s, CancellationToken ct) => s.ValidateAsync(body, ct));
        formulas.MapPost("/preview", (PreviewRequest body, KpiFormulaService s, CancellationToken ct) => s.PreviewAsync(body, ct));
        formulas.MapPost("/parity", (KpiFormulaService s, CancellationToken ct) => s.ParityAsync(ct));
        formulas.MapGet("/{code}", (string code, KpiFormulaService s, CancellationToken ct) => s.GetAsync(code, ct));
        // A new KPI (or a clone of one), and deleting a KPI created that way.
        formulas.MapPost("", (NewKpi body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) => s.CreateAsync(body, user.Identity!.Name!, ct));
        formulas.MapDelete("/{code}", async (string code, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(code, user.Identity!.Name!, ct);
            return Results.NoContent();
        });
        formulas.MapPut("/{code}/definition", (string code, DefinitionEdit body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveDefinitionAsync(code, body, user.Identity!.Name!, ct));
        formulas.MapPut("/{code}/draft", (string code, FormulaEdit body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveDraftAsync(code, body, user.Identity!.Name!, ct));
        formulas.MapDelete("/{code}/draft", (string code, KpiFormulaService s, CancellationToken ct) => s.DiscardDraftAsync(code, ct));
        formulas.MapPost("/{code}/publish", (string code, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) => s.PublishAsync(code, user.Identity!.Name!, ct));
        formulas.MapPost("/{code}/restore/{version:int}", (string code, int version, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.RestoreAsync(code, version, user.Identity!.Name!, ct));

        // ── KPI groups: everyone reads them (the dashboards show their names, in their order); group admins edit them. ──
        kpi.MapGet("/groups", (KpiFormulaService s, CancellationToken ct) => s.GroupsAsync(ct));
        kpi.MapPost("/groups", (NewKpiGroup body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.CreateGroupAsync(body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPut("/groups/order", (KpiGroupOrder body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.OrderGroupsAsync(body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPut("/groups/{key}", (string key, KpiGroupEdit body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveGroupAsync(key, body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapDelete("/groups/{key}", async (string key, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
        {
            await s.DeleteGroupAsync(key, user.Identity!.Name!, ct);
            return Results.NoContent();
        }).RequireAuthorization(Roles.GroupAdmin);

        // ── Dashboard layouts: the KPI tiles of each dashboard section. Everyone reads them; group admins arrange them. ──
        // ── The Trends page's layout: everyone reads it; group admins edit it (Edit page on Trends). ──
        kpi.MapGet("/dashboards/trends-layout", (KpiTrendsLayout s, CancellationToken ct) => s.GetAsync(ct));
        kpi.MapPut("/dashboards/trends-layout", (TrendsLayout body, ClaimsPrincipal user, KpiTrendsLayout s, CancellationToken ct) =>
            s.SaveAsync(body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapDelete("/dashboards/trends-layout", async (ClaimsPrincipal user, KpiTrendsLayout s, CancellationToken ct) =>
        {
            await s.ResetAsync(user.Identity!.Name!, ct);
            return Results.NoContent();
        }).RequireAuthorization(Roles.GroupAdmin);

        // ── Custom dashboards: everyone reads them (the menu and the pages); group admins add, clone, edit, lay out, retire and delete them. ──
        kpi.MapGet("/dashboards/pages", (KpiDashboards s, CancellationToken ct) => s.ListPagesAsync(ct));
        kpi.MapPost("/dashboards/pages", (DashboardPageEdit body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.AddPageAsync(body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPost("/dashboards/pages/{key}/clone", (string key, DashboardPageEdit body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.ClonePageAsync(key, body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        // Every dashboard as a JSON file, and its import: apply=false only says what would change.
        kpi.MapGet("/dashboards/pages/export", async (ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
        {
            var file = await s.ExportAsync(user.Identity!.Name!, ct);
            var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(file, new System.Text.Json.JsonSerializerOptions(KpiService.Json) { WriteIndented = true });
            return Results.File(json, "application/json", $"Dashboards {DateTime.Now:yyyy-MM-dd HHmm}.json");
        }).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPost("/dashboards/pages/import", (System.Text.Json.JsonElement body, string? fileName, bool? apply, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.ImportAsync(body, fileName, apply == true, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPut("/dashboards/pages/order", (DashboardPageOrder body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.OrderAsync(body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPut("/dashboards/pages/{key}", (string key, DashboardPageEdit body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.EditPageAsync(key, body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPut("/dashboards/pages/{key}/layout", (string key, DashboardPageLayoutEdit body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.SaveLayoutAsync(key, body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapDelete("/dashboards/pages/{key}/layout", (string key, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.ResetLayoutAsync(key, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPost("/dashboards/pages/{key}/retire", (string key, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.SetStatusAsync(key, true, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapPost("/dashboards/pages/{key}/restore", (string key, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.SetStatusAsync(key, false, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapDelete("/dashboards/pages/{key}", async (string key, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
        {
            await s.DeletePageAsync(key, user.Identity!.Name!, ct);
            return Results.NoContent();
        }).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapGet("/dashboards", (KpiDashboards s, CancellationToken ct) => s.ListAsync(ct));
        kpi.MapPut("/dashboards/{section}", (string section, DashboardLayoutEdit body, ClaimsPrincipal user, KpiDashboards s, CancellationToken ct) =>
            s.SaveAsync(section, body, user.Identity!.Name!, ct)).RequireAuthorization(Roles.GroupAdmin);
        kpi.MapDelete("/dashboards/{section}", async (string section, KpiDashboards s, CancellationToken ct) =>
        {
            await s.ResetAsync(section, ct);
            return Results.NoContent();
        }).RequireAuthorization(Roles.GroupAdmin);

        var datasets = kpi.MapGroup("/datasets").RequireAuthorization(Roles.GroupAdmin);
        datasets.MapGet("", (KpiFormulaService s, CancellationToken ct) => s.ListDatasetsAsync(ct));
        datasets.MapGet("/{key}", (string key, KpiFormulaService s, CancellationToken ct) => s.GetDatasetAsync(key, ct));
        datasets.MapPut("/{key}/draft", (string key, DatasetEdit body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveDatasetDraftAsync(key, body, user.Identity!.Name!, ct));
        datasets.MapDelete("/{key}/draft", async (string key, KpiFormulaService s, CancellationToken ct) =>
            await s.DiscardDatasetDraftAsync(key, ct) is { } d ? Results.Ok(d) : Results.NoContent());
        datasets.MapPost("/{key}/publish", (string key, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) => s.PublishDatasetAsync(key, user.Identity!.Name!, ct));
        datasets.MapPost("/{key}/restore/{version:int}", (string key, int version, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.RestoreDatasetAsync(key, version, user.Identity!.Name!, ct));

        var parameters = kpi.MapGroup("/parameters").RequireAuthorization(Roles.GroupAdmin);
        parameters.MapGet("", (KpiFormulaService s, CancellationToken ct) => s.ParametersListAsync(ct));
        parameters.MapPut("", (Dictionary<string, System.Text.Json.JsonElement?> body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveParametersAsync(body, user.Identity!.Name!, ct));

        var engine = kpi.MapGroup("/engine-config").RequireAuthorization(Roles.GroupAdmin);
        engine.MapGet("", (KpiFormulaService s, CancellationToken ct) => s.EngineConfigAsync(ct));
        engine.MapPut("", (EngineConfigEdit body, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.SaveEngineConfigAsync(body, user.Identity!.Name!, ct));
        engine.MapGet("/changes", (int? take, KpiFormulaService s, CancellationToken ct) => s.ChangesAsync(take ?? 100, ct));
        // The engine's setup as a JSON file, and its import: apply=false only says what would change.
        engine.MapGet("/export", async (ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
        {
            var file = await s.ExportAsync(user.Identity!.Name!, ct);
            var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(file, new System.Text.Json.JsonSerializerOptions(KpiService.Json) { WriteIndented = true });
            return Results.File(json, "application/json", $"KPI Engine setup {DateTime.Now:yyyy-MM-dd HHmm}.json");
        });
        engine.MapGet("/export/excel", async (ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            Results.File(await s.ExportExcelAsync(user.Identity!.Name!, ct), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"KPI Engine setup {DateTime.Now:yyyy-MM-dd HHmm}.xlsx"));
        engine.MapPost("/import", (System.Text.Json.JsonElement body, string? fileName, bool? apply, ClaimsPrincipal user, KpiFormulaService s, CancellationToken ct) =>
            s.ImportAsync(body, fileName, apply == true, user.Identity!.Name!, ct));

        kpi.MapPost("/settings/import/preview", async (HttpRequest req, KpiService s, CancellationToken ct) =>
        {
            var form = await ReadFormAsync(req, ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw AppError.Invalid("Choose the WDS workbook to import.");
            await using var stream = file.OpenReadStream();
            return await s.PreviewImportAsync(file.FileName, stream, ct);
        }).RequireAuthorization(Roles.GroupAdmin);
    }

    private static async Task<IFormCollection> ReadFormAsync(HttpRequest req, CancellationToken ct)
    {
        if (!req.HasFormContentType) throw AppError.Invalid("Send the files as a form upload.");
        return await req.ReadFormAsync(ct);
    }

    private static async Task CanRead(Guid week, ClaimsPrincipal user, KpiService s, CancellationToken ct) =>
        Access.Of(user).CheckRead((await s.WeekOwnerAsync(week, ct)).Hospital);

    private static async Task CanEdit(Guid week, ClaimsPrincipal user, KpiService s, CancellationToken ct)
    {
        var (hospital, createdBy) = await s.WeekOwnerAsync(week, ct);
        Access.Of(user).CheckEditWeek(hospital, createdBy);
    }

    private static Guid MeId(ClaimsPrincipal u) => Guid.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private static Me MeOf(ClaimsPrincipal u) =>
        new(u.Identity!.Name!, u.FindFirstValue("display") ?? "", u.FindFirstValue(ClaimTypes.Role) ?? "", Access.Of(u).Hospital, u.FindFirstValue(ActorNameClaim));

    /// <summary>The group admin behind a "sign in as" session: their id, name and account stamp.</summary>
    public const string ActorClaim = "actor", ActorNameClaim = "actorName", ActorStampClaim = "actorStamp", ActorSinceClaim = "actorSince";

    /// <summary>How long a "sign in as" session lasts, from when it began.</summary>
    public static readonly TimeSpan SignInAsLimit = TimeSpan.FromMinutes(30);

    /// <summary>The "sign in as" session began less than <see cref="SignInAsLimit"/> ago.</summary>
    public static bool ActorWithinLimit(ClaimsPrincipal session, DateTime utcNow) =>
        DateTime.TryParse(session.FindFirstValue(ActorSinceClaim), null, DateTimeStyles.RoundtripKind, out var since)
        && utcNow - since >= TimeSpan.Zero && utcNow - since <= SignInAsLimit;

    /// <summary>A session for the user. issued: when its sign-in began (it ends 8 hours later); actor: the group admin signing in as them.</summary>
    private static ClaimsPrincipal PrincipalOf(KpiWorkbook.Api.Data.AppUser u, string? hospital, DateTime issued, KpiWorkbook.Api.Data.AppUser? actor = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.UserName), new("display", u.DisplayName), new(ClaimTypes.Role, u.Role),
            new("stamp", UserService.Stamp(u)),
            new("issued", issued.ToString("O")),
        };
        if (hospital is not null) claims.Add(new Claim(Roles.HospitalClaim, hospital));
        if (actor is not null)
        {
            claims.Add(new Claim(ActorClaim, actor.Id.ToString()));
            claims.Add(new Claim(ActorNameClaim, ActorName(actor)));
            claims.Add(new Claim(ActorStampClaim, UserService.Stamp(actor)));
            claims.Add(new Claim(ActorSinceClaim, DateTime.UtcNow.ToString("O")));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private static string ActorName(KpiWorkbook.Api.Data.AppUser a) => string.IsNullOrWhiteSpace(a.DisplayName) ? a.UserName : a.DisplayName;

    private static DateTime IssuedOf(ClaimsPrincipal u) =>
        DateTime.TryParse(u.FindFirstValue("issued"), null, DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.UtcNow;

    /// <summary>The admin behind a "sign in as" session is still a group admin, with the account they had when it began.</summary>
    public static bool ActorStillValid(KpiWorkbook.Api.Data.AppUser? actor, ClaimsPrincipal session) =>
        actor is not null && actor.Role == Roles.Admin && actor.HospitalId is null && UserService.Stamp(actor) == session.FindFirstValue(ActorStampClaim);

    private static DateTime? ParseDate(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null
        : DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw AppError.Invalid("Week start must be a date (yyyy-mm-dd).");
}
