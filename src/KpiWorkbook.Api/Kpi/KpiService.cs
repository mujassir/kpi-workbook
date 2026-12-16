using System.Globalization;
using System.Text.Json;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>An uploaded source file: which of the four it is, its name and content. DateFormat: for the cancellation form, dmy (default) or mdy.</summary>
public sealed record KpiUpload(string Kind, string FileName, Stream Content, string? DateFormat = null);

/// <summary>Where the app keeps its files: data/kpi.db and data/uploads/{weekId}/.</summary>
public sealed record DataPaths(string Root)
{
    public string Uploads => Path.Combine(Root, "uploads");
}

/// <summary>
/// Weeks of each hospital's OR KPIs. Each week stores the rows of its source files and the calculated result.
/// A hospital's weeks are recalculated together whenever a file, a week or the settings change, since surgery-dated
/// KPIs read every file of the hospital.
/// </summary>
public sealed partial class KpiService(KpiDbContext db, DataPaths paths)
{
    public const string Admissions = "admissions", Approvals = "approvals", Cancellations = "cancellations", Ssi = "ssi";
    public static readonly string[] Kinds = [Admissions, Approvals, Cancellations, Ssi];
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ── Hospitals ────────────────────────────────────────────────────────────

    public async Task<KpiHospitalDto[]> HospitalsAsync(CancellationToken ct)
    {
        var counts = await db.KpiWeeks.GroupBy(w => w.HospitalId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return (await db.Hospitals.AsNoTracking().OrderBy(h => h.SortOrder).ToListAsync(ct)).Select(h => Dto(h, counts.GetValueOrDefault(h.Id))).ToArray();
    }

    private static KpiHospitalDto Dto(Hospital h, int weeks) => new(h.Id, h.Slug, h.Name, h.CapacityHours, weeks);


    /// <summary>Change a hospital's name or its OR capacity (weekly capacity hours), then recalculate its weeks.</summary>
    public async Task<KpiHospitalDto> SaveHospitalAsync(string slug, string? name, double? hours, CancellationToken ct)
    {
        var h = await db.Hospitals.FirstOrDefaultAsync(x => x.Slug == slug, ct) ?? throw AppError.NotFound("The hospital");
        if (name is not null)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) throw AppError.Invalid("Give the hospital a name (at most 100 characters).");
            h.Name = name.Trim();
        }
        if (hours is { } hh && (double.IsNaN(hh) || hh <= 0 || hh > 16800)) throw AppError.Invalid("The weekly hour capacity must be more than 0 and at most 16,800 hours.");
        h.CapacityHours = hours is { } v ? Math.Round(v, 2) : null;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await RecalculateHospitalAsync(h.Id, ct);
        return (await HospitalsAsync(ct)).First(x => x.Slug == slug);
    }

    private async Task<Hospital> HospitalAsync(string? slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug)) throw AppError.Invalid("Choose the hospital.");
        return await db.Hospitals.AsNoTracking().FirstOrDefaultAsync(h => h.Slug == slug, ct) ?? throw AppError.NotFound($"The hospital \"{slug}\"");
    }

    private static KpiHospitalRef Ref(Hospital h) => new(h.Id, h.Slug, h.Name);

    // ── Weeks ───────────────────────────────────────────────────────────────

    /// <summary>The weeks of one hospital (or of every hospital when none is named), newest first.</summary>
    public async Task<KpiWeekSummary[]> ListAsync(string? hospital, CancellationToken ct)
    {
        var hospitals = await db.Hospitals.AsNoTracking().ToDictionaryAsync(h => h.Id, ct);
        var q = db.KpiWeeks.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(hospital)) { var h = await HospitalAsync(hospital, ct); q = q.Where(w => w.HospitalId == h.Id); }
        var weeks = await q.ToListAsync(ct);
        return weeks.OrderByDescending(w => w.WeekStart).ThenBy(w => hospitals.GetValueOrDefault(w.HospitalId)?.SortOrder).ThenByDescending(w => w.CreatedAt)
            .Select(w => { var m = Metrics(w); return KpiCalculator.Summary(w, Ref(hospitals[w.HospitalId]), m.Status, m.Kpis); }).ToArray();
    }

    public async Task<KpiWeekResult> CreateAsync(string user, string? hospital, string title, DateTime? weekStart, int? elective, IReadOnlyList<KpiUpload> files, CancellationToken ct)
    {
        var h = await HospitalAsync(hospital, ct);
        if (string.IsNullOrWhiteSpace(title)) throw AppError.Invalid("Give the week a title, e.g. \"Week 22-28 Nov\".");
        if (files.All(f => f.Kind != Admissions)) throw AppError.Invalid("Upload the Consolidated Admission Requests file.");
        if (files.All(f => f.Kind != Approvals)) throw AppError.Invalid("Upload the Approval Desk file.");
        if (elective is < 0) throw AppError.Invalid("Cases performed cannot be negative.");

        var buffered = new List<(KpiUpload File, byte[] Bytes)>();
        foreach (var f in files) buffered.Add(await BufferAsync(f, ct));
        var parsed = buffered.Select(b => (b.File, Rows: Parse(b.File))).ToList();
        var now = DateTime.UtcNow;
        var week = new KpiWeek
        {
            Id = Guid.NewGuid(), HospitalId = h.Id, Title = title.Trim(), ElectiveCasesPerformed = elective,
            WeekStart = weekStart is { } ws ? KpiCalculator.Sunday(ws) : now.Date, WeekStartFixed = weekStart is not null,
            CreatedBy = user, CreatedAt = now, UpdatedBy = user, UpdatedAt = now,
        };
        AutoWeek(week, parsed);
        await EnsureUniqueAsync(week, h, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.KpiWeeks.Add(week);
            foreach (var (f, rows) in parsed) await StoreAsync(week, f, rows, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        foreach (var (f, bytes) in buffered) await SaveFileAsync(week.Id, f, bytes, ct);
        return (await RecalculateHospitalAsync(h.Id, ct))[week.Id];
    }

    /// <summary>Add or replace one of the week's files: its earlier rows are removed, the new ones stored.</summary>
    public async Task<KpiWeekResult> ReplaceFileAsync(string user, Guid id, KpiUpload file, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        if (week.Imported) throw AppError.Invalid("This week holds only values imported from a compiled workbook. Add a new week with its files: it replaces the imported one.");
        if (week.Origin == KpiOrigins.Sync) throw AppError.Invalid("This week comes from HIS. Re-sync it instead (Settings → HIS sync).");
        var h = await db.Hospitals.AsNoTracking().FirstAsync(x => x.Id == week.HospitalId, ct);
        var (f, bytes) = await BufferAsync(file, ct);
        var rows = Parse(f);
        AutoWeek(week, [(f, rows)]);
        await EnsureUniqueAsync(week, h, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await StoreAsync(week, f, rows, ct);
            Touch(week, user);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        await SaveFileAsync(id, f, bytes, ct);
        return (await RecalculateHospitalAsync(week.HospitalId, ct))[id];
    }

    /// <summary>
    /// Read the files dropped on New week without storing anything: which of the three each one is (from its content,
    /// not its name), its rows, the reporting week from the admission request dates, a suggested title, and the
    /// hospital's week that already covers those dates, if any.
    /// </summary>
    public async Task<KpiInspect> InspectAsync(string? hospital, IReadOnlyList<(string FileName, Stream Content)> files, string? dateFormat, DateTime? weekStartAsked, CancellationToken ct)
    {
        if (files.Count == 0) throw AppError.Invalid("Drop the week's files.");
        if (files.Count > 10) throw AppError.Invalid("Drop at most 10 files at once.");
        var format = DateFormatOf(dateFormat);
        var found = new List<KpiInspectFile>();
        var buffered = new List<byte[]>();
        DateTime? weekStart = null;
        for (var i = 0; i < files.Count; i++)
        {
            var (name, content) = files[i];
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            buffered.Add(ms.ToArray());
            var (kind, rows, note, start) = Detect(name, new MemoryStream(buffered[i]));
            if (kind == Admissions && weekStart is null) weekStart = start;
            found.Add(new KpiInspectFile(i, name, kind, rows, note));
        }
        // The cancellation form's dates, read with the chosen format against the reporting week.
        var forWeek = weekStartAsked is { } wa ? KpiCalculator.Sunday(wa) : weekStart;
        for (var i = 0; i < found.Count; i++)
            if (found[i].Kind == Cancellations)
                found[i] = found[i] with { Dates = CheckDates(KpiFileReader.Read(found[i].FileName, new MemoryStream(buffered[i])), format, forWeek) };
        var missing = new List<string>();
        if (found.All(f => f.Kind != Admissions)) missing.Add(Admissions);
        if (found.All(f => f.Kind != Approvals)) missing.Add(Approvals);
        KpiWeekRef? existing = null;
        if (weekStart is { } ws && !string.IsNullOrWhiteSpace(hospital))
        {
            var h = await HospitalAsync(hospital, ct);
            var hit = (await db.KpiWeeks.AsNoTracking().Where(w => w.HospitalId == h.Id).Select(w => new { w.Id, w.Title, w.WeekStart }).ToListAsync(ct))
                .FirstOrDefault(w => w.WeekStart.Date == ws.Date);
            if (hit is not null) existing = new KpiWeekRef(hit.Id, hit.Title);
        }
        return new KpiInspect(found, weekStart?.ToString("yyyy-MM-dd"), weekStart?.AddDays(6).ToString("yyyy-MM-dd"),
            weekStart is { } w0 ? SuggestTitle(w0) : null, existing, missing);
    }

    // ── Past weeks from a compiled WDS workbook ──────────────────────────────

    /// <summary>The week columns of a compiled WDS workbook's KPI Ref tab, with the hospital's week already on each start. Nothing is stored.</summary>
    public async Task<PastWeeksPreview> PreviewPastWeeksAsync(string? hospital, string fileName, Stream content, CancellationToken ct)
    {
        var h = await HospitalAsync(hospital, ct);
        var (f, _) = await BufferAsync(new KpiUpload("wds", fileName, content), ct);
        var (columns, notes) = PastWeeksImport.Read(fileName, f.Content);
        var weeks = await db.KpiWeeks.AsNoTracking().Where(w => w.HospitalId == h.Id).Select(w => new { w.Id, w.Title, w.WeekStart, w.Imported }).ToListAsync(ct);
        var targets = await TargetsAsync(h.Id, ct);
        var codes = columns.SelectMany(c => c.Values.Keys).ToHashSet();
        return new PastWeeksPreview(fileName, h.Slug,
            KpiCatalog.All.Where(d => codes.Contains(d.Code)).Select(d => new KpiTargetDto(d.Code, d.Group, d.Name, d.Unit, d.Better, targets.GetValueOrDefault(d.Code).Baseline, targets.GetValueOrDefault(d.Code).Target)).ToList(),
            columns.Select(c =>
            {
                var hit = c.Start is { } s ? weeks.FirstOrDefault(w => w.WeekStart.Date == s.Date) : null;
                return new PastWeekColumn(c.Col, c.Header, c.Label, c.Start?.ToString("yyyy-MM-dd"), c.Values,
                    hit is null ? null : new KpiWeekRef(hit.Id, hit.Title), hit?.Imported ?? false);
            }).ToList(), notes);
    }

    /// <summary>
    /// Import the chosen week columns as weeks holding only KPI values. A start that already has a week with files is skipped;
    /// an imported week on the same start is replaced.
    /// </summary>
    public async Task<PastWeeksResult> ImportPastWeeksAsync(string user, string? hospital, string fileName, Stream content, IReadOnlyList<PastWeekChoice> choices, CancellationToken ct)
    {
        var h = await HospitalAsync(hospital, ct);
        if (choices.Count == 0) throw AppError.Invalid("Choose the weeks to import.");
        var (f, _) = await BufferAsync(new KpiUpload("wds", fileName, content), ct);
        var (columns, _) = PastWeeksImport.Read(fileName, f.Content);
        var picked = new List<(PastWeeksImport.Column Col, DateTime Start)>();
        foreach (var c in choices)
        {
            var col = columns.FirstOrDefault(x => x.Col == c.Col) ?? throw AppError.Invalid("A chosen week column is not in the workbook (or holds no value).");
            if (!DateTime.TryParseExact(c.WeekStart ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
                throw AppError.Invalid($"{col.Header}: set its week start (yyyy-mm-dd).");
            picked.Add((col, KpiCalculator.Sunday(start)));
        }
        var dup = picked.GroupBy(p => p.Start).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) throw AppError.Invalid($"{string.Join(" and ", dup.Select(d => d.Col.Header))} have the same week start ({dup.Key:dd/MM/yyyy}).");

        var weeks = await db.KpiWeeks.Where(w => w.HospitalId == h.Id).ToListAsync(ct);
        int created = 0, replaced = 0;
        var skipped = new List<string>();
        var now = DateTime.UtcNow;
        foreach (var (col, start) in picked.OrderBy(p => p.Start))
        {
            var values = JsonSerializer.Serialize(col.Values.Where(v => v.Value.HasValue).ToDictionary(v => v.Key, v => v.Value), Json);
            var same = weeks.FirstOrDefault(w => w.WeekStart.Date == start);
            if (same is not null && !same.Imported) { skipped.Add($"{col.Header} ({start:dd/MM/yyyy}): {same.Title} already has its files"); continue; }
            if (same is not null)
            {
                same.ImportedValuesJson = values; same.ImportedFrom = Cut(fileName, 200); Touch(same, user);
                replaced++;
                continue;
            }
            var title = SuggestTitle(start);
            if (weeks.Any(w => string.Equals(w.Title.Trim(), title, StringComparison.OrdinalIgnoreCase))) title = $"{title} {start:yyyy}";
            if (weeks.Any(w => string.Equals(w.Title.Trim(), title, StringComparison.OrdinalIgnoreCase))) { skipped.Add($"{col.Header}: the title {title} is taken"); continue; }
            var week = new KpiWeek
            {
                Id = Guid.NewGuid(), HospitalId = h.Id, Title = title, WeekStart = start, WeekStartFixed = true, Imported = true, Origin = KpiOrigins.Imported,
                ImportedValuesJson = values, ImportedFrom = Cut(fileName, 200), CreatedBy = user, CreatedAt = now, UpdatedBy = user, UpdatedAt = now,
            };
            db.KpiWeeks.Add(week);
            weeks.Add(week);
            created++;
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await RecalculateHospitalAsync(h.Id, ct);
        return new PastWeeksResult(created, replaced, skipped);
    }

    /// <summary>"Week 22-28 Nov", or "Week 29 Nov-05 Dec" across two months.</summary>
    public static string SuggestTitle(DateTime start)
    {
        var end = start.AddDays(6);
        var inv = CultureInfo.InvariantCulture;
        return start.Month == end.Month ? $"Week {start:dd}-{end.ToString("dd MMM", inv)}" : $"Week {start.ToString("dd MMM", inv)}-{end.ToString("dd MMM", inv)}";
    }

    private static string DateFormatOf(string? v)
    {
        try { return KpiDateFormat.Parse(v); }
        catch (KpiFileException e) { throw AppError.Invalid(e.Message); }
    }

    /// <summary>How the cancellation form's dates read with one format, and whether the other format fits them better.</summary>
    public static KpiDateCheck CheckDates(List<KpiSheet> sheets, string format, DateTime? weekStart)
    {
        var other = format == KpiDateFormat.MonthFirst ? KpiDateFormat.DayFirst : KpiDateFormat.MonthFirst;
        var mine = ParseCancellations(sheets, format);
        var theirs = ParseCancellations(sheets, other);
        bool InWeek(DateTime? d) => weekStart is { } ws && d is { } x && x >= ws && x < ws.AddDays(7);
        var read = mine.Where(r => r.CancelledOn.HasValue).Select(r => r.CancelledOn!.Value).ToList();
        int otherFormat = mine.Count(r => r.DateNote == "other-format"), unreadable = mine.Count(r => r.CancelledOn is null && r.DateNote != "other-format" && r.DateText is not null);
        int inWeek = mine.Count(r => InWeek(r.CancelledOn)), inWeekOther = theirs.Count(r => InWeek(r.CancelledOn));
        var theirOtherFormat = theirs.Count(r => r.DateNote == "other-format");
        string? suggest = otherFormat > theirOtherFormat || (weekStart is not null && inWeekOther > inWeek) ? other : null;
        return new KpiDateCheck(format, mine.Count, read.Count, read.Count == 0 ? null : read.Min().ToString("yyyy-MM-dd"), read.Count == 0 ? null : read.Max().ToString("yyyy-MM-dd"),
            inWeek, mine.Count(r => r.DateNote == "ambiguous"), otherFormat, unreadable, suggest);
    }

    /// <summary>
    /// Which of the four files this is, by its content: admission requests and the Approval Desk by their headers, the cancellation
    /// form by a DATE heading (either layout, see <see cref="ParseCancellations"/>), the SSI report by its shape (no header; surgery date in column B, Hold / Deleted in column J).
    /// </summary>
    public static (string? Kind, int Rows, string? Note, DateTime? WeekStart) Detect(string fileName, Stream content)
    {
        List<KpiSheet> sheets;
        try { sheets = KpiFileReader.Read(fileName, content); }
        catch (KpiFileException e) { return (null, 0, e.Message, null); }
        catch (Exception) { return (null, 0, "This file could not be read as a spreadsheet or CSV.", null); }
        // The WDS workbook (and this app's Excel output) carry copies of the input tabs: not an input file.
        if (sheets.Any(s => string.Equals(s.Name.Trim(), "KPI Ref", StringComparison.OrdinalIgnoreCase)))
            return (null, 0, "This is a KPI workbook (it has a KPI Ref tab), not one of the input files. Use the files exported from HIS, the Approval Desk, the cancellation form and the SSI report. To bring in its past weeks, use Weeks → Import past weeks.", null);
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
        if (FindCancellationLayout(sheets) is not null) return (Cancellations, ParseCancellations(sheets).Count, null, null);
        if (SsiSheet(sheets) is not null) return (Ssi, ParseSsi(fileName, sheets).Count, null, null);
        return (null, 0, "Not one of the four files: no admission request, Approval Desk, cancellation-form or SSI report layout found.", null);
    }

    /// <summary>Change the title, the cases performed, the reporting week (null = automatic) or the entries; null leaves a part as it is.</summary>
    public async Task<KpiWeekResult> UpdateAsync(string user, Guid id, string? title, int? elective, bool electiveSet, DateTime? weekStart, bool weekAutomatic,
        KpiWeekEntries? entries, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        var h = await db.Hospitals.AsNoTracking().FirstAsync(x => x.Id == week.HospitalId, ct);
        if (title is not null)
        {
            if (string.IsNullOrWhiteSpace(title)) throw AppError.Invalid("The title cannot be empty.");
            week.Title = title.Trim();
        }
        if (electiveSet)
        {
            if (elective is < 0) throw AppError.Invalid("Cases performed cannot be negative.");
            week.ElectiveCasesPerformed = elective;
        }
        if (weekStart is { } ws) { week.WeekStart = KpiCalculator.Sunday(ws); week.WeekStartFixed = true; }
        else if (weekAutomatic)
        {
            week.WeekStartFixed = false;
            var dates = await db.KpiAdmissionRows.Where(r => r.WeekId == id).Select(r => r.RequestedAt).ToListAsync(ct);
            week.WeekStart = KpiCalculator.AutoWeekStart(dates) ?? week.WeekStart;
        }
        if (entries is not null)
        {
            if (entries.AnaesthesiaMinutes is < 0 or > 1440) throw AppError.Invalid("Anaesthesia duration must be between 0 and 1440 minutes.");
            if (entries.AnaesthesiaCases is < 0) throw AppError.Invalid("Anaesthesia cases cannot be negative.");
            week.EntriesJson = JsonSerializer.Serialize(new KpiWeekEntries(entries.AnaesthesiaMinutes, entries.AnaesthesiaCases), Json);
        }
        await EnsureUniqueAsync(week, h, ct);
        Touch(week, user);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (await RecalculateHospitalAsync(week.HospitalId, ct))[id];
    }

    /// <summary>
    /// One week per hospital and reporting week (Sunday–Saturday), and one title per hospital, so dashboards and trends never hold a week twice.
    /// A week with files replaces an imported week (values only) on the same dates: the imported one is deleted.
    /// </summary>
    private async Task EnsureUniqueAsync(KpiWeek week, Hospital h, CancellationToken ct)
    {
        var start = week.WeekStart.Date;
        if (!week.Imported)
        {
            var imported = (await db.KpiWeeks.AsNoTracking().Where(w => w.Id != week.Id && w.HospitalId == week.HospitalId && w.Imported).Select(w => new { w.Id, w.WeekStart, w.Title }).ToListAsync(ct))
                .Where(w => w.WeekStart.Date == start || string.Equals(w.Title.Trim(), week.Title.Trim(), StringComparison.OrdinalIgnoreCase) && w.WeekStart.Date == start).Select(w => w.Id).ToList();
            if (imported.Count > 0) await db.KpiWeeks.Where(w => imported.Contains(w.Id)).ExecuteDeleteAsync(ct);
        }
        var others = await db.KpiWeeks.AsNoTracking().Where(w => w.Id != week.Id && w.HospitalId == week.HospitalId).Select(w => new { w.Id, w.Title, w.WeekStart }).ToListAsync(ct);
        if (others.FirstOrDefault(o => o.WeekStart.Date == start) is { } same)
            throw new AppError(409, $"{h.Name} already has the week {start:dd/MM/yyyy} – {start.AddDays(6):dd/MM/yyyy} as \"{same.Title}\". " +
                "Open it to replace its files, or delete it first.") { WeekId = same.Id };
        if (others.FirstOrDefault(o => string.Equals(o.Title.Trim(), week.Title.Trim(), StringComparison.OrdinalIgnoreCase)) is { } named)
            throw new AppError(409, $"{h.Name} already has a week called \"{named.Title}\". Choose another title.") { WeekId = named.Id };
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.KpiAdmissionRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiApprovalRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiCancellationRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiSsiRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
            await db.KpiWeeks.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        var dir = Path.Combine(paths.Uploads, id.ToString());
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        db.ChangeTracker.Clear();
        await RecalculateHospitalAsync(week.HospitalId, ct);
    }

    /// <summary>
    /// Deletes every week of a hospital: its rows from the files, its results and its uploaded files. The hospital,
    /// its settings (OR capacity, surgeon roster, target overrides) and its users stay. Returns the number of weeks deleted.
    /// </summary>
    public async Task<int> DeleteHospitalWeeksAsync(string slug, CancellationToken ct)
    {
        var h = await HospitalAsync(slug, ct);
        var ids = await db.KpiWeeks.Where(w => w.HospitalId == h.Id).Select(w => w.Id).ToListAsync(ct);
        if (ids.Count == 0) return 0;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.KpiAdmissionRows.Where(r => ids.Contains(r.WeekId)).ExecuteDeleteAsync(ct);
            await db.KpiApprovalRows.Where(r => ids.Contains(r.WeekId)).ExecuteDeleteAsync(ct);
            await db.KpiCancellationRows.Where(r => ids.Contains(r.WeekId)).ExecuteDeleteAsync(ct);
            await db.KpiSsiRows.Where(r => ids.Contains(r.WeekId)).ExecuteDeleteAsync(ct);
            await db.KpiWeeks.Where(w => w.HospitalId == h.Id).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        foreach (var id in ids)
        {
            var dir = Path.Combine(paths.Uploads, id.ToString());
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        db.ChangeTracker.Clear();
        return ids.Count;
    }

    /// <summary>The week's stored result as JSON (calculated when something changed), for the dashboards.</summary>
    public async Task<string> ResultJsonAsync(Guid id, CancellationToken ct)
    {
        var week = await db.KpiWeeks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
        if (!string.IsNullOrEmpty(week.ResultJson) && week.CalcVersion >= KpiCalculator.Version
            && (week.Imported || (week.CodedKpisJson is not null) == (await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine))) return week.ResultJson;
        return JsonSerializer.Serialize((await RecalculateHospitalAsync(week.HospitalId, ct))[id], Json);
    }

    private async Task<KpiWeekResult> ResultAsync(Guid id, CancellationToken ct) =>
        JsonSerializer.Deserialize<KpiWeekResult>(await ResultJsonAsync(id, ct), Json) ?? throw AppError.NotFound("The week");

    /// <summary>The week's output workbook (.xlsx): KPI Ref with the weekly comparison, the dashboards, the lists, trends up to this week, data checks, and the three input tabs.</summary>
    public async Task<(byte[] Content, string FileName)> ExportAsync(Guid id, CancellationToken ct)
    {
        var result = await ResultAsync(id, ct);
        var inputs = new KpiExcelExport.Inputs(
            await db.KpiAdmissionRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct),
            await db.KpiApprovalRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct),
            await db.KpiCancellationRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct),
            await db.KpiSsiRows.AsNoTracking().Where(x => x.WeekId == id).OrderBy(x => x.RowNo).ToListAsync(ct));
        var bytes = KpiExcelExport.Build(result, await ComparisonAsync(id, ct), await TrendsAsync(result.Week.Hospital.Slug, ct), inputs,
            await KpiFormulaService.GroupNamesAsync(db, ct));
        return (bytes, $"OR Performance - {result.Week.Hospital.Name} - {SafeName(result.Week.Title)}.xlsx");
    }

    /// <summary>The group overview of one week as a workbook.</summary>
    public async Task<(byte[] Content, string FileName)> GroupExportAsync(DateTime? weekStart, CancellationToken ct)
    {
        var g = await GroupAsync(weekStart, ct);
        if (g.WeekStart is null) throw AppError.NotFound("A week");
        return (KpiExcelExport.BuildGroup(g, await KpiFormulaService.GroupNamesAsync(db, ct)), $"OR Performance - Group - {g.WeekStart}.xlsx");
    }

    private static string SafeName(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '-' : c)).Trim();

    /// <summary>One of the week's uploaded files, as it was uploaded.</summary>
    public async Task<(string Path, string FileName)> FileAsync(Guid id, string kind, CancellationToken ct)
    {
        if (!Kinds.Contains(kind)) throw AppError.Invalid($"Unknown file kind {kind}.");
        var week = await db.KpiWeeks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
        var name = kind switch { Admissions => week.AdmissionFile, Approvals => week.ApprovalFile, Ssi => week.SsiFile, _ => week.CancellationFile };
        var dir = Path.Combine(paths.Uploads, id.ToString());
        var path = Directory.Exists(dir) ? Directory.GetFiles(dir, kind + ".*").FirstOrDefault() : null;
        if (name is null || path is null) throw AppError.NotFound("The file");
        return (path, name);
    }

    // ── Comparison, trends and the group ─────────────────────────────────────

    /// <summary>Every KPI: the built-in ones, then those created in the KPI Engine.</summary>
    public async Task<IReadOnlyList<KpiCatalog.Def>> KpisAsync(CancellationToken ct) => KpiCatalog.With(await KpiFormulaStore.CustomKpisAsync(db, ct));

    private sealed record Stored(KpiWeek Week, string Status, Dictionary<string, double?> Kpis, Dictionary<string, KpiAgg> Aggs);

    private async Task<List<Stored>> StoredAsync(Guid? hospitalId, CancellationToken ct)
    {
        var q = db.KpiWeeks.AsNoTracking();
        if (hospitalId is { } hid) q = q.Where(w => w.HospitalId == hid);
        var weeks = await q.ToListAsync(ct);
        if (weeks.Any(w => w.CalcVersion < KpiCalculator.Version))
        {
            foreach (var h in weeks.Where(w => w.CalcVersion < KpiCalculator.Version).Select(w => w.HospitalId).Distinct().ToList()) await RecalculateHospitalAsync(h, ct);
            weeks = await q.ToListAsync(ct);
        }
        return weeks.OrderBy(w => w.WeekStart).ThenBy(w => w.CreatedAt).Select(w => { var m = Metrics(w); return new Stored(w, m.Status, m.Kpis, m.Aggs); }).ToList();
    }

    private static string? Direction(string better, double? change) =>
        change is not { } c || better == "none" ? null : Math.Abs(c) < 1e-9 ? "same" : (better == "higher") == (c > 0) ? "better" : "worse";

    /// <summary>This week against the hospital's previous week: change, direction, the 4-week rolling value and the last 8 weeks.</summary>
    public async Task<KpiWeekComparison> ComparisonAsync(Guid id, CancellationToken ct)
    {
        var week = await db.KpiWeeks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
        var all = await StoredAsync(week.HospitalId, ct);
        var i = all.FindIndex(s => s.Week.Id == id);
        var me = all[i];
        var prev = i > 0 ? all[i - 1] : null;
        var last8 = all.Take(i + 1).TakeLast(8).ToList();
        var window = all.Where(s => s.Week.WeekStart > me.Week.WeekStart.AddDays(-28) && s.Week.WeekStart <= me.Week.WeekStart).ToList();
        var rows = (await KpisAsync(ct)).Select(d =>
        {
            var v = me.Kpis.GetValueOrDefault(d.Code);
            var p = prev?.Kpis.GetValueOrDefault(d.Code);
            double? change = v is { } a && p is { } b ? a - b : null;
            double? rolling = KpiCatalog.IsRolling(d) ? RateOrNull(d, KpiAgg.Combine(d.Agg, window.Select(s => s.Aggs.GetValueOrDefault(d.Code)))) : null;
            return new KpiCompare(d.Code, v, p, change, Direction(d.Better, change), rolling, last8.Select(s => s.Kpis.GetValueOrDefault(d.Code)).ToList());
        }).ToList();
        return new KpiWeekComparison(id, prev is null ? null : new KpiWeekRef(prev.Week.Id, prev.Week.Title), rows);
    }

    private static double? RateOrNull(KpiCatalog.Def d, KpiAgg a) => d.Agg == "rate" && a.Den == 0 ? null : d.Agg == "mean" && a.N == 0 ? null : a.Value;

    public async Task<KpiTrends> TrendsAsync(string? hospital, CancellationToken ct)
    {
        var h = string.IsNullOrWhiteSpace(hospital) ? await db.Hospitals.AsNoTracking().OrderBy(x => x.SortOrder).FirstAsync(ct) : await HospitalAsync(hospital, ct);
        var targets = await TargetsAsync(h.Id, ct);
        var weeks = await StoredAsync(h.Id, ct);
        return new KpiTrends(Ref(h),
            (await KpisAsync(ct)).Select(d => new KpiTrendSeries(d.Code, d.Group, d.Name, d.Unit, d.Better, targets.GetValueOrDefault(d.Code).Baseline, targets.GetValueOrDefault(d.Code).Target)).ToList(),
            weeks.Select(w => new KpiTrendWeek(w.Week.Id, w.Week.Title, w.Week.WeekStart.ToString("yyyy-MM-dd"), w.Kpis)).ToList());
    }

    /// <summary>
    /// Every hospital side by side for one reporting week (the latest when none is given), with the group total: the
    /// hospitals' figures added up (Σ numerators ÷ Σ denominators, not an average of rates), each against its previous week.
    /// </summary>
    public async Task<KpiGroup> GroupAsync(DateTime? weekStart, CancellationToken ct)
    {
        var hospitals = await db.Hospitals.AsNoTracking().OrderBy(h => h.SortOrder).ToListAsync(ct);
        var all = await StoredAsync(null, ct);
        var starts = all.Select(s => s.Week.WeekStart.Date).Distinct().OrderDescending().ToList();
        var start = weekStart is { } ws ? KpiCalculator.Sunday(ws) : starts.FirstOrDefault();
        var groupTargets = await TargetsAsync(null, ct);
        var hospitalTargets = new Dictionary<Guid, IReadOnlyDictionary<string, (double? Baseline, double? Target)>>();
        foreach (var h in hospitals) hospitalTargets[h.Id] = await TargetsAsync(h.Id, ct);
        if (starts.Count == 0) return new KpiGroup(null, null, [], hospitals.Select(h => new KpiGroupHospital(h.Slug, h.Name, null, null, null)).ToList(), []);

        var mine = hospitals.ToDictionary(h => h.Id, h => all.FirstOrDefault(s => s.Week.HospitalId == h.Id && s.Week.WeekStart.Date == start));
        var prev = hospitals.ToDictionary(h => h.Id, h => all.Where(s => s.Week.HospitalId == h.Id && s.Week.WeekStart.Date < start).LastOrDefault());
        string StatusOf(KpiCatalog.Def d, double? v, double? target) =>
            v is null ? "nodata" : target is null || d.Better == "none" ? "none" : (d.Better == "higher" ? v >= target : v <= target) ? "on" : "off";
        int? Basis(KpiCatalog.Def d, KpiAgg? a) => a is null ? null : d.Agg switch { "rate" => (int)a.Den, "mean" => a.N, "median" => a.Samples?.Length ?? 0, _ => (int)a.Sum };

        var rows = (await KpisAsync(ct)).Select(d =>
        {
            var cells = new Dictionary<string, KpiGroupCell>();
            foreach (var h in hospitals)
            {
                var m = mine[h.Id];
                var v = m?.Kpis.GetValueOrDefault(d.Code);
                var p = m is null ? null : prev[h.Id]?.Kpis.GetValueOrDefault(d.Code);
                double? change = v is { } a && p is { } b ? a - b : null;
                var (hb, ht) = hospitalTargets[h.Id].GetValueOrDefault(d.Code);
                cells[h.Slug] = new KpiGroupCell(m?.Week.Id, v, p, change, Direction(d.Better, change), StatusOf(d, v, ht),
                    Basis(d, m?.Aggs.GetValueOrDefault(d.Code)), hb, ht);
            }
            var totalAgg = KpiAgg.Combine(d.Agg, hospitals.Select(h => mine[h.Id]?.Aggs.GetValueOrDefault(d.Code)));
            var prevAgg = KpiAgg.Combine(d.Agg, hospitals.Where(h => mine[h.Id] is not null).Select(h => prev[h.Id]?.Aggs.GetValueOrDefault(d.Code)));
            var tv = RateOrNull(d, totalAgg);
            var pv = hospitals.Any(h => mine[h.Id] is not null && prev[h.Id] is not null) ? RateOrNull(d, prevAgg) : null;
            if (d.Code == "C14" && totalAgg.N == 0) tv = null;
            double? tchange = tv is { } x && pv is { } y ? x - y : null;
            var target = groupTargets.GetValueOrDefault(d.Code).Target;
            var ranked = cells.Where(c => c.Value.Value.HasValue).ToList();
            string? best = null, worst = null;
            if (ranked.Count >= 2 && d.Better != "none")
            {
                var ordered = (d.Better == "higher" ? ranked.OrderByDescending(c => c.Value.Value) : ranked.OrderBy(c => c.Value.Value)).ToList();
                if (ordered[0].Value.Value != ordered[^1].Value.Value) { best = ordered[0].Key; worst = ordered[^1].Key; }
            }
            return new KpiGroupRow(d.Code, d.Group, d.Name, d.Unit, d.Better, target, cells,
                new KpiGroupCell(null, tv, pv, tchange, Direction(d.Better, tchange), StatusOf(d, tv, target), Basis(d, totalAgg),
                    groupTargets.GetValueOrDefault(d.Code).Baseline, target), best, worst, d.Method, d.Source);
        }).ToList();
        return new KpiGroup(start.ToString("yyyy-MM-dd"), start.AddDays(6).ToString("yyyy-MM-dd"), starts.Select(s => s.ToString("yyyy-MM-dd")).ToList(),
            hospitals.Select(h => new KpiGroupHospital(h.Slug, h.Name, mine[h.Id]?.Week.Id, mine[h.Id]?.Week.Title, mine[h.Id]?.Status)).ToList(), rows);
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    /// <summary>The settings, with the targets and roster of one hospital (or the group's targets and the first hospital's roster when none is named).</summary>
    public async Task<KpiSettings> SettingsAsync(string? hospital, CancellationToken ct)
    {
        Hospital? h = string.IsNullOrWhiteSpace(hospital) ? null : await HospitalAsync(hospital, ct);
        var clinics = await db.KpiClinics.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);
        var rows = await db.KpiTargets.AsNoTracking().ToListAsync(ct);
        var group = rows.Where(t => t.HospitalId == null).GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First());
        var own = h is null ? [] : rows.Where(t => t.HospitalId == h.Id).GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First());
        var rosterOf = h?.Id ?? await db.Hospitals.OrderBy(x => x.SortOrder).Select(x => x.Id).FirstAsync(ct);
        var surgeons = await db.KpiSurgeons.AsNoTracking().Where(s => s.HospitalId == rosterOf).OrderBy(s => s.SortOrder).ToListAsync(ct);
        var rules = await db.KpiRejectionRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct);
        var (rejCats, cxCats, cxRules) = await MappingAsync(ct);
        return new KpiSettings(h?.Slug,
            clinics.Where(c => c.List == "A").Select(c => c.Name).ToList(), clinics.Where(c => c.List == "B").Select(c => c.Name).ToList(),
            (await KpisAsync(ct)).Select(d =>
            {
                var g = group.GetValueOrDefault(d.Code);
                if (h is null) return new KpiTargetDto(d.Code, d.Group, d.Name, d.Unit, d.Better, g?.Baseline, g?.Target);
                var o = own.GetValueOrDefault(d.Code);
                return new KpiTargetDto(d.Code, d.Group, d.Name, d.Unit, d.Better, o?.Baseline, o?.Target, g?.Baseline, g?.Target);
            }).ToList(),
            surgeons.Select(s => new KpiSurgeonDto(s.Id, s.DisplayName, s.ReportName, s.EmployeeNo, s.Specialty)).ToList(),
            rules, rejCats, cxCats, cxRules);
    }

    /// <summary>The rejection categories, the cancellation categories and the cancellation reason mapping.</summary>
    private async Task<(List<string> Rejection, List<KpiCategoryDto> Cancellation, List<KpiRuleDto> CancellationRules)> MappingAsync(CancellationToken ct)
    {
        var cats = await db.KpiCategories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);
        var cxRules = await db.KpiCancellationRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct);
        return (cats.Where(c => c.Kind == KpiCatalog.RejectionKind).Select(c => c.Name).ToList(),
            cats.Where(c => c.Kind == KpiCatalog.CancellationKind).Select(c => new KpiCategoryDto(c.Name, c.NoShow)).ToList(), cxRules);
    }

    /// <summary>
    /// Save any of the settings lists (a null list is left as it is), then recalculate. Targets are the group's when no
    /// hospital is named, else that hospital's overrides (blank = the group's applies). The roster is the hospital's.
    /// <paramref name="clinics"/> sets both lists at once (the WDS workbook import).
    /// </summary>
    public async Task<KpiSettings> SaveSettingsAsync(string? hospital, List<string>? clinicsA, List<string>? clinicsB, List<string>? clinics,
        List<KpiTargetDto>? targets, List<KpiSurgeonDto>? surgeons, List<KpiRuleDto>? rules, CancellationToken ct,
        List<string>? rejectionCategories = null, List<KpiCategoryDto>? cancellationCategories = null, List<KpiRuleDto>? cancellationRules = null)
    {
        Hospital? h = string.IsNullOrWhiteSpace(hospital) ? null : await HospitalAsync(hospital, ct);
        List<string>? Names(List<string>? list, string which)
        {
            var names = list?.Select(c => c?.Trim() ?? "").Where(c => c != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names is { Count: 0 }) throw AppError.Invalid($"Keep at least one clinic in {which}.");
            if (names?.Any(n => n.Length > 200) == true) throw AppError.Invalid("A clinic name can be at most 200 characters.");
            return names;
        }
        var a = Names(clinicsA ?? clinics, "list A");
        var b = Names(clinicsB ?? clinics, "list B");
        var (curRej, curCx, curCxRules) = await MappingAsync(ct);
        List<string>? CategoryNames(IEnumerable<string>? names, string what)
        {
            var list = names?.Select(n => n?.Trim() ?? "").ToList();
            if (list is null) return null;
            if (list.Any(n => n == "")) throw AppError.Invalid($"Every {what} category needs a name.");
            if (list.Count == 0) throw AppError.Invalid($"Keep at least one {what} category.");
            if (list.Any(n => n.Length > 100)) throw AppError.Invalid("A category name can be at most 100 characters.");
            if (list.Any(n => string.Equals(n, KpiCatalog.Unclassified, StringComparison.OrdinalIgnoreCase)))
                throw AppError.Invalid($"{KpiCatalog.Unclassified} is built in: it is what a {what} with no category gets.");
            var dup = list.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (dup is not null) throw AppError.Invalid($"The {what} category \"{dup.Key}\" is listed twice.");
            return list;
        }
        var rejCats = CategoryNames(rejectionCategories, "rejection");
        var cxCatNames = CategoryNames(cancellationCategories?.Select(c => c.Name), "cancellation");
        var cxCats = cxCatNames?.Select((n, i) => new KpiCategoryDto(n, cancellationCategories![i].NoShow)).ToList();
        List<KpiRuleDto>? Rules(List<KpiRuleDto>? given, List<string> categories, string what)
        {
            var list = given?.Select(r => new KpiRuleDto(r.Phrase?.Trim() ?? "", r.Category?.Trim() ?? "")).Where(r => r.Phrase != "").ToList();
            if (list is null) return null;
            var allowed = categories.Append(KpiCatalog.Unclassified).ToList();
            list = list.Select(r => r with { Category = allowed.FirstOrDefault(c => string.Equals(c, r.Category, StringComparison.OrdinalIgnoreCase)) ?? r.Category }).ToList();
            var bad = list.FirstOrDefault(r => !allowed.Contains(r.Category));
            if (bad is not null) throw AppError.Invalid($"{what} rule \"{bad.Phrase}\": choose a category ({string.Join(", ", allowed)}).");
            var dup = list.GroupBy(r => KpiCalculator.RemarkKey(r.Phrase)).FirstOrDefault(g => g.Count() > 1);
            if (dup is not null) throw AppError.Invalid($"The phrase \"{dup.First().Phrase}\" is in the {what.ToLowerInvariant()} mapping twice.");
            if (list.Any(r => r.Phrase.Length > 200)) throw AppError.Invalid("A rule's phrase can be at most 200 characters.");
            return list;
        }
        var rejFinal = rejCats ?? curRej;
        var cxFinal = cxCatNames ?? curCx.Select(c => c.Name).ToList();
        // A removed category: its rules (when not sent with it) become Unclassified.
        var ruleList = Rules(rules, rejFinal, "Rejection")
            ?? (rejCats is null ? null : Rules((await db.KpiRejectionRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct))
                .Select(r => rejFinal.Contains(r.Category, StringComparer.OrdinalIgnoreCase) ? r : r with { Category = KpiCatalog.Unclassified }).ToList(), rejFinal, "Rejection"));
        var cxRuleList = Rules(cancellationRules, cxFinal, "Cancellation")
            ?? (cxCatNames is null ? null : Rules(curCxRules.Select(r => cxFinal.Contains(r.Category, StringComparer.OrdinalIgnoreCase) ? r : r with { Category = KpiCatalog.Unclassified }).ToList(), cxFinal, "Cancellation"));
        var surgeonList = surgeons?.Select(s => s with
        {
            DisplayName = s.DisplayName?.Trim() ?? "", ReportName = Blank(s.ReportName), EmployeeNo = Blank(s.EmployeeNo), Specialty = Blank(s.Specialty),
        }).ToList();
        if (surgeonList?.Any(s => s.DisplayName == "") == true) throw AppError.Invalid("Every surgeon needs a name.");
        var rosterOf = h?.Id ?? await db.Hospitals.OrderBy(x => x.SortOrder).Select(x => x.Id).FirstAsync(ct);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            foreach (var (list, names) in new[] { ("A", a), ("B", b) })
            {
                if (names is null) continue;
                await db.KpiClinics.Where(c => c.List == list).ExecuteDeleteAsync(ct);
                db.KpiClinics.AddRange(names.Select((n, i) => new KpiClinic { Id = Guid.NewGuid(), List = list, Name = n, SortOrder = i + 1 }));
            }
            if (targets is not null)
            {
                var hid = h?.Id;
                var existing = await db.KpiTargets.Where(t => t.HospitalId == hid).ToListAsync(ct);
                var codes = (await KpisAsync(ct)).Select(d => d.Code).ToHashSet();
                foreach (var t in targets.Where(t => codes.Contains(t.Code)))
                {
                    var row = existing.FirstOrDefault(e => e.Code == t.Code);
                    if (row is null) db.KpiTargets.Add(row = new KpiTarget { Id = Guid.NewGuid(), Code = t.Code, HospitalId = hid });
                    row.Baseline = t.Baseline;
                    row.Target = t.Target;
                }
            }
            if (surgeonList is not null)
            {
                await db.KpiSurgeons.Where(s => s.HospitalId == rosterOf).ExecuteDeleteAsync(ct);
                db.KpiSurgeons.AddRange(surgeonList.Select((s, i) => new KpiSurgeon
                {
                    Id = Guid.NewGuid(), HospitalId = rosterOf, DisplayName = s.DisplayName, ReportName = s.ReportName, EmployeeNo = s.EmployeeNo, Specialty = s.Specialty, SortOrder = i + 1,
                }));
            }
            if (ruleList is not null)
            {
                await db.KpiRejectionRules.ExecuteDeleteAsync(ct);
                db.KpiRejectionRules.AddRange(ruleList.Select((r, i) => new KpiRejectionRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
            }
            if (rejCats is not null)
            {
                await db.KpiCategories.Where(c => c.Kind == KpiCatalog.RejectionKind).ExecuteDeleteAsync(ct);
                db.KpiCategories.AddRange(rejCats.Select((n, i) => new KpiCategory { Id = Guid.NewGuid(), Kind = KpiCatalog.RejectionKind, Name = n, SortOrder = i + 1 }));
            }
            if (cxCats is not null)
            {
                await db.KpiCategories.Where(c => c.Kind == KpiCatalog.CancellationKind).ExecuteDeleteAsync(ct);
                db.KpiCategories.AddRange(cxCats.Select((c, i) => new KpiCategory { Id = Guid.NewGuid(), Kind = KpiCatalog.CancellationKind, Name = c.Name, NoShow = c.NoShow, SortOrder = i + 1 }));
            }
            if (cxRuleList is not null)
            {
                await db.KpiCancellationRules.ExecuteDeleteAsync(ct);
                db.KpiCancellationRules.AddRange(cxRuleList.Select((r, i) => new KpiCancellationRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        if (h is not null && a is null && b is null && ruleList is null && rejCats is null && cxCats is null && cxRuleList is null) await RecalculateHospitalAsync(h.Id, ct);
        else await RecalculateAllAsync(ct);
        return await SettingsAsync(h?.Slug, ct);
    }

    /// <summary>How much each setting holds, group-wide: what the Delete settings prompt shows.</summary>
    public async Task<KpiSettingsCounts> SettingsCountsAsync(CancellationToken ct) => new(
        await db.KpiClinics.CountAsync(c => c.List == "A", ct),
        await db.KpiClinics.CountAsync(c => c.List == "B", ct),
        await db.KpiTargets.CountAsync(t => t.HospitalId == null && (t.Baseline != null || t.Target != null), ct),
        await db.KpiTargets.CountAsync(t => t.HospitalId != null && (t.Baseline != null || t.Target != null), ct),
        await db.KpiRejectionRules.CountAsync(ct),
        await db.KpiSurgeons.CountAsync(ct),
        await db.KpiCancellationRules.CountAsync(ct));

    /// <summary>
    /// Delete the chosen settings for the whole group, then recalculate every week. The hospitals, their OR capacity, users
    /// and weeks stay. The group's target rows are kept with no values, so the first-start seeding does not put the
    /// defaults back. Returns what was there before.
    /// </summary>
    public async Task<KpiSettingsCounts> ClearSettingsAsync(bool clinics, bool targets, bool rules, bool surgeons, bool cancellationRules, CancellationToken ct)
    {
        var before = await SettingsCountsAsync(ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            if (clinics) await db.KpiClinics.ExecuteDeleteAsync(ct);
            if (targets)
            {
                await db.KpiTargets.Where(t => t.HospitalId != null).ExecuteDeleteAsync(ct);
                await db.KpiTargets.Where(t => t.HospitalId == null)
                    .ExecuteUpdateAsync(u => u.SetProperty(t => t.Baseline, (double?)null).SetProperty(t => t.Target, (double?)null), ct);
            }
            if (rules) await db.KpiRejectionRules.ExecuteDeleteAsync(ct);
            if (surgeons) await db.KpiSurgeons.ExecuteDeleteAsync(ct);
            if (cancellationRules) await db.KpiCancellationRules.ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        await RecalculateAllAsync(ct);
        return before;
    }

    /// <summary>Read the settings a WDS workbook holds, to preview against the current ones. Nothing is saved.</summary>
    public async Task<SettingsImportPreview> PreviewImportAsync(string fileName, Stream content, CancellationToken ct)
    {
        var (f, _) = await BufferAsync(new KpiUpload("settings", fileName, content), ct);
        var rules = await db.KpiRejectionRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct);
        return SettingsImport.Read(fileName, f.Content, rules);
    }

    /// <summary>First start: fill the settings from defaults.json when the database has none. The roster goes to the first hospital.</summary>
    public async Task SeedAsync(CancellationToken ct)
    {
        await KpiFormulaService.SeedGroupsAsync(db, ct);
        await SeedMappingAsync(ct);
        if (await db.KpiClinics.AnyAsync(ct) || await db.KpiTargets.AnyAsync(ct)) return;
        var d = Defaults.Load();
        var first = await db.Hospitals.OrderBy(h => h.SortOrder).Select(h => h.Id).FirstAsync(ct);
        db.KpiClinics.AddRange((d.ClinicsA ?? d.Clinics ?? []).Select((c, i) => new KpiClinic { Id = Guid.NewGuid(), List = "A", Name = c, SortOrder = i + 1 }));
        db.KpiClinics.AddRange((d.ClinicsB ?? d.Clinics ?? []).Select((c, i) => new KpiClinic { Id = Guid.NewGuid(), List = "B", Name = c, SortOrder = i + 1 }));
        db.KpiSurgeons.AddRange(d.Surgeons.Select((x, i) => new KpiSurgeon
        {
            Id = Guid.NewGuid(), HospitalId = first, DisplayName = x.DisplayName, ReportName = x.ReportName, EmployeeNo = x.EmployeeNo, Specialty = x.Specialty, SortOrder = i + 1,
        }));
        db.KpiTargets.AddRange(d.Targets.Select(t => new KpiTarget { Id = Guid.NewGuid(), Code = t.Code, Baseline = t.Baseline, Target = t.Target }));
        db.KpiRejectionRules.AddRange((d.RejectionRules ?? []).Select((r, i) => new KpiRejectionRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Spec v1.1: the categories became editable. When none are stored yet, the rejection categories of the specification
    /// (Policy, Medical, Technical), the reasons of the cancellation form as cancellation categories, and a starting
    /// cancellation reason mapping for free-text reasons.
    /// </summary>
    private async Task SeedMappingAsync(CancellationToken ct)
    {
        if (!await db.KpiCategories.AnyAsync(c => c.Kind == KpiCatalog.RejectionKind, ct))
            db.KpiCategories.AddRange(new[] { "Policy", "Medical", "Technical" }.Select((n, i) => new KpiCategory { Id = Guid.NewGuid(), Kind = KpiCatalog.RejectionKind, Name = n, SortOrder = i + 1 }));
        if (!await db.KpiCategories.AnyAsync(c => c.Kind == KpiCatalog.CancellationKind, ct))
        {
            const string noShow = "Patient no-show / not admitted";
            db.KpiCategories.AddRange(new[] { noShow, "Cancelled by doctor", "Patient condition", "Financial issue", "Others" }
                .Select((n, i) => new KpiCategory { Id = Guid.NewGuid(), Kind = KpiCatalog.CancellationKind, Name = n, NoShow = n == noShow, SortOrder = i + 1 }));
            if (!await db.KpiCancellationRules.AnyAsync(ct))
                db.KpiCancellationRules.AddRange(new (string Phrase, string Category)[]
                {
                    ("NO SHOW", noShow), ("NO-SHOW", noShow), ("NOT ADMITTED", noShow), ("DID NOT COME", noShow), ("DIDN'T COME", noShow),
                    ("BY DOCTOR", "Cancelled by doctor"), ("SURGEON", "Cancelled by doctor"),
                    ("UNFIT", "Patient condition"), ("NOT FIT", "Patient condition"), ("FEVER", "Patient condition"), ("NOT FASTING", "Patient condition"),
                    ("FINANCIAL", "Financial issue"), ("INSURANCE", "Financial issue"), ("APPROVAL", "Financial issue"),
                    // Free-text reasons of the "OR Data request" cancellation tab.
                    ("SICK", "Patient condition"), ("RESPIRATORY", "Patient condition"), ("BLOOD", "Patient condition"), ("RESCHEDULE", "Others"),
                }.Select((r, i) => new KpiCancellationRule { Id = Guid.NewGuid(), Phrase = r.Phrase, Category = r.Category, SortOrder = i + 1 }));
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await AddOrDataRulesAsync(ct);
    }

    /// <summary>
    /// Once, for a database whose rules were seeded before the "OR Data request" tab was read: add its four phrases when the
    /// database lacks them and their category exists. An admin who deletes one later does not get it back.
    /// </summary>
    private async Task AddOrDataRulesAsync(CancellationToken ct)
    {
        const string flag = "cancellationRulesOrData";
        if (await db.KpiEngineSettings.AnyAsync(x => x.Key == flag, ct)) return;
        var rules = await db.KpiCancellationRules.ToListAsync(ct);
        var categories = (await db.KpiCategories.Where(c => c.Kind == KpiCatalog.CancellationKind).Select(c => c.Name).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = rules.Select(r => r.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var (phrase, category) in new[] { ("SICK", "Patient condition"), ("RESPIRATORY", "Patient condition"), ("BLOOD", "Patient condition"), ("RESCHEDULE", "Others") })
            if (rules.Count > 0 && categories.Contains(category) && !rules.Any(r => string.Equals(r.Phrase.Trim(), phrase, StringComparison.OrdinalIgnoreCase)))
                db.KpiCancellationRules.Add(new KpiCancellationRule { Id = Guid.NewGuid(), Phrase = phrase, Category = category, SortOrder = ++order });
        db.KpiEngineSettings.Add(new KpiEngineSetting { Key = flag, Value = "1", UpdatedBy = "system", UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    // ── Calculation ──────────────────────────────────────────────────────────

    public async Task RecalculateAllAsync(CancellationToken ct)
    {
        foreach (var id in await db.Hospitals.Select(h => h.Id).ToListAsync(ct)) await RecalculateHospitalAsync(id, ct);
    }

    /// <summary>
    /// On start: recalculate the hospitals with a result from an older version of the calculation, or from the other calculation
    /// source than Engine settings chooses (a week the KPI Engine calculated keeps the built-in values in CodedKpisJson).
    /// </summary>
    public async Task RecalculateOutdatedAsync(CancellationToken ct)
    {
        var engine = await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine;
        foreach (var id in await db.KpiWeeks
                     .Where(w => w.CalcVersion < KpiCalculator.Version || (!w.Imported && (engine ? w.CodedKpisJson == null : w.CodedKpisJson != null)))
                     .Select(w => w.HospitalId).Distinct().ToListAsync(ct))
            await RecalculateHospitalAsync(id, ct);
    }

    /// <summary>The group's targets, or a hospital's: the group's with the hospital's overrides on top.</summary>
    private async Task<IReadOnlyDictionary<string, (double? Baseline, double? Target)>> TargetsAsync(Guid? hospitalId, CancellationToken ct)
    {
        var rows = await db.KpiTargets.AsNoTracking().ToListAsync(ct);
        var result = rows.Where(t => t.HospitalId == null).GroupBy(t => t.Code).ToDictionary(g => g.Key, g => (g.First().Baseline, g.First().Target));
        if (hospitalId is { } hid)
            foreach (var o in rows.Where(t => t.HospitalId == hid))
            {
                var (b, t) = result.GetValueOrDefault(o.Code);
                result[o.Code] = (o.Baseline ?? b, o.Target ?? t);
            }
        return result;
    }

    /// <summary>Calculate every week of the hospital from its stored rows and keep the results (MetricsJson for lists, ResultJson for dashboards).</summary>
    public async Task<Dictionary<Guid, KpiWeekResult>> RecalculateHospitalAsync(Guid hospitalId, CancellationToken ct)
    {
        var h = await db.Hospitals.AsNoTracking().FirstAsync(x => x.Id == hospitalId, ct);
        var weeks = await db.KpiWeeks.AsNoTracking().Where(w => w.HospitalId == hospitalId).ToListAsync(ct);
        var results = new Dictionary<Guid, KpiWeekResult>();
        if (weeks.Count == 0) return results;
        var cfg = await ConfigAsync(h, ct);
        var ids = weeks.Select(w => w.Id).ToList();
        var startOf = weeks.ToDictionary(w => w.Id, w => w.WeekStart);
        var pool = (await db.KpiAdmissionRows.AsNoTracking().Where(r => ids.Contains(r.WeekId)).OrderBy(r => r.RowNo).ToListAsync(ct))
            .Select(r => AdmRow.From(r, startOf[r.WeekId])).ToList();
        var ssi = (await db.KpiSsiRows.AsNoTracking().Where(r => ids.Contains(r.WeekId)).OrderBy(r => r.RowNo).ToListAsync(ct))
            .Select(r => new SsiRow(r, startOf[r.WeekId])).ToList();
        var byWeek = pool.GroupBy(p => p.Row.WeekId).ToDictionary(g => g.Key, g => g.ToList());
        // Engine settings: with the KPI Engine as the calculation source, the published formulas give the KPI values. The KPIs
        // created in the KPI Engine have no built-in calculation: their published formulas give their values whatever the source.
        var live = await KpiFormulaStore.SourceAsync(db, ct) == KpiFormulaStore.Engine;
        var formulas = live || cfg.Custom is { Count: > 0 } ? await KpiFormulaStore.PublishedAsync(db, ct) : null;
        var applied = formulas is null ? null : live ? formulas.Formulas
            : formulas.Formulas.Where(f => cfg.Custom!.Any(d => string.Equals(d.Code, f.Key, StringComparison.OrdinalIgnoreCase)))
                .ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        var engine = applied is not { Count: > 0 } ? null : new FormulaEngine(formulas!.Datasets, formulas.Parameters, new FormulaHospital(cfg, pool, ssi));
        foreach (var week in weeks)
        {
            KpiWeekResult result;
            string? codedKpis = null;
            if (week.Imported)
            {
                var values = string.IsNullOrEmpty(week.ImportedValuesJson) ? [] : JsonSerializer.Deserialize<Dictionary<string, double?>>(week.ImportedValuesJson, Json) ?? [];
                result = KpiCalculator.Imported(week, cfg, values);
            }
            else
            {
                var approvals = await db.KpiApprovalRows.AsNoTracking().Where(r => r.WeekId == week.Id).OrderBy(r => r.RowNo).ToListAsync(ct);
                var cancellations = await db.KpiCancellationRows.AsNoTracking().Where(r => r.WeekId == week.Id).OrderBy(r => r.RowNo).ToListAsync(ct);
                result = KpiCalculator.Calculate(week, byWeek.GetValueOrDefault(week.Id) ?? [], pool, ssi, approvals, cancellations, Entries(week), cfg);
                if (live) codedKpis = JsonSerializer.Serialize(result.Kpis, Json);
                if (engine is not null)
                    result = WithFormulas(result, engine.Week(new FormulaWeekInputs(week, byWeek.GetValueOrDefault(week.Id) ?? [], approvals, cancellations, Entries(week))),
                        applied!, cfg);
            }
            var metrics = JsonSerializer.Serialize(new
            {
                status = result.Week.Status, kpis = result.Week.Kpis,
                aggs = result.Kpis.ToDictionary(k => k.Code, k => k.Agg),
            }, Json);
            var full = JsonSerializer.Serialize(result, Json);
            await db.KpiWeeks.Where(w => w.Id == week.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.MetricsJson, metrics).SetProperty(w => w.ResultJson, full)
                .SetProperty(w => w.CodedKpisJson, codedKpis).SetProperty(w => w.CalcVersion, KpiCalculator.Version), ct);
            results[week.Id] = result;
        }
        return results;
    }

    /// <summary>
    /// The week's KPI values from the KPI Engine's published formulas, in place of the built-in ones. Everything else (the
    /// dashboards' tables and the data checks) stays as the built-in calculation gave it. A formula that fails on the week keeps
    /// the built-in value, and the data checks say so; a KPI without a measuring formula (not measured) keeps it too.
    /// </summary>
    public static KpiWeekResult WithFormulas(KpiWeekResult coded, FormulaWeek ctx, IReadOnlyDictionary<string, FormulaDef> formulas, KpiCalculator.Config cfg)
    {
        var aggs = coded.Kpis.ToDictionary(k => k.Code, k => (k.Agg, k.Detail));
        var failed = new List<string>();
        foreach (var k in coded.Kpis)
        {
            if (!formulas.TryGetValue(k.Code, out var f) || f.Mode == FormulaOps.NotMeasured) continue;
            try
            {
                var o = ctx.Evaluate(f);
                var basis = o.Agg.Kind switch { "rate" => (int)Math.Round(o.Agg.Den), "mean" => o.Agg.N, "median" => o.Agg.Samples?.Length ?? 0, _ => (int)o.Agg.Sum };
                var same = (o.Value is null ? k.Value is null : k.Value is not null && Math.Abs(o.Value.Value - k.Value.Value) <= 1e-9 * Math.Max(1, Math.Abs(k.Value.Value)))
                    && basis == k.Basis;
                aggs[k.Code] = (o.Agg, o.Detail ?? (same ? k.Detail : DefaultDetail(o.Agg)));
            }
            catch (Exception e) when (e is not OperationCanceledException) { failed.Add($"{k.Code}: {e.Message}"); }
        }
        var values = KpiCalculator.Values(cfg, aggs);
        var checks = coded.Checks;
        if (failed.Count > 0)
            checks = [.. checks, new KpiCheck("KPI Engine formulas", $"{failed.Count} could not be calculated: built-in value used (no value for a KPI created in the KPI Engine)", "LOOK", string.Join(" · ", failed))];
        return coded with { Week = coded.Week with { Kpis = values.ToDictionary(v => v.Code, v => v.Value) }, Kpis = values, Checks = checks };
    }

    /// <summary>The detail line of a formula without its own detail template.</summary>
    private static string? DefaultDetail(KpiAgg a) => a.Kind switch
    {
        "rate" => $"{a.Num:N0} of {a.Den:N0}",
        "mean" => $"{a.N:N0} values",
        "median" => $"{a.Samples?.Length ?? 0:N0} values",
        _ => null,
    };

    /// <summary>The week's built-in KPI values, whichever calculation gave its result (see CodedKpisJson).</summary>
    public async Task<List<KpiValue>> CodedKpisAsync(Guid id, CancellationToken ct)
    {
        var json = await ResultJsonAsync(id, ct);
        var coded = await db.KpiWeeks.AsNoTracking().Where(w => w.Id == id).Select(w => w.CodedKpisJson).FirstOrDefaultAsync(ct);
        return coded is not null ? JsonSerializer.Deserialize<List<KpiValue>>(coded, Json) ?? []
            : JsonSerializer.Deserialize<KpiWeekResult>(json, Json)?.Kpis ?? [];
    }

    public static KpiWeekEntries Entries(KpiWeek w) =>
        string.IsNullOrEmpty(w.EntriesJson) ? new KpiWeekEntries(null, null) : JsonSerializer.Deserialize<KpiWeekEntries>(w.EntriesJson, Json) ?? new KpiWeekEntries(null, null);

    private static (string Status, Dictionary<string, double?> Kpis, Dictionary<string, KpiAgg> Aggs) Metrics(KpiWeek w)
    {
        if (string.IsNullOrEmpty(w.MetricsJson)) return ("", [], []);
        using var doc = JsonDocument.Parse(w.MetricsJson);
        var status = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        var kpis = new Dictionary<string, double?>();
        if (doc.RootElement.TryGetProperty("kpis", out var k))
            foreach (var prop in k.EnumerateObject()) kpis[prop.Name] = prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetDouble() : null;
        var aggs = doc.RootElement.TryGetProperty("aggs", out var a) ? a.Deserialize<Dictionary<string, KpiAgg>>(Json) ?? [] : [];
        return (status, kpis, aggs);
    }

    public async Task<KpiCalculator.Config> ConfigAsync(Hospital h, CancellationToken ct)
    {
        var clinics = await db.KpiClinics.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);
        var surgeons = await db.KpiSurgeons.AsNoTracking().Where(s => s.HospitalId == h.Id).OrderBy(s => s.SortOrder).ToListAsync(ct);
        var rules = await db.KpiRejectionRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new KpiRuleDto(r.Phrase, r.Category)).ToListAsync(ct);
        var (rejCats, cxCats, cxRules) = await MappingAsync(ct);
        return new KpiCalculator.Config(Ref(h), clinics.Where(c => c.List == "A").Select(c => c.Name).ToList(), clinics.Where(c => c.List == "B").Select(c => c.Name).ToList(),
            surgeons, await TargetsAsync(h.Id, ct), rules, new KpiCalculator.Ops(h.CapacityHours),
            rejCats, cxCats, cxRules, await KpiFormulaStore.CustomKpisAsync(db, ct));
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

    public sealed record Parsed(List<KpiAdmissionRow>? Admissions, List<KpiApprovalRow>? Approvals, List<KpiCancellationRow>? Cancellations, List<KpiSsiRow>? Ssi = null);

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
                Ssi => new Parsed(null, null, null, ParseSsi(f.FileName, sheets)),
                _ => new Parsed(null, null, ParseCancellations(sheets, KpiDateFormat.Parse(f.DateFormat))),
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
        var (no, status, type, date, pid, clinic, doctor, company, remark, req) = (Getter(t, "ApprovalNo"), Getter(t, "ApprovalStatus"), Getter(t, "ApprovalType"),
            Getter(t, "ApprovalDate"), Getter(t, "PatientId"), Getter(t, "Clinic Name"), Getter(t, "Doctor Name"), Getter(t, "Company Name"), Getter(t, "Last Remark"),
            Getter(t, "AdmissionRequestNo"));
        // The report's second sheet, when it has one: the rejection reason Category of each AdmissionRequestNo.
        var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (KpiFileReader.FindTable(sheets.Where(s => s.Name != t.Sheet).ToList(), ["AdmissionRequestNo", "Category"]) is { } rt)
        {
            var (rno, rcat) = (Getter(rt, "AdmissionRequestNo"), Getter(rt, "Category"));
            foreach (var r in rt.Rows)
                if (KpiFileReader.Text(rno(r)) is { } k && KpiFileReader.Text(rcat(r)) is { } c && !reasons.ContainsKey(k)) reasons[k] = Cut(c, 200)!;
        }
        return t.Rows.Select((r, i) => new KpiApprovalRow
        {
            Id = Guid.NewGuid(), RowNo = i + 1,
            ApprovalNo = Cut(KpiFileReader.Text(no(r)), 200), ApprovalStatus = Cut(KpiFileReader.Text(status(r)), 200), ApprovalType = Cut(KpiFileReader.Text(type(r)), 200),
            ApprovalDate = KpiFileReader.Date(date(r)), PatientId = Cut(KpiFileReader.Text(pid(r)), 200), ClinicName = Cut(KpiFileReader.Text(clinic(r)), 200),
            DoctorName = Cut(KpiFileReader.Text(doctor(r)), 200), CompanyName = Cut(KpiFileReader.Text(company(r)), 200), LastRemark = KpiFileReader.Text(remark(r)),
            ReasonCategory = KpiFileReader.Text(req(r)) is { } k && reasons.TryGetValue(k, out var c) ? c : null,
            RowJson = RowJson(t, r),
        }).ToList();
    }

    /// <summary>Where a cancellation list sits: its sheet, its header row and the column of each header (upper case, spaces collapsed).</summary>
    private sealed record CancellationLayout(KpiSheet Sheet, int HeaderRow, bool OrData, Dictionary<string, int> Cols)
    {
        /// <summary>The first header that is, or contains every one of, the given words; -1 when none.</summary>
        public int Col(params string[] words) =>
            Cols.TryGetValue(words[0], out var exact) && words.Length == 1 ? exact
            : Cols.Where(c => words.All(w => c.Key.Contains(w, StringComparison.Ordinal))).Select(c => c.Value).DefaultIfEmpty(-1).First();
    }

    private static string HeaderKey(object? v) => KpiCalculator.Norm(KpiFileReader.Text(v));

    /// <summary>
    /// The cancellation list of a file, in either layout: a DATE header in the first 15 rows of a sheet, in any column.
    /// With FILE NUMBER and a Canceled Reason beside it, the "OR Data request" layout (tab "Source5 (Cancelation Same day)");
    /// with DATE in column A, the hospital cancellation form. Null when neither is found.
    /// </summary>
    private static CancellationLayout? FindCancellationLayout(List<KpiSheet> sheets)
    {
        CancellationLayout? form = null;
        foreach (var sheet in sheets)
            for (var i = 0; i < Math.Min(15, sheet.Rows.Count); i++)
            {
                var row = sheet.Rows[i];
                var at = Array.FindIndex(row, v => HeaderKey(v) == "DATE");
                if (at < 0) continue;
                var cols = new Dictionary<string, int>(StringComparer.Ordinal);
                for (var c = at; c < row.Length; c++) if (HeaderKey(row[c]) is { Length: > 0 } h) cols.TryAdd(h, c);
                var layout = new CancellationLayout(sheet, i, false, cols);
                if (cols.ContainsKey("FILE NUMBER") && layout.Col("CANCEL", "REASON") >= 0) return layout with { OrData = true };
                if (at == 0) form ??= layout;
                break;
            }
        return form;
    }

    /// <summary>
    /// The same-day cancellations of a file, in either of two layouts (found by <see cref="FindCancellationLayout"/>):
    /// <list type="bullet">
    /// <item>The hospital cancellation form, read by position as in the workbook: A date, B patient name, C patient ID, D surgeon,
    /// E procedure, G specify reason, H cancellation reason, I rescheduled. Heading rows (above the DATE header) are skipped.</item>
    /// <item>The "OR Data request" workbook's cancellation tab, read by header name: DATE, FILE NUMBER (the patient ID; no name),
    /// SURGEON, SPECIALITY · PROCEDURE CODE, Canceled Reason (free text, categorised by the reason mapping), Status and
    /// Reschdule Data. Rescheduled is Yes when a reschedule date is given or the status is Done / Rebook, else No.</item>
    /// </list>
    /// Dates written as text are read with <paramref name="dateFormat"/> (dmy or mdy); the note says when one is ambiguous or fits only the other format.
    /// </summary>
    public static List<KpiCancellationRow> ParseCancellations(List<KpiSheet> sheets, string dateFormat = KpiDateFormat.DayFirst)
    {
        var layout = FindCancellationLayout(sheets);
        if (layout is { OrData: true }) return ParseOrDataCancellations(layout, dateFormat);
        var sheet = layout?.Sheet ?? sheets.FirstOrDefault(s => s.Rows.Any(r => r.Length >= 2 && KpiFileReader.Text(r[1]) is not null)) ?? sheets.First();
        var rows = sheet.Rows;
        var header = layout?.HeaderRow ?? -1;
        object? At(object?[] r, int col) => col < r.Length ? r[col] : null;
        return rows.Skip(header + 1)
            .Where(r => KpiFileReader.Text(At(r, 1)) is not null)
            .Select((r, i) => (r, i, d: KpiDateFormat.Read(At(r, 0), dateFormat)))
            .Select(x => (x.i, x.d, r: x.r))
            .Select(x => new KpiCancellationRow
            {
                Id = Guid.NewGuid(), RowNo = x.i + 1, DateNote = x.d.Note is "ambiguous" or "other-format" ? x.d.Note : null,
                DateText = Cut(KpiFileReader.Text(At(x.r, 0)), 200), CancelledOn = x.d.Date,
                PatientName = Cut(KpiFileReader.Text(At(x.r, 1)), 200), PatientId = Cut(KpiFileReader.Text(At(x.r, 2)), 200), Surgeon = Cut(KpiFileReader.Text(At(x.r, 3)), 200),
                ProcedureName = Cut(KpiFileReader.Text(At(x.r, 4)), 200), SpecifyReason = KpiFileReader.Text(At(x.r, 6)),
                Reason = Cut(KpiFileReader.Text(At(x.r, 7)), 200), Rescheduled = Cut(KpiFileReader.Text(At(x.r, 8)), 200),
            }).ToList();
    }

    /// <summary>The "OR Data request" cancellation tab, by header name. Rows with neither a file number nor a reason (the source note below) are left out.</summary>
    private static List<KpiCancellationRow> ParseOrDataCancellations(CancellationLayout t, string dateFormat)
    {
        var (date, file, surgeon, code, specialty, reason, status, resched) = (t.Col("DATE"), t.Col("FILE NUMBER"), t.Col("SURGEON"), t.Col("PROCEDURE"),
            t.Col("SPECIAL"), t.Col("CANCEL", "REASON"), t.Col("STATUS"), t.Col("RESCH"));
        object? At(object?[] r, int col) => col >= 0 && col < r.Length ? r[col] : null;
        string? T(object?[] r, int col) => Blank(KpiFileReader.Text(At(r, col)));
        return t.Sheet.Rows.Skip(t.HeaderRow + 1)
            .Where(r => T(r, file) is not null || T(r, reason) is not null)
            .Select((r, i) =>
            {
                var d = KpiDateFormat.Read(At(r, date), dateFormat);
                var again = KpiDateFormat.Read(At(r, resched), dateFormat).Date;
                var st = T(r, status);
                var rescheduled = again is not null || KpiCalculator.Norm(st) is "DONE" or "REBOOK" or "REBOOKED" or "RESCHEDULED";
                var note = string.Join(" · ", new[] { st is null ? null : "Status: " + st, again is { } a ? "rescheduled to " + a.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null }
                    .Where(x => x is not null));
                return new KpiCancellationRow
                {
                    Id = Guid.NewGuid(), RowNo = i + 1, DateNote = d.Note is "ambiguous" or "other-format" ? d.Note : null,
                    DateText = Cut(KpiFileReader.Text(At(r, date)), 200), CancelledOn = d.Date,
                    PatientId = Cut(T(r, file), 200), Surgeon = Cut(T(r, surgeon), 200),
                    ProcedureName = Cut(string.Join(" · ", new[] { T(r, specialty), T(r, code) }.Where(x => x is not null)) is { Length: > 0 } p ? p : null, 200),
                    Reason = Cut(T(r, reason), 200), SpecifyReason = note == "" ? null : note, Rescheduled = rescheduled ? "Yes" : "No",
                };
            }).ToList();
    }

    /// <summary>A row of the SSI report: a record ID, a surgery date (Excel date) in column B and Hold / Deleted in column J.</summary>
    private static bool IsSsiRow(object?[] r) =>
        r.Length >= 30 && KpiFileReader.Text(r[0]) is not null && r[1] is DateTime or double { } && KpiFileReader.Date(r[1]) is not null
        && KpiCalculator.Norm(KpiFileReader.Text(r[9])) is "HOLD" or "DELETED";

    /// <summary>The sheet holding the SSI report: most of its first non-blank rows are SSI rows.</summary>
    private static KpiSheet? SsiSheet(List<KpiSheet> sheets) => sheets.FirstOrDefault(s =>
    {
        var rows = s.Rows.Where(r => r.Any(v => KpiFileReader.Text(v) is not null)).Take(30).ToList();
        return rows.Count > 0 && rows.Count(IsSsiRow) * 2 >= rows.Count;
    });

    /// <summary>
    /// The SSI report (surgical safety records), read by position: the HIS export has no header row. A record ID, B surgery date,
    /// C patient ID, D AdmissionNo, E OTReservationID, F OR room, G procedure code, H procedure, I specialty, J status (Hold / Deleted),
    /// O surgeon, Q anaesthetist, V room in, X room out, AA anaesthesia start, AB anaesthesia end, AC operation start, AD operation end (HHMM).
    /// Rows that are not SSI rows (a header or a total line) are skipped.
    /// </summary>
    public static List<KpiSsiRow> ParseSsi(string fileName, List<KpiSheet> sheets)
    {
        var sheet = SsiSheet(sheets)
            ?? throw new KpiFileException($"{fileName} is not an SSI report: no rows with a record ID, a surgery date in column B and Hold / Deleted in column J.");
        string? T(object?[] r, int c, int max = 200) => c < r.Length ? Cut(KpiFileReader.Text(r[c]), max) : null;
        // Times: HHMM in V / X; the HH:MM copy in W / Y when V / X is blank.
        string? Time(object?[] r, int c, int alt = -1) => T(r, c, 20) ?? (alt >= 0 ? T(r, alt, 20) : null);
        return sheet.Rows.Where(IsSsiRow).Select((r, i) => new KpiSsiRow
        {
            Id = Guid.NewGuid(), RowNo = i + 1,
            SsiId = T(r, 0), SurgeryDate = KpiFileReader.Date(r[1])?.Date, PatientId = T(r, 2), AdmissionNo = T(r, 3), OtReservationId = T(r, 4),
            OrRoom = T(r, 5), ProcedureCode = T(r, 6), ProcedureName = T(r, 7), Specialty = T(r, 8), Status = T(r, 9), Surgeon = T(r, 14), Anaesthetist = T(r, 16),
            RoomIn = Time(r, 21, 22), RoomOut = Time(r, 23, 24), AnaesthesiaStart = Time(r, 26), AnaesthesiaEnd = Time(r, 27),
            OperationStart = Time(r, 28), OperationEnd = Time(r, 29),
            RowJson = JsonSerializer.Serialize(Enumerable.Range(0, r.Length).ToDictionary(Letter, c => KpiFileReader.Text(r[c]))),
        }).ToList();
    }

    /// <summary>0 → A, 25 → Z, 26 → AA.</summary>
    private static string Letter(int c) => c < 26 ? ((char)('A' + c)).ToString() : Letter(c / 26 - 1) + (char)('A' + c % 26);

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
            case Ssi:
                await db.KpiSsiRows.Where(r => r.WeekId == id).ExecuteDeleteAsync(ct);
                foreach (var r in rows.Ssi!) r.WeekId = id;
                db.KpiSsiRows.AddRange(rows.Ssi!);
                week.SsiFile = Cut(f.FileName, 200); week.SsiRows = rows.Ssi!.Count;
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

    /// <summary>The hospital (slug) of a week and who added it: what the access checks need.</summary>
    public async Task<(string Hospital, string CreatedBy)> WeekOwnerAsync(Guid id, CancellationToken ct)
    {
        var x = await db.KpiWeeks.AsNoTracking().Where(w => w.Id == id)
            .Join(db.Hospitals, w => w.HospitalId, h => h.Id, (w, h) => new { h.Slug, w.CreatedBy }).FirstOrDefaultAsync(ct)
            ?? throw AppError.NotFound("The week");
        return (x.Slug, x.CreatedBy);
    }

    private async Task<KpiWeek> WeekAsync(Guid id, CancellationToken ct) =>
        await db.KpiWeeks.FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw AppError.NotFound("The week");
}

/// <summary>The settings shipped with the app (Kpi/defaults.json, embedded): used on the first start. Clinics fills both lists when ClinicsA / ClinicsB are absent.</summary>
public sealed record Defaults(List<string>? Clinics, List<string>? ClinicsA, List<string>? ClinicsB, List<Defaults.TargetRow> Targets, List<Defaults.Surgeon> Surgeons,
    List<KpiRuleDto>? RejectionRules)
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
