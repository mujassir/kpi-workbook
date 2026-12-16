using System.Text.Json;
using KpiWorkbook.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A dashboard section's arranged KPI tiles. Default: no layout saved, the section shows its default tiles.</summary>
public sealed record DashboardLayoutDto(string Section, List<string> Codes, string UpdatedBy, DateTime UpdatedAt);
public sealed record DashboardLayoutEdit(List<string> Codes);

/// <summary>A KPI section of a dashboard page: its header ("" for none) and its KPI widgets, in order.</summary>
public sealed record DashboardSection(string? Title, List<string> Codes);
/// <summary>A list widget (one of KpiDashboards.ListWidgets): its title (null for the built-in one) and width, half or full.</summary>
public sealed record DashboardList(string Key, string? Title, string Width);
/// <summary>A page's KPI sections and list widgets.</summary>
public sealed record DashboardLayoutJson(List<DashboardSection> Sections, List<DashboardList> Lists);
/// <summary>The page editor's save: the page title, its sections and its list widgets.</summary>
/// <summary>The page editor's save. Purpose is the subtitle under the title; null keeps it as it is.</summary>
public sealed record DashboardPageLayoutEdit(string Title, List<DashboardSection> Sections, List<DashboardList> Lists, string? Purpose = null);
/// <summary>A custom dashboard (Seeded: a copy of one of the app's own pages, made on first start).</summary>
public sealed record DashboardPageDto(string Key, string Label, string Title, string Purpose, string Icon, int SortOrder, string Status, bool Seeded,
    DashboardLayoutJson Layout, string CreatedBy, DateTime CreatedAt, string UpdatedBy, DateTime UpdatedAt);
/// <summary>A custom dashboard's menu entry and heading, set in Settings → Custom dashboards. Key only when adding.</summary>
public sealed record DashboardPageEdit(string? Key, string Label, string Title, string? Purpose, string? Icon);
public sealed record DashboardPageOrder(List<string> Keys);
/// <summary>The dashboards as a JSON file (Settings → Dashboards → Export): every page, in menu order. Pages has the shape of a KPI Engine setup file's.</summary>
public sealed record DashboardsFile(string App, int Format, DateTime ExportedAt, string ExportedBy, List<EngineSetupPage> Pages);
/// <summary>What an import changes (or changed, when Applied): one line per dashboard that is added or differs.</summary>
public sealed record DashboardsImportResult(bool Applied, string? FileName, string? ExportedBy, DateTime? ExportedAt, List<EngineImportChange> Changes, List<string> Warnings);

/// <summary>
/// The KPI tiles of the dashboard sections, as group admins arrange them (add, remove, reorder). One layout per section for the
/// whole group. The default tiles of each section are the web app's: a section without a saved layout shows them.
/// </summary>
public sealed class KpiDashboards(KpiDbContext db, KpiService kpi)
{
    /// <summary>The sections with KPI tiles. "quality" is the Data quality tiles of the Supporting KPIs page.</summary>
    public static readonly string[] Sections = ["overview", "opd", "er", "booking", "intraop", "supporting", "quality"];
    public const int MaxTiles = 40;

    /// <summary>
    /// The custom dashboards seeded once, as copies of the app's own dashboard pages (key = address under /dashboards, menu label,
    /// title, purpose, icon, KPI sections, list widgets). The app's own pages stay as they are.
    /// </summary>
    private static readonly SeedPage[] SeedPages =
    [
        new("overview", "Overview", "Overview", "The headline KPIs and every KPI against the previous week.", "dashboard",
            [new("Headline KPIs", ["overview"], Group: "A")], [new("compare", null, "full")]),
        new("opd", "OPD to OR", "OPD admission request to OR", "Lead times, OR reservation, the elective share of cases, insurance rejection and the doctors.", "op-dashboard",
            [new("", ["opd"], Codes: ["A2", "A3", "A4", "A5", "A9"])], [new("elective", null, "half"), new("opdClinics", null, "half")]),
        new("er", "ER to surgery", "ER admission request to surgery", "ER requests that reached surgery within 14 days, by clinic.", "er-dashboard",
            [new("", ["er"], Codes: ["A8"])], [new("erClinics", null, "full")]),
        new("booking", "Booking", "Booking", "Same-day cancellations, rescheduling and no-shows.", "calendar",
            [new("", ["booking"], Codes: ["A6", "A7", "D6"])], [new("reasons", null, "half"), new("breakdown", null, "half")]),
        new("intra-op", "Intra-op", "Intra-op", "Surgical volume, theatre time, on-time starts, turnover, out-of-hours cases and OR utilisation, from the SSI report.", "periods",
            [new("", ["intraop"], Group: "C")], [new("rooms", null, "half"), new("clinicCases", null, "half")]),
        new("supporting", "Supporting KPIs", "Supporting KPIs", "Volumes, insurance approval and pending cases, and the data quality of the week.", "data-quality",
            [new("Supporting KPIs", ["supporting"], Group: "D"), new("Data quality", ["quality"], Group: "B")], []),
        new("cancellations", "Cancellations", "Same-day cancellations", "The rows of the cancellations file. Only rows dated inside the week are counted.", "list",
            [], [new("cancellations", null, "full")]),
        new("rejections", "Insurance rejections", "Insurance rejections", "DisApproved approvals in scope, with their category from the rejection reason mapping.", "shield",
            [], [new("rejections", null, "full")]),
        new("above-target", "Above-target cases", "Above-target cases", "OPD cases whose lead time is above the target, worst first. Patient IDs are masked.", "info",
            [], [new("aboveClear", null, "half"), new("aboveReservation", null, "half")]),
    ];
    /// <summary>A seeded section: its header and KPIs (a group's, or a list), or the tiles a group admin arranged on the app's page.</summary>
    private sealed record SeedSection(string Title, string[] From, string? Group = null, string[]? Codes = null);
    private sealed record SeedPage(string Key, string Label, string Title, string Purpose, string Icon, SeedSection[] Sections, DashboardList[] Lists);

    /// <summary>The list widgets a page can show: the tables and breakdowns of the dashboards (the web app draws them).</summary>
    public static readonly string[] ListWidgets =
        ["compare", "elective", "opdClinics", "erClinics", "reasons", "breakdown", "rooms", "clinicCases", "aboveClear", "aboveReservation", "cancellations", "rejections", "checks"];
    /// <summary>The icons a page can have in the menu (the web app's icon names).</summary>
    public static readonly string[] Icons =
        ["dashboard", "op-dashboard", "er-dashboard", "or-dashboard", "ip-dashboard", "calendar", "periods", "data-quality", "list", "shield", "info", "star", "layers", "reports", "doctors", "hospital", "profitability", "compare"];
    public const int MaxSections = 12, MaxTitle = 80, MaxLabel = 40, MaxPurpose = 300;
    public const string Active = "active", Retired = "retired", SeededKey = "dashboardPagesSeeded";

    public async Task<List<DashboardLayoutDto>> ListAsync(CancellationToken ct) =>
        (await db.KpiDashboardLayouts.AsNoTracking().ToListAsync(ct))
            .Where(l => Sections.Contains(l.Section))
            .OrderBy(l => Array.IndexOf(Sections, l.Section))
            .Select(ToDto).ToList();

    /// <summary>Save a section's tiles: KPI codes in order, each a KPI of the app, no repeats.</summary>
    public async Task<DashboardLayoutDto> SaveAsync(string section, DashboardLayoutEdit edit, string user, CancellationToken ct)
    {
        CheckSection(section);
        var known = (await kpi.KpisAsync(ct)).ToDictionary(d => d.Code, d => d.Code, StringComparer.OrdinalIgnoreCase);
        var codes = new List<string>();
        foreach (var raw in edit.Codes ?? [])
        {
            var c = raw?.Trim() ?? "";
            if (!known.TryGetValue(c, out var code)) throw AppError.Invalid($"There is no KPI {c}.");
            if (codes.Contains(code)) throw AppError.Invalid($"{code} is on the dashboard twice.");
            codes.Add(code);
        }
        if (codes.Count > MaxTiles) throw AppError.Invalid($"A dashboard section holds {MaxTiles} KPIs at most.");
        var row = await db.KpiDashboardLayouts.FirstOrDefaultAsync(l => l.Section == section, ct);
        if (row is null) db.KpiDashboardLayouts.Add(row = new KpiDashboardLayout { Section = section });
        (row.CodesJson, row.UpdatedBy, row.UpdatedAt) = (JsonSerializer.Serialize(codes), user, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>Back to the section's default tiles.</summary>
    public async Task ResetAsync(string section, CancellationToken ct)
    {
        CheckSection(section);
        await db.KpiDashboardLayouts.Where(l => l.Section == section).ExecuteDeleteAsync(ct);
    }

    /// <summary>Take a deleted KPI off every saved layout and page (saved with the caller's SaveChangesAsync).</summary>
    public static async Task RemoveAsync(KpiDbContext db, string code, CancellationToken ct)
    {
        foreach (var l in await db.KpiDashboardLayouts.ToListAsync(ct))
        {
            var codes = Codes(l);
            if (codes.RemoveAll(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) > 0) l.CodesJson = JsonSerializer.Serialize(codes);
        }
        foreach (var p in await db.KpiDashboardPages.ToListAsync(ct))
        {
            if (Layout(p) is var layout && !layout.Sections.Any(s => s.Codes.Any(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)))) continue;
            p.LayoutJson = Serialize(layout with
            {
                Sections = layout.Sections.Select(s => s with { Codes = s.Codes.Where(c => !string.Equals(c, code, StringComparison.OrdinalIgnoreCase)).ToList() }).ToList(),
            });
        }
    }

    // ── Pages ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Once (first start, or the upgrade that brought custom dashboards): a custom dashboard for each of the app's dashboard pages,
    /// with its KPI tiles as a group admin arranged them. Pages deleted later do not come back.
    /// </summary>
    public static async Task SeedPagesAsync(KpiDbContext db, CancellationToken ct)
    {
        if (await db.KpiEngineSettings.AnyAsync(x => x.Key == SeededKey, ct)) return;
        var kpis = KpiCatalog.With(await KpiFormulaStore.CustomKpisAsync(db, ct));
        var arranged = (await db.KpiDashboardLayouts.AsNoTracking().ToListAsync(ct)).ToDictionary(l => l.Section, Codes);
        var have = await db.KpiDashboardPages.Select(p => p.Key).ToListAsync(ct);
        var order = await db.KpiDashboardPages.Select(p => (int?)p.SortOrder).MaxAsync(ct) ?? 0;
        var now = DateTime.UtcNow;
        foreach (var p in SeedPages.Where(p => !have.Contains(p.Key)))
            db.KpiDashboardPages.Add(new KpiDashboardPage
            {
                Key = p.Key, Label = p.Label, Title = p.Title, Purpose = p.Purpose, Icon = p.Icon, SortOrder = ++order, Status = Active, Seeded = true,
                LayoutJson = Serialize(SeedLayout(p, kpis, arranged)), CreatedBy = "system", CreatedAt = now, UpdatedBy = "system", UpdatedAt = now,
            });
        db.KpiEngineSettings.Add(new KpiEngineSetting { Key = SeededKey, Value = "1", UpdatedBy = "system", UpdatedAt = now });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A seeded page's layout: each section's arranged tiles when given, else its group's KPIs or its list.</summary>
    private static DashboardLayoutJson SeedLayout(SeedPage p, IReadOnlyList<KpiCatalog.Def> kpis, IReadOnlyDictionary<string, List<string>>? arranged)
    {
        var known = kpis.Select(k => k.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sections = p.Sections.Select(s =>
        {
            var mine = arranged is null ? null : s.From.Select(f => arranged.GetValueOrDefault(f)).FirstOrDefault(c => c is not null);
            var codes = mine ?? (s.Group is { } g ? kpis.Where(k => k.Group == g).Select(k => k.Code).ToList() : [.. s.Codes ?? []]);
            return new DashboardSection(s.Title, codes.Where(known.Contains).Distinct().ToList());
        }).ToList();
        return new DashboardLayoutJson(sections, [.. p.Lists]);
    }

    public async Task<List<DashboardPageDto>> ListPagesAsync(CancellationToken ct) =>
        (await db.KpiDashboardPages.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct)).Select(ToDto).ToList();

    /// <summary>Add a page, active, at the end of the menu, with one empty KPI section.</summary>
    public Task<DashboardPageDto> AddPageAsync(DashboardPageEdit e, string user, CancellationToken ct) => AddAsync(e, null, user, ct);

    /// <summary>Clone a page: a new page with the same layout (and the purpose and icon, unless the edit gives others), at the end of the menu.</summary>
    public async Task<DashboardPageDto> ClonePageAsync(string key, DashboardPageEdit e, string user, CancellationToken ct)
    {
        var from = await PageAsync(key, ct);
        return await AddAsync(e with { Purpose = e.Purpose ?? from.Purpose, Icon = string.IsNullOrWhiteSpace(e.Icon) ? from.Icon : e.Icon }, from, user, ct);
    }

    private async Task<DashboardPageDto> AddAsync(DashboardPageEdit e, KpiDashboardPage? from, string user, CancellationToken ct)
    {
        var key = (e.Key ?? "").Trim().ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9][a-z0-9-]{1,39}$"))
            throw AppError.Invalid("The address is 2 to 40 lowercase letters, digits or dashes, starting with a letter or digit.");
        if (key == "trends") throw AppError.Conflict("/dashboards/trends is the Trends page: choose another address.");
        if (await db.KpiDashboardPages.AnyAsync(p => p.Key == key, ct)) throw AppError.Conflict($"There is already a dashboard at /dashboards/{key}.");
        var now = DateTime.UtcNow;
        var row = new KpiDashboardPage
        {
            Key = key, SortOrder = (await db.KpiDashboardPages.Select(p => (int?)p.SortOrder).MaxAsync(ct) ?? 0) + 1, Status = Active,
            LayoutJson = from?.LayoutJson ?? Serialize(EmptyLayout), CreatedBy = user, CreatedAt = now,
        };
        Apply(row, e, user, now);
        db.KpiDashboardPages.Add(row);
        Log(db, key, from is null ? $"Added the dashboard: {row.Label}" : $"Cloned {from.Label} ({from.Key}) as the dashboard: {row.Label}", user);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>Edit a page's menu label, title, purpose and icon.</summary>
    public async Task<DashboardPageDto> EditPageAsync(string key, DashboardPageEdit e, string user, CancellationToken ct)
    {
        var row = await PageAsync(key, ct);
        var before = (row.Label, row.Title, row.Purpose, row.Icon);
        Apply(row, e, user, DateTime.UtcNow);
        var changed = new List<string>();
        if (before.Label != row.Label) changed.Add($"menu label: {before.Label} → {row.Label}");
        if (before.Title != row.Title) changed.Add($"title: {before.Title} → {row.Title}");
        if (before.Purpose != row.Purpose) changed.Add("purpose");
        if (before.Icon != row.Icon) changed.Add($"icon: {before.Icon} → {row.Icon}");
        if (changed.Count > 0) Log(db, row.Key, "Edited the dashboard: " + string.Join("; ", changed), user);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>
    /// Save a page as the page editor laid it out: title, KPI sections, list widgets. Recorded in the Engine settings change log.
    /// </summary>
    public async Task<DashboardPageDto> SaveLayoutAsync(string key, DashboardPageLayoutEdit e, string user, CancellationToken ct)
    {
        var row = await PageAsync(key, ct);
        var known = (await kpi.KpisAsync(ct)).ToDictionary(d => d.Code, d => d.Code, StringComparer.OrdinalIgnoreCase);
        var layout = Clean(new DashboardLayoutJson(e.Sections, e.Lists), known, warn: null);
        var title = Text(e.Title, MaxTitle, "The page title", required: true);
        if (e.Purpose is not null) row.Purpose = Text(e.Purpose, MaxPurpose, "The subtitle", required: false);
        (row.Title, row.LayoutJson, row.UpdatedBy, row.UpdatedAt) = (title, Serialize(layout), user, DateTime.UtcNow);
        Log(db, row.Key, $"Saved the page layout: {title}", user, Describe(title, layout));
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>Back to the page's default layout: a seeded page as the app's own page shows it by default (and its title), an added page one empty section.</summary>
    public async Task<DashboardPageDto> ResetLayoutAsync(string key, string user, CancellationToken ct)
    {
        var row = await PageAsync(key, ct);
        var seed = row.Seeded ? SeedPages.FirstOrDefault(p => p.Key == row.Key) : null;
        var layout = seed is null ? EmptyLayout : SeedLayout(seed, await kpi.KpisAsync(ct), null);
        if (seed is not null) (row.Title, row.Purpose) = (seed.Title, seed.Purpose);
        (row.LayoutJson, row.UpdatedBy, row.UpdatedAt) = (Serialize(layout), user, DateTime.UtcNow);
        Log(db, row.Key, "Back to the default page layout", user, Describe(row.Title, layout));
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    private static DashboardLayoutJson EmptyLayout => new([new DashboardSection("", [])], []);

    /// <summary>Retire a page (out of the menu; kept, and group admins still open it) or bring it back.</summary>
    public async Task<DashboardPageDto> SetStatusAsync(string key, bool retire, string user, CancellationToken ct)
    {
        var row = await PageAsync(key, ct);
        var status = retire ? Retired : Active;
        if (row.Status == status) return ToDto(row);
        (row.Status, row.UpdatedBy, row.UpdatedAt) = (status, user, DateTime.UtcNow);
        Log(db, row.Key, retire ? $"Retired the dashboard: {row.Label}" : $"Brought back the dashboard: {row.Label}", user);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    /// <summary>Put the pages in menu order: every page's key, in order.</summary>
    public async Task<List<DashboardPageDto>> OrderAsync(DashboardPageOrder order, string user, CancellationToken ct)
    {
        var rows = await db.KpiDashboardPages.ToListAsync(ct);
        var keys = order.Keys ?? [];
        if (keys.Count != rows.Count || keys.Distinct().Count() != rows.Count || rows.Any(r => !keys.Contains(r.Key)))
            throw AppError.Invalid("List every page once.");
        var changed = false;
        foreach (var r in rows)
        {
            var at = keys.IndexOf(r.Key) + 1;
            if (r.SortOrder != at) { r.SortOrder = at; changed = true; }
        }
        if (changed)
        {
            Log(db, "", "Put the dashboards in order: " + string.Join(", ", keys), user);
            await db.SaveChangesAsync(ct);
        }
        return await ListPagesAsync(ct);
    }

    /// <summary>Delete a custom dashboard. A seeded one does not come back.</summary>
    public async Task DeletePageAsync(string key, string user, CancellationToken ct)
    {
        var row = await PageAsync(key, ct);
        db.KpiDashboardPages.Remove(row);
        Log(db, row.Key, $"Deleted the dashboard: {row.Label}", user);
        await db.SaveChangesAsync(ct);
    }

    public const string FileApp = "kpi-dashboards";
    public const int FileFormat = 1;

    /// <summary>Every dashboard, in menu order, as a file to import into another app or keep as a backup.</summary>
    public async Task<DashboardsFile> ExportAsync(string user, CancellationToken ct) =>
        new(FileApp, FileFormat, DateTime.UtcNow, user,
            (await db.KpiDashboardPages.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct))
                .Select(p => new EngineSetupPage(p.Key, p.Label, p.Title, p.Purpose, p.Icon, p.Status, p.Seeded, Layout(p))).ToList());

    /// <summary>
    /// Read a dashboards file (or a KPI Engine setup file, for its dashboards) and compare it with this app. With apply, add the
    /// dashboards this app lacks (at the end of the menu) and update the others to the file's; none is deleted. KPIs and list
    /// widgets this app lacks are left out with a warning.
    /// </summary>
    public async Task<DashboardsImportResult> ImportAsync(JsonElement body, string? fileName, bool apply, string user, CancellationToken ct)
    {
        int format; List<EngineSetupPage>? pages; string? by; DateTime? at;
        switch (KpiFormulaService.AppOf(body))
        {
            case FileApp:
                var d = StrictJson.Read<DashboardsFile>(body, "The dashboards file does not check out");
                (format, pages, by, at) = (d.Format, d.Pages, d.ExportedBy, d.ExportedAt);
                break;
            case KpiFormulaService.SetupApp:
                var e = StrictJson.Read<EngineSetupFile>(body, "The KPI Engine setup file does not check out");
                (format, pages, by, at) = (e.Format, e.Pages, e.ExportedBy, e.ExportedAt);
                break;
            default: throw AppError.Invalid("This is not a dashboards file (exported from Settings → Dashboards).");
        }
        if (format != 1) throw AppError.Invalid($"The file is format {format}; this app reads format 1.");
        if (pages is null || pages.Count == 0) throw AppError.Invalid("The file has no dashboard.");

        var rows = await db.KpiDashboardPages.ToListAsync(ct);
        var known = (await kpi.KpisAsync(ct)).ToDictionary(d => d.Code, d => d.Code, StringComparer.OrdinalIgnoreCase);
        var changes = new List<EngineImportChange>();
        var warnings = new List<string>();
        var plan = PlanPages(pages, rows, known, changes, warnings);
        var result = new DashboardsImportResult(false, fileName, by, at, changes, warnings);
        if (!apply || plan.Count == 0) return result;

        ApplyPages(db, rows, plan, user, DateTime.UtcNow);
        Log(db, "", $"Imported {plan.Count} dashboard{(plan.Count == 1 ? "" : "s")} from {fileName ?? "a file"}" + (by is { Length: > 0 } ? $" (exported by {by}, {at:d MMM yyyy})" : ""),
            user, changes.Select(c => $"{c.Subject}: {c.Summary}").Concat(warnings).ToList());
        await db.SaveChangesAsync(ct);
        return result with { Applied = true };
    }

    /// <summary>
    /// The file's dashboards that are new or differ from this app's, checked and cleaned (unknown KPIs and widgets left out with a
    /// warning), with a change line for each. Shared by this import and the KPI Engine setup import.
    /// </summary>
    public static List<(EngineSetupPage Page, string Json)> PlanPages(IEnumerable<EngineSetupPage?> filePages, List<KpiDashboardPage> rows,
        IReadOnlyDictionary<string, string> known, List<EngineImportChange> changes, List<string> warnings)
    {
        var plan = new List<(EngineSetupPage Page, string Json)>();
        foreach (var fp in filePages)
        {
            var key = fp?.Key?.Trim().ToLowerInvariant() ?? "";
            if (fp is null || key == "trends" || !System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9][a-z0-9-]{1,39}$")
                || string.IsNullOrWhiteSpace(fp.Label) || string.IsNullOrWhiteSpace(fp.Title)
                || fp.Label.Trim().Length > MaxLabel || fp.Title.Trim().Length > MaxTitle || (fp.Purpose?.Trim().Length ?? 0) > MaxPurpose)
            { warnings.Add($"Dashboard {fp?.Key}: not a dashboard: left out."); continue; }
            if (plan.Any(x => x.Page.Key == key)) { warnings.Add($"Dashboard {key}: in the file twice: the first is used."); continue; }
            var layout = Clean(fp.Layout ?? new([], []), known, w => warnings.Add($"Dashboard {key}: {w}"));
            var json = Serialize(layout);
            var icon = Icons.Contains(fp.Icon) ? fp.Icon : "dashboard";
            var status = fp.Status == Retired ? Retired : Active;
            var page = fp with { Key = key, Label = fp.Label.Trim(), Title = fp.Title.Trim(), Purpose = fp.Purpose?.Trim() ?? "", Icon = icon, Status = status, Layout = layout };
            var mine = rows.FirstOrDefault(r => r.Key == key);
            if (mine is null) { plan.Add((page, json)); changes.Add(new EngineImportChange("page", key, $"Add the dashboard {page.Label}")); continue; }
            var what = new List<string>();
            if (mine.Label != page.Label) what.Add("menu label");
            if (mine.Title != page.Title) what.Add("title");
            if (mine.Purpose != page.Purpose) what.Add("purpose");
            if (mine.Icon != page.Icon) what.Add("icon");
            if (mine.Status != page.Status) what.Add(page.Status == Retired ? "retired" : "brought back");
            if (Serialize(Layout(mine)) != json) what.Add("layout");
            if (what.Count == 0) continue;
            plan.Add((page, json));
            changes.Add(new EngineImportChange("page", key, $"Change {mine.Label}: " + string.Join(", ", what)));
        }
        return plan;
    }

    /// <summary>Write PlanPages' dashboards: new ones at the end of the menu. Saved with the caller's SaveChangesAsync.</summary>
    public static void ApplyPages(KpiDbContext db, List<KpiDashboardPage> rows, List<(EngineSetupPage Page, string Json)> plan, string user, DateTime now)
    {
        var order = rows.Select(r => r.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var (pg, json) in plan)
        {
            var row = rows.FirstOrDefault(r => r.Key == pg.Key);
            if (row is null) db.KpiDashboardPages.Add(row = new KpiDashboardPage { Key = pg.Key, SortOrder = ++order, Seeded = pg.Seeded, CreatedBy = user, CreatedAt = now });
            (row.Label, row.Title, row.Purpose, row.Icon, row.Status, row.LayoutJson, row.UpdatedBy, row.UpdatedAt) =
                (pg.Label, pg.Title, pg.Purpose, pg.Icon, pg.Status, json, user, now);
        }
    }

    private async Task<KpiDashboardPage> PageAsync(string key, CancellationToken ct) =>
        await db.KpiDashboardPages.FirstOrDefaultAsync(p => p.Key == key, ct) ?? throw AppError.NotFound($"Dashboard page {key}");

    private static void Apply(KpiDashboardPage row, DashboardPageEdit e, string user, DateTime now)
    {
        row.Label = Text(e.Label, MaxLabel, "The menu label", required: true);
        row.Title = Text(e.Title, MaxTitle, "The title", required: true);
        row.Purpose = Text(e.Purpose, MaxPurpose, "The purpose", required: false);
        var icon = e.Icon?.Trim();
        row.Icon = string.IsNullOrEmpty(icon) ? (string.IsNullOrEmpty(row.Icon) ? "dashboard" : row.Icon)
            : Icons.Contains(icon) ? icon : throw AppError.Invalid($"There is no icon {icon}.");
        (row.UpdatedBy, row.UpdatedAt) = (user, now);
    }

    private static string Text(string? t, int max, string what, bool required)
    {
        var x = t?.Trim() ?? "";
        if (required && x.Length == 0) throw AppError.Invalid($"{what} is required.");
        if (x.Length > max) throw AppError.Invalid($"{what} is longer than {max} characters.");
        return x;
    }

    /// <summary>
    /// The layout as it is saved: titles trimmed, KPI codes and list widgets the app has, each once on the page. With warn, a code
    /// or widget the app lacks is left out with a warning (an import); without, it is an error.
    /// </summary>
    public static DashboardLayoutJson Clean(DashboardLayoutJson edit, IReadOnlyDictionary<string, string> known, Action<string>? warn)
    {
        void Problem(string message) { if (warn is null) throw AppError.Invalid(message + "."); warn(message + ": left out."); }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<DashboardSection>();
        foreach (var s in edit.Sections ?? [])
        {
            var codes = new List<string>();
            foreach (var raw in s?.Codes ?? [])
            {
                var c = raw?.Trim() ?? "";
                if (!known.TryGetValue(c, out var code)) { Problem($"There is no KPI {c}"); continue; }
                if (!seen.Add(code)) { if (warn is null) throw AppError.Invalid($"{code} is on the page twice."); continue; }
                codes.Add(code);
            }
            if (codes.Count > MaxTiles) throw AppError.Invalid($"A section holds {MaxTiles} KPIs at most.");
            sections.Add(new DashboardSection(Text(s?.Title, MaxTitle, "A section header", required: false), codes));
        }
        if (sections.Count > MaxSections) throw AppError.Invalid($"A page holds {MaxSections} sections at most.");
        var lists = new List<DashboardList>();
        foreach (var l in edit.Lists ?? [])
        {
            var key = ListWidgets.FirstOrDefault(k => string.Equals(k, l?.Key?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (key is null) { Problem($"There is no list widget {l?.Key}"); continue; }
            if (lists.Any(x => x.Key == key)) { if (warn is null) throw AppError.Invalid($"The list widget {key} is on the page twice."); continue; }
            var t = Text(l!.Title, MaxTitle, "A list widget's title", required: false);
            lists.Add(new DashboardList(key, t.Length == 0 ? null : t, l.Width == "full" ? "full" : "half"));
        }
        return new DashboardLayoutJson(sections, lists);
    }

    /// <summary>One line per part of the layout, for the change log.</summary>
    public static List<string> Describe(string title, DashboardLayoutJson p)
    {
        var lines = new List<string> { "Title: " + title };
        foreach (var s in p.Sections)
            lines.Add($"Section {(string.IsNullOrEmpty(s.Title) ? "(no header)" : "\"" + s.Title + "\"")}: {(s.Codes.Count == 0 ? "no KPI" : string.Join(", ", s.Codes))}");
        lines.Add("List widgets: " + (p.Lists.Count == 0 ? "none" : string.Join(", ", p.Lists.Select(l => (l.Title is null ? l.Key : $"{l.Key} \"{l.Title}\"") + (l.Width == "full" ? " (full width)" : "")))));
        return lines;
    }

    public static string Serialize(DashboardLayoutJson p) => JsonSerializer.Serialize(p, KpiService.Json);

    public static DashboardLayoutJson Layout(KpiDashboardPage p) =>
        string.IsNullOrEmpty(p.LayoutJson) ? EmptyLayout : JsonSerializer.Deserialize<DashboardLayoutJson>(p.LayoutJson, KpiService.Json) is { } l
            ? new DashboardLayoutJson(l.Sections ?? [], l.Lists ?? []) : EmptyLayout;

    public static DashboardPageDto ToDto(KpiDashboardPage p) =>
        new(p.Key, p.Label, p.Title, p.Purpose, p.Icon, p.SortOrder, p.Status, p.Seeded, Layout(p), p.CreatedBy, p.CreatedAt, p.UpdatedBy, p.UpdatedAt);

    /// <summary>A line of the Engine settings change log, saved with the caller's SaveChangesAsync.</summary>
    public static void Log(KpiDbContext db, string page, string summary, string user, List<string>? details = null) =>
        db.KpiEngineChanges.Add(new KpiEngineChange
        {
            Id = Guid.NewGuid(), At = DateTime.UtcNow, By = user, Kind = "page", Subject = page, Summary = summary,
            DetailsJson = details is { Count: > 0 } ? JsonSerializer.Serialize(details) : null,
        });

    private static void CheckSection(string section)
    {
        if (!Sections.Contains(section)) throw AppError.NotFound($"Dashboard section {section}");
    }

    public static List<string> Codes(KpiDashboardLayout l) =>
        string.IsNullOrEmpty(l.CodesJson) ? [] : JsonSerializer.Deserialize<List<string>>(l.CodesJson) ?? [];

    private static DashboardLayoutDto ToDto(KpiDashboardLayout l) => new(l.Section, Codes(l), l.UpdatedBy, l.UpdatedAt);
}
