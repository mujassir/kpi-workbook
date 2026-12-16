using System.Globalization;
using KpiWorkbook.Api.Data;
using KpiWorkbook.SyncData;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.HisSync;

/// <summary>A change to the whole sync's settings: null leaves a setting as it is.</summary>
public sealed record SyncControlEdit(string? Mode, DateTime? PausedUntil, bool? ClearPausedUntil, string? Reason, bool? ApplyToDashboards,
    int? CurrentWeekMinutes, int? RecentWeeks, string? RecentWeeksAt, int? BackfillWeeks, int? BackfillFromHour, int? BackfillToHour,
    bool? BackfillAnyTime, int? MaxParallelHospitals, string? ChangeReason);

public sealed record SyncHospitalAdd(string ProjectId, string Hospital);

public sealed record SyncSourceSwitches(bool? Admissions, bool? Approvals, bool? Cancellations, bool? Ssi);

public sealed record SyncHospitalEdit(string? Hospital, bool? Enabled, string? Mode, DateTime? PausedUntil, string? Reason, SyncSourceSwitches? Sources,
    bool? ApplyToDashboards, DateTime? BackfillFrom, bool? ClearBackfillFrom, string? ChangeReason);

public sealed record SyncSourceEdit(bool? Enabled, int? CommandTimeoutSec, string? ChangeReason);

public sealed record SyncRequestAdd(string Kind, string? Hospital, string? Source, DateTime? FromWeek, DateTime? ToWeek);

/// <summary>
/// The group admin's changes to the HIS sync: settings, the hospitals to sync and one-off requests. Each change is checked
/// against its range and written with its change-log entries in one save; the worker picks it up on its next tick.
/// </summary>
public sealed class HisSyncControls(SyncDbContext sync, KpiDbContext kpi)
{
    private readonly List<SyncControlLog> _log = [];

    private void Log<T>(string user, string scope, string setting, T old, T value, string? reason)
    {
        if (EqualityComparer<T>.Default.Equals(old, value)) return;
        _log.Add(new SyncControlLog { At = DateTime.UtcNow, UserName = user, Scope = scope, Setting = setting, OldValue = Text(old), NewValue = Text(value), Reason = Cut(reason, 500) });
    }

    private static string? Text(object? v) => v switch
    {
        null => null,
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        bool b => b ? "On" : "Off",
        _ => Cut(Convert.ToString(v, CultureInfo.InvariantCulture), 500),
    };

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    private static void Check(SyncRange r, int? v) { if (v is { } x && r.Check(x) is { } m) throw AppError.Invalid(m); }

    private async Task SaveAsync(CancellationToken ct)
    {
        sync.ControlLog.AddRange(_log);
        await sync.SaveChangesAsync(ct);
        _log.Clear();
    }

    private static string? Reason(string? r)
    {
        var t = string.IsNullOrWhiteSpace(r) ? null : r.Trim();
        if (t is { Length: > SyncLimits.ReasonMax }) throw AppError.Invalid($"Keep the reason to {SyncLimits.ReasonMax} characters.");
        return t;
    }

    private static string Mode(string m, params string[] allowed) =>
        allowed.FirstOrDefault(a => string.Equals(a, m?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw AppError.Invalid($"The mode must be {string.Join(" or ", allowed)}.");

    public async Task<SyncControl> UpdateAsync(string user, SyncControlEdit e, CancellationToken ct)
    {
        var c = await sync.Controls.FirstOrDefaultAsync(x => x.Id == 1, ct) ?? throw AppError.Invalid("The sync service has not started yet: start it once so it creates its settings.");
        var now = DateTime.UtcNow;
        Check(SyncLimits.CurrentWeekMinutes, e.CurrentWeekMinutes);
        Check(SyncLimits.RecentWeeks, e.RecentWeeks);
        Check(SyncLimits.BackfillWeeks, e.BackfillWeeks);
        Check(SyncLimits.Hour, e.BackfillFromHour);
        Check(SyncLimits.Hour, e.BackfillToHour);
        Check(SyncLimits.MaxParallelHospitals, e.MaxParallelHospitals);
        var why = Reason(e.ChangeReason);
        if (e.Mode is not null)
        {
            var mode = Mode(e.Mode, SyncModes.Running, SyncModes.Paused, SyncModes.Stopped);
            var reason = Reason(e.Reason);
            if (mode != SyncModes.Running && e.PausedUntil is { } u && u.ToUniversalTime() <= now) throw AppError.Invalid("\"Until\" must be in the future.");
            var until = mode == SyncModes.Running ? null : e.PausedUntil?.ToUniversalTime();
            Log(user, "global", "Mode", c.Mode, mode, reason ?? why);
            Log(user, "global", "Paused until", c.PausedUntil, until, reason ?? why);
            if (c.Mode != mode || c.PausedUntil != until || mode != SyncModes.Running && reason != c.Reason)
            {
                c.Mode = mode; c.PausedUntil = until; c.Reason = mode == SyncModes.Running ? null : reason;
                c.ModeChangedBy = user; c.ModeChangedAt = now;
            }
        }
        else if (e.ClearPausedUntil == true) { Log(user, "global", "Paused until", c.PausedUntil, null, why); c.PausedUntil = null; }
        if (e.ApplyToDashboards is { } a) { Log(user, "global", "Apply to dashboards", c.ApplyToDashboards, a, why); c.ApplyToDashboards = a; }
        if (e.CurrentWeekMinutes is { } cwm) { Log(user, "global", "Current week every (min)", c.CurrentWeekMinutes, cwm, why); c.CurrentWeekMinutes = cwm; }
        if (e.RecentWeeks is { } rw) { Log(user, "global", "Recent weeks", c.RecentWeeks, rw, why); c.RecentWeeks = rw; }
        if (e.RecentWeeksAt is { } at)
        {
            if (!TimeOnly.TryParseExact(at.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) throw AppError.Invalid("Give the recent weeks time as HH:mm, e.g. 02:00.");
            var m = t.Hour * 60 + t.Minute;
            Log(user, "global", "Recent weeks at", Hhmm(c.RecentWeeksAtMinute), Hhmm(m), why);
            c.RecentWeeksAtMinute = m;
        }
        if (e.BackfillWeeks is { } bw) { Log(user, "global", "Backfill weeks", c.BackfillWeeks, bw, why); c.BackfillWeeks = bw; }
        if (e.BackfillAnyTime == true)
        {
            Log(user, "global", "Backfill window", Window(c), "any time", why);
            c.BackfillFromHour = null; c.BackfillToHour = null;
        }
        else if (e.BackfillFromHour is not null || e.BackfillToHour is not null)
        {
            var from = e.BackfillFromHour ?? c.BackfillFromHour ?? 22;
            var to = e.BackfillToHour ?? c.BackfillToHour ?? 6;
            var old = Window(c);
            c.BackfillFromHour = from; c.BackfillToHour = to;
            Log(user, "global", "Backfill window", old, Window(c), why);
        }
        if (e.MaxParallelHospitals is { } mp) { Log(user, "global", "Max parallel hospitals", c.MaxParallelHospitals, mp, why); c.MaxParallelHospitals = mp; }
        if (_log.Count > 0) { c.UpdatedBy = user; c.UpdatedAt = now; }
        await SaveAsync(ct);
        return c;
    }

    private static string Hhmm(int m) => $"{m / 60:00}:{m % 60:00}";
    private static string Window(SyncControl c) => c.BackfillFromHour is null ? "any time" : $"{c.BackfillFromHour:00}:00–{c.BackfillToHour:00}:00";

    public async Task<SyncControl> ResetAsync(string user, CancellationToken ct)
    {
        var c = await sync.Controls.FirstOrDefaultAsync(x => x.Id == 1, ct) ?? throw AppError.Invalid("The sync service has not started yet.");
        var d = await sync.Controls.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 0, ct) ?? new SyncControl();
        const string why = "Reset to defaults";
        Log(user, "global", "Current week every (min)", c.CurrentWeekMinutes, d.CurrentWeekMinutes, why);
        Log(user, "global", "Recent weeks", c.RecentWeeks, d.RecentWeeks, why);
        Log(user, "global", "Recent weeks at", Hhmm(c.RecentWeeksAtMinute), Hhmm(d.RecentWeeksAtMinute), why);
        Log(user, "global", "Backfill weeks", c.BackfillWeeks, d.BackfillWeeks, why);
        Log(user, "global", "Backfill window", Window(c), Window(d), why);
        Log(user, "global", "Max parallel hospitals", c.MaxParallelHospitals, d.MaxParallelHospitals, why);
        Log(user, "global", "Apply to dashboards", c.ApplyToDashboards, true, why);
        (c.CurrentWeekMinutes, c.RecentWeeks, c.RecentWeeksAtMinute, c.BackfillWeeks, c.BackfillFromHour, c.BackfillToHour, c.MaxParallelHospitals, c.ApplyToDashboards) =
            (d.CurrentWeekMinutes, d.RecentWeeks, d.RecentWeeksAtMinute, d.BackfillWeeks, d.BackfillFromHour, d.BackfillToHour, d.MaxParallelHospitals, true);
        foreach (var s in await sync.SourceControls.ToListAsync(ct))
        {
            Log(user, "source:" + s.Kind, "Enabled", s.Enabled, true, why);
            Log(user, "source:" + s.Kind, "Command timeout (s)", s.CommandTimeoutSec, s.DefaultCommandTimeoutSec, why);
            s.Enabled = true; s.CommandTimeoutSec = s.DefaultCommandTimeoutSec; s.UpdatedBy = user; s.UpdatedAt = DateTime.UtcNow;
        }
        c.UpdatedBy = user; c.UpdatedAt = DateTime.UtcNow;
        await SaveAsync(ct);
        return c;
    }

    private async Task CheckKpiHospitalAsync(string slug, CancellationToken ct)
    {
        if (!await kpi.Hospitals.AsNoTracking().AnyAsync(h => h.Slug == slug, ct)) throw AppError.Invalid($"There is no KPI hospital \"{slug}\".");
    }

    public async Task<SyncHospitalControl> AddHospitalAsync(string user, SyncHospitalAdd a, CancellationToken ct)
    {
        var pid = a.ProjectId?.Trim() ?? "";
        var slug = a.Hospital?.Trim() ?? "";
        if (pid.Length is 0 or > 50) throw AppError.Invalid("Give the HIS ProjectId (at most 50 characters).");
        if (slug.Length == 0) throw AppError.Invalid("Choose the KPI hospital it feeds.");
        await CheckKpiHospitalAsync(slug, ct);
        if (await sync.HospitalControls.AnyAsync(h => h.ProjectId == pid, ct)) throw new AppError(409, $"ProjectId {pid} is already in the hospitals to sync.");
        if (await sync.HospitalControls.AnyAsync(h => h.HospitalSlug == slug, ct)) throw new AppError(409, $"\"{slug}\" is already fed by another HIS project.");
        var now = DateTime.UtcNow;
        // New hospitals start paused: nothing is pulled until the group admin checks the row and resumes it.
        var h = new SyncHospitalControl
        {
            ProjectId = pid, HospitalSlug = slug, Enabled = true, Mode = SyncModes.Paused, Reason = "New: check it, then resume to start its backfill.",
            ModeChangedBy = user, ModeChangedAt = now, CreatedBy = user, CreatedAt = now, UpdatedBy = user, UpdatedAt = now,
        };
        sync.HospitalControls.Add(h);
        _log.Add(new SyncControlLog { At = now, UserName = user, Scope = "hospital:" + pid, Setting = "Added", NewValue = $"ProjectId {pid} → {slug} (paused)" });
        await SaveAsync(ct);
        return h;
    }

    public async Task<SyncHospitalControl> UpdateHospitalAsync(string user, string projectId, SyncHospitalEdit e, CancellationToken ct)
    {
        var h = await sync.HospitalControls.FirstOrDefaultAsync(x => x.ProjectId == projectId, ct) ?? throw AppError.NotFound($"ProjectId {projectId} in the hospitals to sync");
        var scope = "hospital:" + h.ProjectId;
        var now = DateTime.UtcNow;
        var why = Reason(e.ChangeReason);
        if (e.Hospital is { } slug && !string.Equals(slug.Trim(), h.HospitalSlug, StringComparison.Ordinal))
        {
            slug = slug.Trim();
            if (h.Mode != SyncModes.Paused)
                throw AppError.Invalid("Pause the hospital before changing the KPI hospital it feeds.");
            await CheckKpiHospitalAsync(slug, ct);
            if (await sync.HospitalControls.AnyAsync(x => x.HospitalSlug == slug && x.ProjectId != h.ProjectId, ct)) throw new AppError(409, $"\"{slug}\" is already fed by another HIS project.");
            Log(user, scope, "KPI hospital", h.HospitalSlug, slug, why ?? "Weeks already synced stay with the old hospital.");
            h.HospitalSlug = slug;
        }
        if (e.Enabled is { } en) { Log(user, scope, "Enabled", h.Enabled, en, why); h.Enabled = en; }
        if (e.Mode is not null)
        {
            var mode = Mode(e.Mode, SyncModes.Running, SyncModes.Paused);
            var reason = Reason(e.Reason);
            if (mode == SyncModes.Paused && e.PausedUntil is { } u && u.ToUniversalTime() <= now) throw AppError.Invalid("\"Until\" must be in the future.");
            var until = mode == SyncModes.Running ? null : e.PausedUntil?.ToUniversalTime();
            Log(user, scope, "Mode", h.Mode, mode, reason ?? why);
            Log(user, scope, "Paused until", h.PausedUntil, until, reason ?? why);
            if (h.Mode != mode || h.PausedUntil != until || mode == SyncModes.Paused && reason != h.Reason)
            {
                h.Mode = mode; h.PausedUntil = until; h.Reason = mode == SyncModes.Running ? null : reason;
                h.ModeChangedBy = user; h.ModeChangedAt = now;
            }
        }
        if (e.Sources is { } s)
        {
            if (s.Admissions is { } x1) { Log(user, scope, "Admissions", h.AdmissionsOn, x1, why); h.AdmissionsOn = x1; }
            if (s.Approvals is { } x2) { Log(user, scope, "Approval Desk", h.ApprovalsOn, x2, why); h.ApprovalsOn = x2; }
            if (s.Cancellations is { } x3) { Log(user, scope, "Cancellations", h.CancellationsOn, x3, why); h.CancellationsOn = x3; }
            if (s.Ssi is { } x4) { Log(user, scope, "SSI", h.SsiOn, x4, why); h.SsiOn = x4; }
        }
        if (e.ApplyToDashboards is { } a) { Log(user, scope, "Apply to dashboards", h.ApplyToDashboards, a, why); h.ApplyToDashboards = a; }
        if (e.ClearBackfillFrom == true) { Log(user, scope, "Backfill from", h.BackfillFrom, null, why); h.BackfillFrom = null; }
        else if (e.BackfillFrom is { } bf)
        {
            var sunday = SyncWeeks.Sunday(bf);
            Log(user, scope, "Backfill from", h.BackfillFrom, sunday, why);
            h.BackfillFrom = sunday;
        }
        if (_log.Count > 0) { h.UpdatedBy = user; h.UpdatedAt = now; }
        await SaveAsync(ct);
        return h;
    }

    public async Task RemoveHospitalAsync(string user, string projectId, CancellationToken ct)
    {
        var h = await sync.HospitalControls.FirstOrDefaultAsync(x => x.ProjectId == projectId, ct) ?? throw AppError.NotFound($"ProjectId {projectId} in the hospitals to sync");
        sync.HospitalControls.Remove(h);
        _log.Add(new SyncControlLog { At = DateTime.UtcNow, UserName = user, Scope = "hospital:" + projectId, Setting = "Removed", OldValue = $"ProjectId {projectId} → {h.HospitalSlug}",
            Reason = "Its synced weeks are kept, and no longer refreshed." });
        await SaveAsync(ct);
    }

    public async Task<SyncSourceControl> UpdateSourceAsync(string user, string kind, SyncSourceEdit e, CancellationToken ct)
    {
        var s = await sync.SourceControls.FirstOrDefaultAsync(x => x.Kind == kind, ct) ?? throw AppError.NotFound($"The report \"{kind}\"");
        Check(SyncLimits.CommandTimeoutSec, e.CommandTimeoutSec);
        var why = Reason(e.ChangeReason);
        if (e.Enabled is { } en) { Log(user, "source:" + kind, "Enabled", s.Enabled, en, why); s.Enabled = en; }
        if (e.CommandTimeoutSec is { } t) { Log(user, "source:" + kind, "Command timeout (s)", s.CommandTimeoutSec, t, why); s.CommandTimeoutSec = t; }
        if (_log.Count > 0) { s.UpdatedBy = user; s.UpdatedAt = DateTime.UtcNow; }
        await SaveAsync(ct);
        return s;
    }

    public async Task<SyncRunRequest> RequestAsync(string user, SyncRequestAdd a, CancellationToken ct)
    {
        var kind = RequestKinds.All.FirstOrDefault(k => k == a.Kind?.Trim()) ?? throw AppError.Invalid($"Unknown request \"{a.Kind}\".");
        if (a.Source is { } src && !SyncSources.All.Contains(src)) throw AppError.Invalid($"Unknown report \"{src}\".");
        if (a.Hospital is { Length: > 0 } slug && !await sync.HospitalControls.AnyAsync(h => h.HospitalSlug == slug, ct))
            throw AppError.Invalid($"\"{slug}\" is not in the hospitals to sync.");
        if (a.FromWeek is { } f && a.ToWeek is { } t && Math.Abs((t - f).TotalDays) > 7 * 156) throw AppError.Invalid("Ask for at most 156 weeks at a time.");
        var r = new SyncRunRequest
        {
            Kind = kind, HospitalSlug = string.IsNullOrWhiteSpace(a.Hospital) ? null : a.Hospital.Trim(), Source = a.Source,
            FromWeek = a.FromWeek is { } fw ? SyncWeeks.Sunday(fw) : null, ToWeek = a.ToWeek is { } tw ? SyncWeeks.Sunday(tw) : null,
            RequestedBy = user, CreatedAt = DateTime.UtcNow,
        };
        sync.RunRequests.Add(r);
        await sync.SaveChangesAsync(ct);
        return r;
    }
}
