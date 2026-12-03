using System.Text.Json;
using KpiWorkbook.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>An uploaded source file: which of the three it is, its name and content.</summary>
public sealed record KpiUpload(string Kind, string FileName, Stream Content);

/// <summary>Where the app keeps its files: data/kpi.db and data/uploads/{weekId}/.</summary>
public sealed record DataPaths(string Root)
{
    public string Uploads => Path.Combine(Root, "uploads");
}

/// <summary>
/// Weeks of the WDS weekly KPIs. Each week stores the rows of its three source files and the calculated result;
/// the KPIs are recalculated whenever a file, the week or the settings change.
/// </summary>
public sealed class KpiService(KpiDbContext db, DataPaths paths)
{
    public const string Admissions = "admissions", Approvals = "approvals", Cancellations = "cancellations";
    public static readonly string[] Kinds = [Admissions, Approvals, Cancellations];
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ── Weeks ───────────────────────────────────────────────────────────────

    public async Task<KpiWeekSummary[]> ListAsync(CancellationToken ct)
    {
        var weeks = await db.KpiWeeks.AsNoTracking().ToListAsync(ct);
        return weeks.OrderByDescending(w => w.WeekStart).ThenByDescending(w => w.CreatedAt)
            .Select(w => { var (status, kpis) = Metrics(w); return KpiCalculator.Summary(w, status, kpis); }).ToArray();
    }

    public async Task<KpiWeekResult> CreateAsync(string user, string title, DateTime? weekStart, int? elective, IReadOnlyList<KpiUpload> files, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(title)) throw AppError.Invalid("Give the week a title, e.g. \"Week 01 · 22–28 Nov\".");
        if (files.All(f => f.Kind != Admissions)) throw AppError.Invalid("Upload the Consolidated Admission Requests file.");
        if (files.All(f => f.Kind != Approvals)) throw AppError.Invalid("Upload the Approval Desk file.");
        if (elective is < 0) throw AppError.Invalid("Elective cases performed cannot be negative.");

        var buffered = new List<(KpiUpload File, byte[] Bytes)>();
        foreach (var f in files) buffered.Add(await BufferAsync(f, ct));
        var parsed = buffered.Select(b => (b.File, Rows: Parse(b.File))).ToList();
        var now = DateTime.UtcNow;
        var week = new KpiWeek
        {
            Id = Guid.NewGuid(), Title = title.Trim(), ElectiveCasesPerformed = elective,
            WeekStart = weekStart is { } ws ? KpiCalculator.Sunday(ws) : now.Date, WeekStartFixed = weekStart is not null,
            CreatedBy = user, CreatedAt = now, UpdatedBy = user, UpdatedAt = now,
        };
        AutoWeek(week, parsed);
        await EnsureUniqueAsync(week, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.KpiWeeks.Add(week);
            foreach (var (f, rows) in parsed) await StoreAsync(week, f, rows, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        foreach (var (f, bytes) in buffered) await SaveFileAsync(week.Id, f, bytes, ct);
        return await RecalculateAsync(week.Id, ct);
    }

    /// <summary>Replace one of the week's three files: its earlier rows are removed, the new ones stored.</summary>
    public async Task<KpiWeekResult> ReplaceFileAsync(string user, Guid id, KpiUpload file, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        var (f, bytes) = await BufferAsync(file, ct);
        var rows = Parse(f);
        AutoWeek(week, [(f, rows)]);
        await EnsureUniqueAsync(week, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await StoreAsync(week, f, rows, ct);
            Touch(week, user);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        await SaveFileAsync(id, f, bytes, ct);
        return await RecalculateAsync(id, ct);
    }

    /// <summary>
    /// Read the files dropped on New week without storing anything: which of the three each one is (from its content,
    /// not its name), its rows, the reporting week from the admission request dates, a suggested title, and the week
    /// that already covers those dates, if any.
    /// </summary>
    public async Task<KpiInspect> InspectAsync(IReadOnlyList<(string FileName, Stream Content)> files, CancellationToken ct)
    {
        if (files.Count == 0) throw AppError.Invalid("Drop the week's files.");
        if (files.Count > 10) throw AppError.Invalid("Drop at most 10 files at once.");
        var found = new List<KpiInspectFile>();
        DateTime? weekStart = null;
        for (var i = 0; i < files.Count; i++)
        {
            var (name, content) = files[i];
            var (kind, rows, note, start) = Detect(name, content);
            if (kind == Admissions && weekStart is null) weekStart = start;
            found.Add(new KpiInspectFile(i, name, kind, rows, note));
        }
        var missing = new List<string>();
        if (found.All(f => f.Kind != Admissions)) missing.Add(Admissions);
        if (found.All(f => f.Kind != Approvals)) missing.Add(Approvals);
        KpiWeekRef? existing = null;
        if (weekStart is { } ws)
        {
            var hit = (await db.KpiWeeks.AsNoTracking().Select(w => new { w.Id, w.Title, w.WeekStart }).ToListAsync(ct))
                .FirstOrDefault(w => w.WeekStart.Date == ws.Date);
            if (hit is not null) existing = new KpiWeekRef(hit.Id, hit.Title);
        }
        return new KpiInspect(found, weekStart?.ToString("yyyy-MM-dd"), weekStart?.AddDays(6).ToString("yyyy-MM-dd"),
            weekStart is { } w0 ? SuggestTitle(w0) : null, existing, missing);
    }

    /// <summary>"Week 22-28 Nov", or "Week 29 Nov-05 Dec" across two months.</summary>
    public static string SuggestTitle(DateTime start)
    {
        var end = start.AddDays(6);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return start.Month == end.Month ? $"Week {start:dd}-{end.ToString("dd MMM", inv)}" : $"Week {start.ToString("dd MMM", inv)}-{end.ToString("dd MMM", inv)}";
    }

    /// <summary>Which of the three files this is, by its headers: admission requests, Approval Desk, or the cancellation form (a DATE heading in column A).</summary>
    public static (string? Kind, int Rows, string? Note, DateTime? WeekStart) Detect(string fileName, Stream content)
    {
        List<KpiSheet> sheets;
        try { sheets = KpiFileReader.Read(fileName, content); }
        catch (KpiFileException e) { return (null, 0, e.Message, null); }
        catch (Exception) { return (null, 0, "This file could not be read as a spreadsheet or CSV.", null); }
        // The WDS workbook (and this app's Excel output) carry copies of the input tabs: not an input file.
        if (sheets.Any(s => string.Equals(s.Name.Trim(), "KPI Ref", StringComparison.OrdinalIgnoreCase)))
            return (null, 0, "This is a KPI workbook (it has a KPI Ref tab), not one of the three input files. Use the files exported from HIS, the Approval Desk and the cancellation form.", null);
        try
        {
            if (KpiFileReader.FindTable(sheets, ["AdmissionRequestNo", "AdmissionRequestDate"]) is not null)
            {
                var adm = ParseAdmissions(fileName, sheets);
                return (Admissions, adm.Count, null, KpiCalculator.AutoWeekStart(adm.Where(r => r.RequestNo is not null).Select(r => r.RequestedAt)));
            }
            if (KpiFileReader.FindTable(sheets, ["ApprovalStatus", "ApprovalType"], preferSheet: "All") is not null)
                return (Approvals, ParseApprovals(fileName, sheets).Count, null, null);
        }
        catch (KpiFileException e) { return (null, 0, e.Message, null); }
        var isForm = sheets.Any(s => s.Rows.Take(15).Any(r => r.Length > 0 && string.Equals(KpiFileReader.Text(r[0]), "DATE", StringComparison.OrdinalIgnoreCase)));
        if (isForm) return (Cancellations, ParseCancellations(sheets).Count, null, null);
        return (null, 0, "Not one of the three files: no admission request, Approval Desk or cancellation-form headers found.", null);
    }

    /// <summary>Change the title, the elective cases, or the reporting week (null = automatic from the request dates).</summary>
    public async Task<KpiWeekResult> UpdateAsync(string user, Guid id, string? title, int? elective, DateTime? weekStart, bool weekAutomatic, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        if (title is not null)
        {
            if (string.IsNullOrWhiteSpace(title)) throw AppError.Invalid("The title cannot be empty.");
            week.Title = title.Trim();
        }
        if (elective is < 0) throw AppError.Invalid("Elective cases performed cannot be negative.");
        week.ElectiveCasesPerformed = elective;
        if (weekStart is { } ws) { week.WeekStart = KpiCalculator.Sunday(ws); week.WeekStartFixed = true; }
        else if (weekAutomatic)
        {
            week.WeekStartFixed = false;
            var dates = await db.KpiAdmissionRows.Where(r => r.WeekId == id).Select(r => r.RequestedAt).ToListAsync(ct);
            week.WeekStart = KpiCalculator.AutoWeekStart(dates) ?? week.WeekStart;
        }
        await EnsureUniqueAsync(week, ct);
        Touch(week, user);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await RecalculateAsync(id, ct);
    }

    /// <summary>One week per reporting week (Sunday–Saturday) and one week per title, so the dashboards and Trends never hold the same week twice.</summary>
    private async Task EnsureUniqueAsync(KpiWeek week, CancellationToken ct)
    {
        var others = await db.KpiWeeks.AsNoTracking().Where(w => w.Id != week.Id).Select(w => new { w.Id, w.Title, w.WeekStart }).ToListAsync(ct);
        var start = week.WeekStart.Date;
        if (others.FirstOrDefault(o => o.WeekStart.Date == start) is { } same)
            throw new AppError(409, $"The week {start:dd/MM/yyyy} – {start.AddDays(6):dd/MM/yyyy} already exists as \"{same.Title}\". " +
                "Open it to replace its files, or delete it first.") { WeekId = same.Id };
        if (others.FirstOrDefault(o => string.Equals(o.Title.Trim(), week.Title.Trim(), StringComparison.OrdinalIgnoreCase)) is { } named)
            throw new AppError(409, $"A week is already called \"{named.Title}\". Choose another title.") { WeekId = named.Id };
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await WeekAsync(id, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.KpiAdmissionRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiApprovalRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiCancellationRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiWeeks.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        var dir = Path.Combine(paths.Uploads, id.ToString());
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    /// <summary>The week's stored result as JSON (calculated once when it changed), for the dashboards.</summary>
    public async Task<string> ResultJsonAsync(Guid id, CancellationToken ct)
    {
        var week = await db.KpiWeeks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
        if (!string.IsNullOrEmpty(week.ResultJson)) return week.ResultJson;
        return JsonSerializer.Serialize(await RecalculateAsync(id, ct), Json);
    }

    /// <summary>The week's output workbook (.xlsx): KPI Ref, the three dashboards, the lists, trends up to this week, data checks, and the three input tabs.</summary>
    public async Task<(byte[] Content, string FileName)> ExportAsync(Guid id, CancellationToken ct)
    {
        var json = await ResultJsonAsync(id, ct);
        var result = JsonSerializer.Deserialize<KpiWeekResult>(json, Json) ?? throw AppError.NotFound("The week");
        var inputs = new KpiExcelExport.Inputs(
            await db.KpiAdmissionRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct),
            await db.KpiApprovalRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct),
            await db.KpiCancellationRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct));
        var bytes = KpiExcelExport.Build(result, await TrendsAsync(ct), inputs);
        var safe = string.Concat(result.Week.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '-' : c)).Trim();
        return (bytes, $"ORT Dashboard - {safe}.xlsx");
    }

    /// <summary>One of the week's uploaded files, as it was uploaded.</summary>
    public async Task<(string Path, string FileName)> FileAsync(Guid id, string kind, CancellationToken ct)
    {
        if (!Kinds.Contains(kind)) throw AppError.Invalid($"Unknown file kind {kind}.");
        var week = await db.KpiWeeks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
        var name = kind switch { Admissions => week.AdmissionFile, Approvals => week.ApprovalFile, _ => week.CancellationFile };
        var dir = Path.Combine(paths.Uploads, id.ToString());
        var path = Directory.Exists(dir) ? Directory.GetFiles(dir, kind + ".*").FirstOrDefault() : null;
        if (name is null || path is null) throw AppError.NotFound("The file");
        return (path, name);
    }

    // ── Trends and settings ──────────────────────────────────────────────────

    public async Task<KpiTrends> TrendsAsync(CancellationToken ct)
    {
        var targets = await db.KpiTargets.AsNoTracking().ToDictionaryAsync(t => t.Code, ct);
        var weeks = (await db.KpiWeeks.AsNoTracking().ToListAsync(ct)).OrderBy(w => w.WeekStart).ThenBy(w => w.CreatedAt);
        return new KpiTrends(
            KpiCatalog.All.Select(d => new KpiTrendSeries(d.Code, d.Name, d.Unit, d.Better, targets.GetValueOrDefault(d.Code)?.Baseline, targets.GetValueOrDefault(d.Code)?.Target)).ToList(),
            weeks.Select(w => new KpiTrendWeek(w.Id, w.Title, w.WeekStart.ToString("yyyy-MM-dd"), Metrics(w).Kpis)).ToList());
    }

    public async Task<KpiSettings> SettingsAsync(CancellationToken ct)
    {
        var cfg = await ConfigAsync(ct);
        return new KpiSettings(cfg.Clinics.ToList(),
            KpiCatalog.All.Select(d => new KpiTargetDto(d.Code, d.Name, d.Unit, d.Better, cfg.Targets.GetValueOrDefault(d.Code).Baseline, cfg.Targets.GetValueOrDefault(d.Code).Target)).ToList(),
            cfg.Surgeons.Select(s => new KpiSurgeonDto(s.Id, s.DisplayName, s.ReportName, s.EmployeeNo, s.Specialty)).ToList(),
            cfg.RejectionRules.ToList());
    }

    /// <summary>
    /// Save any of the four settings lists (a null list is left as it is), then recalculate every week. Rules are kept in
    /// the order given: the first rule that matches a remark wins.
    /// </summary>
    public async Task<KpiSettings> SaveSettingsAsync(List<string>? clinics, List<KpiTargetDto>? targets, List<KpiSurgeonDto>? surgeons,
        List<KpiRuleDto>? rules, CancellationToken ct)
    {
        var names = clinics?.Select(c => c?.Trim() ?? "").Where(c => c != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names is { Count: 0 }) throw AppError.Invalid("Keep at least one surgical clinic in the list.");
        if (names?.Any(n => n.Length > 200) == true) throw AppError.Invalid("A clinic name can be at most 200 characters.");
        var ruleList = rules?.Select(r => new KpiRuleDto(r.Phrase?.Trim() ?? "", r.Category?.Trim() ?? "")).Where(r => r.Phrase != "").ToList();
        if (ruleList is not null)
        {
            var bad = ruleList.FirstOrDefault(r => !KpiCatalog.RejectionCategories.Contains(r.Category));
            if (bad is not null) throw AppError.Invalid($"Rule \"{bad.Phrase}\": choose a category ({string.Join(", ", KpiCatalog.RejectionCategories)}).");
            var dup = ruleList.GroupBy(r => KpiCalculator.RemarkKey(r.Phrase)).FirstOrDefault(g => g.Count() > 1);
            if (dup is not null) throw AppError.Invalid($"The phrase \"{dup.First().Phrase}\" is in the mapping twice.");
            if (ruleList.Any(r => r.Phrase.Length > 200)) throw AppError.Invalid("A rule's phrase can be at most 200 characters.");
        }
        var surgeonList = surgeons?.Select(s => s with
        {
            DisplayName = s.DisplayName?.Trim() ?? "", ReportName = Blank(s.ReportName), EmployeeNo = Blank(s.EmployeeNo), Specialty = Blank(s.Specialty),
        }).ToList();
        if (surgeonList?.Any(s => s.DisplayName == "") == true) throw AppError.Invalid("Every surgeon needs a name.");

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            if (names is not null)
            {
                await db.KpiClinics.ExecuteDeleteAsync(ct);
                db.KpiClinics.AddRange(names.Select((n, i) => new KpiClinic { Id = Guid.NewGuid(), Name = n, SortOrder = i + 1 }));
            }
            if (targets is not null)
            {
                var existing = await db.KpiTargets.ToListAsync(ct);
                foreach (var t in targets.Where(t => KpiCatalog.All.Any(d => d.Code == t.Code)))
                {
                    var row = existing.FirstOrDefault(e => e.Code == t.Code);
                    if (row is null) db.KpiTargets.Add(row = new KpiTarget { Id = Guid.NewGuid(), Code = t.Code });
                    row.Baseline = t.Baseline;
                    row.Target = t.Target;
                }
            }
            if (surgeonList is not null)
            {
                await db.KpiSurgeons.ExecuteDeleteAsync(ct);
                db.KpiSurgeons.AddRange(surgeonList.Select((s, i) => new KpiSurgeon
                {
                    Id = Guid.NewGuid(), DisplayName = s.DisplayName, ReportName = s.ReportName, EmployeeNo = s.EmployeeNo, Specialty = s.Specialty, SortOrder = i + 1,
                }));
            }
            if (ruleList is not null)
            {
                await db.KpiRejectionRules.ExecuteDeleteAsync(ct);
                db.KpiRejectionRules.AddRange(ruleList.Select((r, i) => new KpiRejectionRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        await RecalculateAllAsync(ct);
        return await SettingsAsync(ct);
    }

    /// <summary>Read the settings a WDS workbook holds, to preview against the current ones. Nothing is saved.</summary>
    public async Task<SettingsImportPreview> PreviewImportAsync(string fileName, Stream content, CancellationToken ct)
    {
        var (f, _) = await BufferAsync(new KpiUpload("settings", fileName, content), ct);
        var rules = (await ConfigAsync(ct)).RejectionRules;
        return SettingsImport.Read(fileName, f.Content, rules);
    }

    /// <summary>First start: fill the settings from defaults.json when the database has none.</summary>
    public async Task SeedAsync(CancellationToken ct)
    {
        if (await db.KpiClinics.AnyAsync(ct) || await db.KpiTargets.AnyAsync(ct)) return;
        var d = Defaults.Load();
        db.KpiClinics.AddRange(d.Clinics.Select((c, i) => new KpiClinic { Id = Guid.NewGuid(), Name = c, SortOrder = i + 1 }));
        db.KpiSurgeons.AddRange(d.Surgeons.Select((x, i) => new KpiSurgeon
        {
            Id = Guid.NewGuid(), DisplayName = x.DisplayName, ReportName = x.ReportName, EmployeeNo = x.EmployeeNo, Specialty = x.Specialty, SortOrder = i + 1,
        }));
        db.KpiTargets.AddRange(d.Targets.Select(t => new KpiTarget { Id = Guid.NewGuid(), Code = t.Code, Baseline = t.Baseline, Target = t.Target }));
        db.KpiRejectionRules.AddRange((d.RejectionRules ?? []).Select((r, i) => new KpiRejectionRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    // ── Calculation ──────────────────────────────────────────────────────────

    public async Task RecalculateAllAsync(CancellationToken ct)
    {
        foreach (var id in await db.KpiWeeks.Select(w => w.Id).ToListAsync(ct)) await RecalculateAsync(id, ct);
    }

    /// <summary>Calculate the week from its stored rows and keep the result (MetricsJson for lists, ResultJson for dashboards).</summary>
    public async Task<KpiWeekResult> RecalculateAsync(Guid id, CancellationToken ct)
    {
        var week = await db.KpiWeeks.AsNoTracking().FirstAsync(w => w.Id == id, ct);
        var cfg = await ConfigAsync(ct);
        var admissions = await db.KpiAdmissionRows.AsNoTracking().Where(r => r.WeekId == id).OrderBy(r => r.RowNo).ToListAsync(ct);
        var approvals = await db.KpiApprovalRows.AsNoTracking().Where(r => r.WeekId == id).OrderBy(r => r.RowNo).ToListAsync(ct);
        var cancellations = await db.KpiCancellationRows.AsNoTracking().Where(r => r.WeekId == id).OrderBy(r => r.RowNo).ToListAsync(ct);
        var result = KpiCalculator.Calculate(week, "", admissions, approvals, cancellations, cfg);
        var metrics = JsonSerializer.Serialize(new { status = result.Week.Status, kpis = result.Week.Kpis }, Json);
        var full = JsonSerializer.Serialize(result, Json);
        await db.KpiWeeks.Where(w => w.Id == id).ExecuteUpdateAsync(s => s.SetProperty(w => w.MetricsJson, metrics).SetProperty(w => w.ResultJson, full), ct);
        return result;
    }

    private static (string Status, Dictionary<string, double?> Kpis) Metrics(KpiWeek w)
    {
        if (string.IsNullOrEmpty(w.MetricsJson)) return ("", []);
        using var doc = JsonDocument.Parse(w.MetricsJson);
        var status = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        var kpis = new Dictionary<string, double?>();
        if (doc.RootElement.TryGetProperty("kpis", out var k))
            foreach (var prop in k.EnumerateObject()) kpis[prop.Name] = prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetDouble() : null;
        return (status, kpis);
    }

    private async Task<KpiCalculator.Config> ConfigAsync(CancellationToken ct)
    {
        var clinics = await db.KpiClinics.AsNoTracking().OrderBy(c => c.SortOrder).Select(c => c.Name).ToListAsync(ct);
        var surgeons = await db.KpiSurgeons.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(ct);
        var targets = await db.KpiTargets.AsNoTracking().ToListAsync(ct);
        var rules = await db.KpiRejectionRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct);
        return new KpiCalculator.Config(clinics, surgeons, targets.ToDictionary(t => t.Code, t => (t.Baseline, t.Target)), rules);
    }

    // ── Files ────────────────────────────────────────────────────────────────

    private static async Task<(KpiUpload File, byte[] Bytes)> BufferAsync(KpiUpload f, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await f.Content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (bytes.Length == 0) throw AppError.Invalid($"{f.FileName} is empty.");
        return (f with { Content = new MemoryStream(bytes) }, bytes);
    }

    private async Task SaveFileAsync(Guid weekId, KpiUpload f, byte[] bytes, CancellationToken ct)
    {
        var dir = Path.Combine(paths.Uploads, weekId.ToString());
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir, f.Kind + ".*")) File.Delete(old);
        var ext = Path.GetExtension(f.FileName);
        if (ext.Length is 0 or > 6 || ext.Any(c => !char.IsLetterOrDigit(c) && c != '.')) ext = ".bin";
        await File.WriteAllBytesAsync(Path.Combine(dir, f.Kind + ext.ToLowerInvariant()), bytes, ct);
    }

    public sealed record Parsed(List<KpiAdmissionRow>? Admissions, List<KpiApprovalRow>? Approvals, List<KpiCancellationRow>? Cancellations);

    /// <summary>Read one source file into rows (nothing is stored).</summary>
    public static Parsed Parse(KpiUpload f)
    {
        if (!Kinds.Contains(f.Kind)) throw AppError.Invalid($"Unknown file kind {f.Kind}.");
        try
        {
            var sheets = KpiFileReader.Read(f.FileName, f.Content);
            return f.Kind switch
            {
                Admissions => new Parsed(ParseAdmissions(f.FileName, sheets), null, null),
                Approvals => new Parsed(null, ParseApprovals(f.FileName, sheets), null),
                _ => new Parsed(null, null, ParseCancellations(sheets)),
            };
        }
        catch (KpiFileException e) { throw AppError.Invalid(e.Message); }
    }

    private static string RowJson(KpiTable t, object?[] row)
    {
        var d = new Dictionary<string, string?>();
        for (var i = 0; i < t.Headers.Length; i++)
            if (t.Headers[i] is { Length: > 0 } h && !d.ContainsKey(h)) d[h] = i < row.Length ? KpiFileReader.Text(row[i]) : null;
        return JsonSerializer.Serialize(d);
    }

    private static Func<object?[], object?> Getter(KpiTable t, string header)
    {
        var i = t.Col(header);
        return row => i >= 0 && i < row.Length ? row[i] : null;
    }

    private static void Require(KpiTable t, string fileName, params string[] headers)
    {
        var missing = headers.Where(h => t.Col(h) < 0).ToList();
        if (missing.Count > 0) throw new KpiFileException($"{fileName}: column(s) not found: {string.Join(", ", missing)}.");
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static List<KpiAdmissionRow> ParseAdmissions(string fileName, List<KpiSheet> sheets)
    {
        var t = KpiFileReader.FindTable(sheets, ["AdmissionRequestNo", "AdmissionRequestDate"])
            ?? throw new KpiFileException($"{fileName} is not a Consolidated Admission Requests export: no header row with AdmissionRequestNo and AdmissionRequestDate.");
        Require(t, fileName, "Clinic Name", "Admitted From ER");
        var (name, pid, clinic, doctor, no, date, company, appr, clear, res, from, room, op) = (Getter(t, "PatientName"), Getter(t, "PatientID"), Getter(t, "Clinic Name"),
            Getter(t, "Admission Requester Doctor"), Getter(t, "AdmissionRequestNo"), Getter(t, "AdmissionRequestDate"), Getter(t, "CompannyName"),
            Getter(t, "Approval Request Date"), Getter(t, "Anaesthesia Clearance Time stamp"), Getter(t, "OR Reservation Start Date&Time"),
            Getter(t, "Admitted From ER"), Getter(t, "OR Room"), Getter(t, "Operation Start Time"));
        var company2 = t.Col("CompannyName") >= 0 ? company : Getter(t, "CompanyName");
        return t.Rows.Select((r, i) => new KpiAdmissionRow
        {
            Id = Guid.NewGuid(), RowNo = i + 1,
            PatientName = Cut(KpiFileReader.Text(name(r)), 200), PatientId = Cut(KpiFileReader.Text(pid(r)), 200), ClinicName = Cut(KpiFileReader.Text(clinic(r)), 200),
            RequesterDoctor = Cut(KpiFileReader.Text(doctor(r)), 200), RequestNo = Cut(KpiFileReader.Text(no(r)), 200),
            RequestDateText = Cut(KpiFileReader.Text(date(r)), 200), RequestedAt = KpiFileReader.Date(date(r)), CompanyName = Cut(KpiFileReader.Text(company2(r)), 200),
            ApprovalRequestedAt = KpiFileReader.Date(appr(r)), AnaesthesiaClearedAt = KpiFileReader.Date(clear(r)), OrReservationAt = KpiFileReader.Date(res(r)),
            AdmittedFrom = Cut(KpiFileReader.Text(from(r)), 200), OrRoom = Cut(KpiFileReader.Text(room(r)), 200), OperationStart = Cut(KpiFileReader.Text(op(r)), 200),
            RowJson = RowJson(t, r),
        }).ToList();
    }

    public static List<KpiApprovalRow> ParseApprovals(string fileName, List<KpiSheet> sheets)
    {
        var t = KpiFileReader.FindTable(sheets, ["ApprovalStatus", "ApprovalType"], preferSheet: "All")
            ?? throw new KpiFileException($"{fileName} is not an Approval Desk report: no header row with ApprovalStatus and ApprovalType (use sheet 'All').");
        Require(t, fileName, "Clinic Name");
        var (no, status, type, date, pid, clinic, doctor, company, remark) = (Getter(t, "ApprovalNo"), Getter(t, "ApprovalStatus"), Getter(t, "ApprovalType"),
            Getter(t, "ApprovalDate"), Getter(t, "PatientId"), Getter(t, "Clinic Name"), Getter(t, "Doctor Name"), Getter(t, "Company Name"), Getter(t, "Last Remark"));
        return t.Rows.Select((r, i) => new KpiApprovalRow
        {
            Id = Guid.NewGuid(), RowNo = i + 1,
            ApprovalNo = Cut(KpiFileReader.Text(no(r)), 200), ApprovalStatus = Cut(KpiFileReader.Text(status(r)), 200), ApprovalType = Cut(KpiFileReader.Text(type(r)), 200),
            ApprovalDate = KpiFileReader.Date(date(r)), PatientId = Cut(KpiFileReader.Text(pid(r)), 200), ClinicName = Cut(KpiFileReader.Text(clinic(r)), 200),
            DoctorName = Cut(KpiFileReader.Text(doctor(r)), 200), CompanyName = Cut(KpiFileReader.Text(company(r)), 200), LastRemark = KpiFileReader.Text(remark(r)),
            RowJson = RowJson(t, r),
        }).ToList();
    }

    /// <summary>
    /// The hospital cancellation form, read by position as in the workbook: A date, B patient name, C patient ID, D surgeon,
    /// E procedure, G specify reason, H cancellation reason, I rescheduled. Heading rows (above a "DATE" header) are skipped.
    /// </summary>
    public static List<KpiCancellationRow> ParseCancellations(List<KpiSheet> sheets)
    {
        var sheet = sheets.FirstOrDefault(s => s.Rows.Any(r => r.Length >= 2 && KpiFileReader.Text(r[1]) is not null)) ?? sheets.First();
        var rows = sheet.Rows;
        var header = rows.Take(15).ToList().FindIndex(r => r.Length > 0 && string.Equals(KpiFileReader.Text(r[0]), "DATE", StringComparison.OrdinalIgnoreCase));
        object? At(object?[] r, int col) => col < r.Length ? r[col] : null;
        return rows.Skip(header + 1)
            .Where(r => KpiFileReader.Text(At(r, 1)) is not null)
            .Select((r, i) => new KpiCancellationRow
            {
                Id = Guid.NewGuid(), RowNo = i + 1,
                DateText = Cut(KpiFileReader.Text(At(r, 0)), 200), CancelledOn = KpiFileReader.Date(At(r, 0)),
                PatientName = Cut(KpiFileReader.Text(At(r, 1)), 200), PatientId = Cut(KpiFileReader.Text(At(r, 2)), 200), Surgeon = Cut(KpiFileReader.Text(At(r, 3)), 200),
                ProcedureName = Cut(KpiFileReader.Text(At(r, 4)), 200), SpecifyReason = KpiFileReader.Text(At(r, 6)),
                Reason = Cut(KpiFileReader.Text(At(r, 7)), 200), Rescheduled = Cut(KpiFileReader.Text(At(r, 8)), 200),
            }).ToList();
    }

    private async Task StoreAsync(KpiWeek week, KpiUpload f, Parsed rows, CancellationToken ct)
    {
        var id = week.Id;
        switch (f.Kind)
        {
            case Admissions:
                await db.KpiAdmissionRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
                foreach (var r in rows.Admissions!) r.WeekId = id;
                db.KpiAdmissionRows.AddRange(rows.Admissions!);
                week.AdmissionFile = Cut(f.FileName, 200); week.AdmissionRows = rows.Admissions!.Count;
                break;
            case Approvals:
                await db.KpiApprovalRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
                foreach (var r in rows.Approvals!) r.WeekId = id;
                db.KpiApprovalRows.AddRange(rows.Approvals!);
                week.ApprovalFile = Cut(f.FileName, 200); week.ApprovalRows = rows.Approvals!.Count;
                break;
            default:
                await db.KpiCancellationRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
                foreach (var r in rows.Cancellations!) r.WeekId = id;
                db.KpiCancellationRows.AddRange(rows.Cancellations!);
                week.CancellationFile = Cut(f.FileName, 200); week.CancellationRows = rows.Cancellations!.Count;
                break;
        }
    }

    private static void AutoWeek(KpiWeek week, IEnumerable<(KpiUpload File, Parsed Rows)> files)
    {
        if (week.WeekStartFixed) return;
        var adm = files.FirstOrDefault(x => x.File.Kind == Admissions).Rows?.Admissions;
        if (adm is null) return;
        week.WeekStart = KpiCalculator.AutoWeekStart(adm.Where(r => r.RequestNo is not null).Select(r => r.RequestedAt)) ?? week.WeekStart;
    }

    private static void Touch(KpiWeek w, string user) { w.UpdatedBy = user; w.UpdatedAt = DateTime.UtcNow; }

    private async Task<KpiWeek> WeekAsync(Guid id, CancellationToken ct) =>
        await db.KpiWeeks.FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
}

/// <summary>The settings shipped with the app (Kpi/defaults.json, embedded): used on the first start.</summary>
public sealed record Defaults(List<string> Clinics, List<Defaults.TargetRow> Targets, List<Defaults.Surgeon> Surgeons, List<KpiRuleDto>? RejectionRules)
{
    public sealed record TargetRow(string Code, double? Baseline, double? Target);
    public sealed record Surgeon(string DisplayName, string? EmployeeNo, string? Specialty, string? ReportName);

    public static Defaults Load()
    {
        using var s = typeof(Defaults).Assembly.GetManifestResourceStream("KpiWorkbook.Api.Kpi.defaults.json")
            ?? throw new InvalidOperationException("defaults.json is not embedded.");
        return JsonSerializer.Deserialize<Defaults>(s, KpiService.Json) ?? throw new InvalidOperationException("defaults.json is empty.");
    }
}
