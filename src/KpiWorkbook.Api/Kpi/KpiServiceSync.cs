using KpiWorkbook.Api.Data;
using KpiWorkbook.SyncData;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A week pulled from HIS: each report's result sets, as the Excel export's sheets, and their combined hash.</summary>
public sealed record SyncedWeek(DateTime WeekStart, string Hash, IReadOnlyDictionary<string, IReadOnlyList<SyncResultSet>> Sources);

/// <summary>What applying a hospital's synced weeks did.</summary>
public sealed record SyncApplyResult(string Hospital, int Created, int Updated, int Unchanged, List<string> Locked, List<string> Rejected, List<string> Waiting)
{
    public bool Changed => Created + Updated > 0;
}

public sealed partial class KpiService
{
    public const string SyncUser = "HIS sync";

    /// <summary>
    /// A procedure's result sets as the sheets of the Excel file it stands for: a header row of the column names (none for
    /// the SSI report, whose export has none), the Approval Desk's first set as its "All" sheet. The same parsers then read them.
    /// </summary>
    public static List<KpiSheet> SyncSheets(string kind, IReadOnlyList<SyncResultSet> sets) =>
        sets.Select((set, i) =>
        {
            var rows = new List<object?[]>(set.Rows.Count + 1);
            if (SyncContract.HasHeader(kind) || i > 0) rows.Add(set.Columns.Cast<object?>().ToArray());
            rows.AddRange(set.Rows);
            var name = kind == Approvals ? (i == 0 ? "All" : "Rejection reasons") : $"Sheet{i + 1}";
            return new KpiSheet(name, rows);
        }).ToList();

    /// <summary>One report of a synced week read into rows, exactly as the upload reads its file.</summary>
    public static Parsed ParseSynced(string kind, IReadOnlyList<SyncResultSet> sets)
    {
        var label = "HIS " + SyncSources.Label(kind);
        var sheets = SyncSheets(kind, sets);
        var empty = sets.Count == 0 || sets[0].Rows.Count == 0;
        return kind switch
        {
            Admissions => new Parsed(ParseAdmissions(label, sheets), null, null),
            Approvals => new Parsed(null, ParseApprovals(label, sheets), null),
            Ssi => new Parsed(null, null, null, empty ? [] : ParseSsi(label, sheets)),
            Cancellations => new Parsed(null, null, empty ? [] : ParseCancellations(sheets)),
            _ => throw new KpiFileException($"Unknown report {kind}."),
        };
    }

    /// <summary>
    /// Turn a hospital's synced weeks into its KPI weeks, then recalculate the hospital once. A week needs the admission
    /// requests and the Approval Desk report (as an upload does). An uploaded week is left alone (locked); a week of imported
    /// values is replaced; a synced week whose snapshots have not changed is skipped. A week whose data a parser rejects is
    /// skipped with the message, without stopping the others.
    /// </summary>
    public async Task<SyncApplyResult> UpsertSyncedWeeksAsync(string slug, IReadOnlyList<SyncedWeek> weeks, CancellationToken ct)
    {
        var result = new SyncApplyResult(slug, 0, 0, 0, [], [], []);
        var h = await db.Hospitals.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug, ct);
        if (h is null) { result.Rejected.Add($"No KPI hospital \"{slug}\"."); return result; }
        int created = 0, updated = 0, unchanged = 0;
        foreach (var sw in weeks.OrderBy(w => w.WeekStart))
        {
            var start = SyncWeeks.Sunday(sw.WeekStart);
            var title = SyncWeeks.Title(start);
            if (!sw.Sources.ContainsKey(Admissions) || !sw.Sources.ContainsKey(Approvals))
            {
                result.Waiting.Add($"{title}: waiting for the admission requests and the Approval Desk report");
                continue;
            }
            var all = await db.KpiWeeks.Where(w => w.HospitalId == h.Id).ToListAsync(ct);
            var existing = all.Where(w => w.WeekStart.Date == start).OrderBy(w => w.Imported).FirstOrDefault();
            if (existing is { Imported: false } && existing.Origin != KpiOrigins.Sync)
            {
                result.Locked.Add($"{existing.Title} ({start:dd/MM/yyyy}): uploaded by hand");
                continue;
            }
            if (existing is { Imported: false, Origin: KpiOrigins.Sync } && existing.SyncHash == sw.Hash) { unchanged++; continue; }
            // No admission requests in HIS for the week: no KPI week is made for it (a synced week HIS has emptied is updated).
            if (existing is not { Imported: false } && SyncResultSets.RowCount(sw.Sources[Admissions]) == 0) continue;

            List<(KpiUpload File, Parsed Rows)> parsed;
            try
            {
                parsed = sw.Sources.Where(s => Kinds.Contains(s.Key)).OrderBy(s => Array.IndexOf(Kinds, s.Key))
                    .Select(s => (new KpiUpload(s.Key, "HIS · " + SyncSources.Label(s.Key), Stream.Null), ParseSynced(s.Key, s.Value))).ToList();
            }
            catch (KpiFileException e)
            {
                result.Rejected.Add($"{title}: {e.Message}");
                continue;
            }

            var now = DateTime.UtcNow;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            KpiWeek week;
            if (existing is { Imported: false })
            {
                week = existing;
                updated++;
            }
            else
            {
                // A week of imported values on the same dates is replaced, as an upload replaces it.
                if (existing is { Imported: true }) db.KpiWeeks.Remove(existing);
                var taken = all.Where(w => w != existing).Select(w => w.Title.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (taken.Contains(title)) title += " (HIS)";
                week = new KpiWeek
                {
                    Id = Guid.NewGuid(), HospitalId = h.Id, Title = title, WeekStart = start, WeekStartFixed = true, Origin = KpiOrigins.Sync,
                    CreatedBy = SyncUser, CreatedAt = now, UpdatedBy = SyncUser, UpdatedAt = now,
                };
                db.KpiWeeks.Add(week);
                created++;
            }
            foreach (var (f, rows) in parsed) await StoreAsync(week, f, rows, ct);
            week.Origin = KpiOrigins.Sync;
            week.SyncHash = sw.Hash;
            week.SyncedAt = now;
            Touch(week, SyncUser);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
        result = result with { Created = created, Updated = updated, Unchanged = unchanged };
        if (result.Changed) await RecalculateHospitalAsync(h.Id, ct);
        return result;
    }

    /// <summary>Hand an uploaded week to the HIS sync: its next apply replaces the week's rows with HIS's.</summary>
    public async Task<KpiWeekSummary> SwitchToSyncAsync(string user, Guid id, CancellationToken ct)
    {
        var week = await WeekAsync(id, ct);
        if (week.Imported) throw AppError.Invalid("This week holds imported values only: the sync replaces it on its own when HIS has the week.");
        if (week.Origin == KpiOrigins.Sync) throw AppError.Invalid("This week already comes from HIS.");
        week.Origin = KpiOrigins.Sync;
        week.SyncHash = null;
        Touch(week, user);
        await db.SaveChangesAsync(ct);
        var h = await db.Hospitals.AsNoTracking().FirstAsync(x => x.Id == week.HospitalId, ct);
        var m = Metrics(week);
        return KpiCalculator.Summary(week, Ref(h), m.Status, m.Kpis);
    }
}
