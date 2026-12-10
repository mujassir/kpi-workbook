using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// An admission-request row with the columns the KPIs read beyond the stored ones (from its RowJson), and the week
/// whose file it came from (a later file of the same request is fresher).
/// </summary>
public sealed record AdmRow(KpiAdmissionRow Row, DateTime SourceWeek, DateTime? SurgeryDate, string? ProcedureId, string? OtReservationId,
    string? RoomStart, string? RoomEnd, string? OpStart, string? OpEnd, double? ReservedMinutes, string? Surgeon, string? AnaesthesiaResult, string? AdmissionNo)
{
    /// <summary>The day of the surgery: Surgery Date, or the OR reservation's date (the export often leaves Surgery Date blank).</summary>
    public DateTime? CaseDate => SurgeryDate?.Date ?? Row.OrReservationAt?.Date;
    public bool Performed => !string.IsNullOrWhiteSpace(ProcedureId);
    public bool Reserved => !string.IsNullOrWhiteSpace(OtReservationId) || Row.OrReservationAt.HasValue;
    public string CaseKey => !string.IsNullOrWhiteSpace(OtReservationId) ? "R" + OtReservationId!.Trim()
        : !string.IsNullOrWhiteSpace(Row.RequestNo) ? "Q" + Row.RequestNo!.Trim() : "I" + Row.Id;

    public static AdmRow From(KpiAdmissionRow r, DateTime sourceWeek)
    {
        var d = string.IsNullOrEmpty(r.RowJson) ? [] : JsonSerializer.Deserialize<Dictionary<string, string?>>(r.RowJson) ?? [];
        string? G(string h) => d.TryGetValue(h, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        return new AdmRow(r, sourceWeek, KpiFileReader.Date(G("Surgery Date")), G("Procedure ID"), G("OTReservationID"),
            G("Room Time Start"), G("Room Time End"), G("Operation Start Time") ?? r.OperationStart, G("Operation End Time"),
            double.TryParse(G("OR Reservation Duration(MINUTES)"), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : null,
            G("Surgeon Name"), G("Anaesthesia Result"), G("AdmissionNo"));
    }
}

/// <summary>An SSI report row and the week whose upload it came from (a later upload of the same case is fresher).</summary>
public sealed record SsiRow(KpiSsiRow Row, DateTime SourceWeek)
{
    /// <summary>One case = one OTReservationID; else one AdmissionNo on one day; else the row itself.</summary>
    public string CaseKey => !string.IsNullOrWhiteSpace(Row.OtReservationId) ? "R" + Row.OtReservationId!.Trim()
        : !string.IsNullOrWhiteSpace(Row.AdmissionNo) ? $"A{Row.AdmissionNo!.Trim()}@{Row.SurgeryDate:yyyyMMdd}" : "S" + (Row.SsiId ?? Row.Id.ToString());
}

/// <summary>
/// The KPIs of the ORT001 DDS KPI specification v1.1 for one week of one hospital, from the stored rows.
/// Request-dated KPIs use the week's own admissions file. Surgery-dated ones (the cases performed: surgical volume, A9, the
/// intra-op KPIs and the cancellation rate's denominator) use every SSI report of the hospital (the SSI pool), since one report
/// often spans several weeks; when none covers the week, every admissions file of the hospital (the pool), as before.
/// </summary>
public static class KpiCalculator
{
    public const int Version = 3;

    public sealed record Ops(IReadOnlyList<string> Rooms, TimeSpan? SessionStart, TimeSpan? SessionEnd, IReadOnlySet<int> WorkingDays);

    public sealed record Config(KpiHospitalRef Hospital, IReadOnlyList<string> ClinicsA, IReadOnlyList<string> ClinicsB, IReadOnlyList<KpiSurgeon> Surgeons,
        IReadOnlyDictionary<string, (double? Baseline, double? Target)> Targets, IReadOnlyList<KpiRuleDto> RejectionRules, Ops Ops,
        IReadOnlyList<string> RejectionCategories, IReadOnlyList<KpiCategoryDto> CancellationCategories, IReadOnlyList<KpiRuleDto> CancellationRules);

    /// <summary>Text for matching a remark to a rule: invisible characters dropped, spaces collapsed, upper case.</summary>
    public static string RemarkKey(string? s) => s is null ? "" : Norm(Regex.Replace(s, @"[​-‍﻿]", "").Replace(' ', ' '));

    /// <summary>The first rule whose phrase the remark contains; null when none does.</summary>
    public static KpiRuleDto? MatchRule(string? remark, IReadOnlyList<KpiRuleDto> rules)
    {
        var key = RemarkKey(remark);
        if (key == "") return null;
        foreach (var r in rules)
        {
            var phrase = RemarkKey(r.Phrase);
            if (phrase != "" && key.Contains(phrase, StringComparison.Ordinal)) return r;
        }
        return null;
    }

    /// <summary>
    /// The category of a cancellation: the reason chosen on the form when it is a category; else the first rule whose phrase the reason,
    /// then the specify-reason text, contains; else Unclassified. Rule is "form", the matched phrase, or null.
    /// </summary>
    public static (string Category, string? Rule) CancellationCategory(string? reason, string? specify, IReadOnlyList<KpiCategoryDto> categories, IReadOnlyList<KpiRuleDto> rules)
    {
        var exact = categories.FirstOrDefault(c => RemarkKey(c.Name) == RemarkKey(reason) && RemarkKey(reason) != "");
        if (exact is not null) return (exact.Name, "form");
        var valid = rules.Where(r => categories.Any(c => string.Equals(c.Name, r.Category, StringComparison.OrdinalIgnoreCase))).ToList();
        var rule = MatchRule(reason, valid) ?? MatchRule(specify, valid);
        if (rule is null) return (KpiCatalog.Unclassified, null);
        return (categories.First(c => string.Equals(c.Name, rule.Category, StringComparison.OrdinalIgnoreCase)).Name, rule.Phrase);
    }

    /// <summary>The Sunday of the week holding the median of the dates (the automatic reporting week).</summary>
    public static DateTime? AutoWeekStart(IEnumerable<DateTime?> dates)
    {
        var sorted = dates.Where(d => d.HasValue).Select(d => d!.Value.Ticks).Order().ToList();
        if (sorted.Count == 0) return null;
        var mid = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        return Sunday(new DateTime(mid));
    }

    public static DateTime Sunday(DateTime d) => d.Date.AddDays(-(int)d.DayOfWeek);

    public static string Norm(string? s) => s is null ? "" : Regex.Replace(s.Trim(), @"\s+", " ").ToUpperInvariant();

    /// <summary>"3-OB-GYNE" → "OB-GYNE", "459435-NAME" → "NAME": the Approval Desk number prefix removed.</summary>
    public static string StripPrefix(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var m = Regex.Match(s.Trim(), @"^\s*\d+\s*-(.*)$");
        return (m.Success ? m.Groups[1].Value : s).Trim();
    }

    /// <summary>The patient ID with only its last 3 characters shown (exception lists).</summary>
    public static string? Mask(string? id) => string.IsNullOrWhiteSpace(id) ? null : id.Trim().Length <= 3 ? id.Trim() : "•••" + id.Trim()[^3..];

    /// <summary>A clock time from the export: "0825", "825", "08:25", a date-time, or a fraction of a day.</summary>
    public static TimeSpan? Clock(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (s.Length > 8 && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return dt.TimeOfDay;
        var digits = s.Replace(":", "");
        if (Regex.IsMatch(digits, @"^\d{1,4}$"))
        {
            var n = int.Parse(digits, CultureInfo.InvariantCulture);
            var (h, m) = digits.Length <= 2 ? (n, 0) : (n / 100, n % 100);
            return h is >= 0 and <= 24 && m is >= 0 and < 60 ? new TimeSpan(h, m, 0) : null;
        }
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && f is >= 0 and < 1) return TimeSpan.FromMinutes(Math.Round(f * 1440));
        return null;
    }

    /// <summary>A specialty or clinic as written, with non-breaking and repeated spaces made single.</summary>
    public static string Tidy(string? s) => s is null ? "" : Regex.Replace(s.Replace(' ', ' '), @"\s+", " ").Trim();

    private static string D(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    private static double? Ratio(int num, int den) => den == 0 ? null : (double)num / den;
    private static double? Mean(IReadOnlyCollection<double> xs) => xs.Count == 0 ? null : xs.Average();
    private static string F(double? v, string fmt) => v?.ToString(fmt, CultureInfo.InvariantCulture) ?? "—";
    private static string P(double? v) => v is null ? "—" : (v.Value * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    private static string? Origin(string? admittedFrom) => Norm(admittedFrom) switch { "OPD" => "OPD", "ER" => "ER", _ => null };

    /// <summary>
    /// One performed case on the clock: room in, operation start and end, room out (a time earlier than the one before it is the next day),
    /// its OR reservation (start and minutes), its origin (OPD / ER, null = unknown) and its anaesthesia minutes.
    /// </summary>
    private sealed record Case(string Key, string Clinic, string Room, DateTime Date, DateTime? RoomIn, DateTime? OpStart, DateTime? OpEnd, DateTime? RoomOut,
        DateTime? ResStart, double? ReservedMinutes, string? Origin, bool Matched, double? AnaesthesiaMinutes, bool FromSurgeryDate)
    {
        public double? Minutes(DateTime? from, DateTime? to) => from is { } f && to is { } t ? (t - f).TotalMinutes : null;
    }

    private static (DateTime? In, DateTime? OpStart, DateTime? OpEnd, DateTime? Out) OnTheClock(DateTime date, string? roomIn, string? opStart, string? opEnd, string? roomOut)
    {
        DateTime? last = null;
        DateTime? At(string? text)
        {
            if (Clock(text) is not { } t) return null;
            var at = date + t;
            if (last is { } l && at < l) at = at.AddDays(1);
            last = at;
            return at;
        }
        var i = At(roomIn);
        var s = At(opStart);
        var e = At(opEnd);
        var o = At(roomOut);
        return (i, s, e, o);
    }

    private static Case FromAdmissions(AdmRow a, string clinic, DateTime date)
    {
        var (i, s, e, o) = OnTheClock(date, a.RoomStart, a.OpStart, a.OpEnd, a.RoomEnd);
        return new Case(a.CaseKey, clinic, a.Row.OrRoom?.Trim() ?? "", date, i, s, e, o, a.Row.OrReservationAt, a.ReservedMinutes, Origin(a.Row.AdmittedFrom),
            true, null, a.SurgeryDate.HasValue);
    }

    private static Case FromSsi(SsiRow s, AdmRow? a)
    {
        var date = s.Row.SurgeryDate!.Value.Date;
        var (i, os, oe, o) = OnTheClock(date, s.Row.RoomIn, s.Row.OperationStart, s.Row.OperationEnd, s.Row.RoomOut);
        double? anaes = null;
        if (Clock(s.Row.AnaesthesiaStart) is { } x && Clock(s.Row.AnaesthesiaEnd) is { } y)
        {
            var m = (y - x).TotalMinutes;
            if (m < 0) m += 1440;
            if (m is > 0 and <= 720) anaes = m;
        }
        var specialty = Tidy(s.Row.Specialty);
        return new Case(s.CaseKey, specialty == "" ? "(no specialty)" : specialty, s.Row.OrRoom?.Trim() ?? "", date, i, os, oe, o,
            a?.Row.OrReservationAt, a?.ReservedMinutes, a is null ? null : Origin(a.Row.AdmittedFrom), a is not null, anaes, true);
    }

    public static KpiWeekResult Calculate(KpiWeek week, IReadOnlyList<AdmRow> weekRows, IReadOnlyList<AdmRow> pool, IReadOnlyList<SsiRow> ssi,
        IReadOnlyList<KpiApprovalRow> approvals, IReadOnlyList<KpiCancellationRow> cancellations, KpiWeekEntries entries, Config cfg)
    {
        var weekStart = week.WeekStart.Date;
        var weekEnd = weekStart.AddDays(7);
        bool InWeek(DateTime? d) => d.HasValue && d.Value >= weekStart && d.Value < weekEnd;
        var listA = cfg.ClinicsA.GroupBy(Norm).ToDictionary(g => g.Key, g => g.First().Trim());
        var listB = cfg.ClinicsB.GroupBy(c => Norm(StripPrefix(c))).ToDictionary(g => g.Key, g => StripPrefix(g.First()));
        var surgeonByKey = cfg.Surgeons.Where(s => !string.IsNullOrWhiteSpace(s.ReportName)).GroupBy(s => Norm(s.ReportName)).ToDictionary(g => g.Key, g => g.First());
        string DoctorDisplay(string? raw) => surgeonByKey.TryGetValue(Norm(raw), out var s) ? s.DisplayName : (raw?.Trim() ?? "");
        double? Target(string code) => cfg.Targets.GetValueOrDefault(code).Target;
        var aggs = new Dictionary<string, (KpiAgg Agg, string? Detail)>();
        void Put(string code, KpiAgg agg, string? detail = null) => aggs[code] = (agg, detail);

        // ── Admission requests of the week (pulled by AdmissionRequestDate) ─────────
        var withNo = weekRows.Where(r => !string.IsNullOrWhiteSpace(r.Row.RequestNo)).ToList();
        var noNumber = weekRows.Count - withNo.Count;
        var badDate = withNo.Count(r => r.Row.RequestedAt is null);
        var outside = withNo.Count(r => r.Row.RequestedAt is not null && !InWeek(r.Row.RequestedAt));
        var candidates = withNo.Where(r => InWeek(r.Row.RequestedAt) && listA.ContainsKey(Norm(r.Row.ClinicName))).OrderBy(r => r.Row.RowNo).ToList();
        var seen = new HashSet<string>();
        var reqs = candidates.Where(r => seen.Add(r.Row.RequestNo!.Trim())).ToList();
        string ClinicOf(AdmRow r) => listA[Norm(r.Row.ClinicName)];
        var opd = reqs.Where(r => Norm(r.Row.AdmittedFrom) == "OPD").ToList();
        var er = reqs.Where(r => Norm(r.Row.AdmittedFrom) == "ER").ToList();

        // A3 / A4 lead times, A5 reservation, B8 coverage, B5 exceptions, B6 by doctor.
        var toClear = opd.Select(r => (r, d: r.Row.AnaesthesiaClearedAt is { } c && r.Row.RequestedAt is { } q ? (c - q).TotalDays : (double?)null))
            .Where(x => x.d is >= 0).Select(x => (x.r, d: x.d!.Value)).ToList();
        var toRes = opd.Select(r => (r, d: r.Row.OrReservationAt is { } o && r.Row.AnaesthesiaClearedAt is { } c ? (o - c).TotalDays : (double?)null))
            .Where(x => x.d is >= 0).Select(x => (x.r, d: x.d!.Value)).ToList();
        var clearLimit = Target("A3") ?? 1;
        var resLimit = Target("A4") ?? 3;
        var clearDays = toClear.Select(x => x.d).ToList();
        var resDays = toRes.Select(x => x.d).ToList();
        Put("A3", new KpiAgg("mean", Sum: clearDays.Sum(), N: clearDays.Count),
            $"median {F(KpiMath.Median(clearDays), "0.00")} days · {P(Ratio(clearDays.Count(d => d > clearLimit), clearDays.Count))} over {clearLimit:0.##} day(s)");
        Put("A4", new KpiAgg("mean", Sum: resDays.Sum(), N: resDays.Count),
            $"median {F(KpiMath.Median(resDays), "0.00")} days · {P(Ratio(resDays.Count(d => d > resLimit), resDays.Count))} over {resLimit:0.##} day(s)");
        var reserved = opd.Count(r => r.Reserved);
        Put("A5", new KpiAgg("rate", reserved, opd.Count));
        Put("B8", new KpiAgg("rate", clearDays.Count, opd.Count));
        List<KpiLeadCase> Above(List<(AdmRow r, double d)> xs, double limit) => xs.Where(x => x.d > limit).OrderByDescending(x => x.d).ThenBy(x => x.r.Row.RowNo)
            .Select((x, i) => new KpiLeadCase(i + 1, Mask(x.r.Row.PatientId), DoctorDisplay(x.r.Row.RequesterDoctor), ClinicOf(x.r), x.r.Row.RequestNo, x.d)).ToList();
        var doctors = opd.GroupBy(r => Norm(r.Row.RequesterDoctor)).Where(g => g.Key != "")
            .Select(g => (name: DoctorDisplay(g.First().Row.RequesterDoctor), clinic: g.GroupBy(ClinicOf).OrderByDescending(c => c.Count()).First().Key, n: g.Count()))
            .OrderByDescending(x => x.n).ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase)
            .Select((x, i) => new KpiDoctorCount(i + 1, x.name, x.clinic, x.n)).ToList();
        var extraDoctors = opd.Select(r => Norm(r.Row.RequesterDoctor)).Where(n => n != "" && !surgeonByKey.ContainsKey(n)).Distinct().Count();
        List<KpiClinicRequests> ByClinic(List<AdmRow> rs, Func<AdmRow, bool> reached) => rs.GroupBy(ClinicOf)
            .Select(g => new KpiClinicRequests(g.Key, g.Count(), g.Count(reached), Ratio(g.Count(reached), g.Count())))
            .OrderByDescending(c => c.Requests).ThenBy(c => c.Clinic).ToList();

        // D1 volume, D4 request → insurance submission.
        Put("D1", new KpiAgg("count", Sum: reqs.Count), $"OPD {opd.Count:N0} · ER {er.Count:N0}");
        var toInsurer = reqs.Select(r => r.Row.ApprovalRequestedAt is { } a && r.Row.RequestedAt is { } q ? (a - q).TotalHours : (double?)null)
            .Where(h => h is >= 0).Select(h => h!.Value).ToArray();
        Put("D4", new KpiAgg("median", Samples: toInsurer), $"{toInsurer.Length:N0} requests · mean {F(Mean(toInsurer), "0.0")} hours");

        // ── The pool: every admissions file of the hospital, freshest row per request ────────
        AdmRow Freshest(IEnumerable<AdmRow> g) => g.OrderByDescending(p => p.SourceWeek).ThenBy(p => p.Row.RowNo).First();
        var byRequest = pool.Where(p => !string.IsNullOrWhiteSpace(p.Row.RequestNo)).GroupBy(p => p.Row.RequestNo!.Trim()).ToDictionary(g => g.Key, Freshest);

        // A8: ER requests that reached surgery within 14 days.
        bool ReachedSurgery(AdmRow r)
        {
            var latest = byRequest.GetValueOrDefault(r.Row.RequestNo!.Trim()) ?? r;
            if (!latest.Performed && !r.Performed) return false;
            var x = latest.Performed ? latest : r;
            return x.CaseDate is not { } day || r.Row.RequestedAt is not { } q || day <= q.Date.AddDays(14);
        }
        var erReached = er.Count(ReachedSurgery);
        Put("A8", new KpiAgg("rate", erReached, er.Count));

        // D5: requests of the last 30 days cleared for OR booking, still without a reservation or procedure.
        var d5 = byRequest.Values.Where(p => p.Row.RequestedAt is { } q && q >= weekEnd.AddDays(-30) && q < weekEnd && listA.ContainsKey(Norm(p.Row.ClinicName))
                                             && Norm(p.AnaesthesiaResult) == "CONFIRM OR BOOKING").ToList();
        var d5Pending = d5.Count(p => string.IsNullOrWhiteSpace(p.OtReservationId) && !p.Performed);
        Put("D5", new KpiAgg("rate", d5Pending, d5.Count), $"{d5Pending} of {d5.Count} cleared requests of the last 30 days");

        // ── Cases performed in the week (by surgery date) ─────────────────────────
        // The SSI report when one covers the week (from any upload of the hospital: a report often spans several weeks), matched to
        // its admission request for the origin and the OR reservation; else the admissions files, as before the SSI report.
        var byReservation = pool.Where(p => !string.IsNullOrWhiteSpace(p.OtReservationId)).GroupBy(p => p.OtReservationId!.Trim()).ToDictionary(g => g.Key, Freshest);
        var byAdmission = pool.Where(p => !string.IsNullOrWhiteSpace(p.AdmissionNo)).GroupBy(p => p.AdmissionNo!.Trim()).ToDictionary(g => g.Key, Freshest);
        var ssiInWeek = ssi.Where(s => InWeek(s.Row.SurgeryDate)).ToList();
        var ssiDeleted = ssiInWeek.Count(s => Norm(s.Row.Status) == "DELETED");
        var source = ssiInWeek.Count > 0 ? "ssi" : "admissions";
        List<Case> cases;
        int ssiRepeated = 0, ssiUploads = ssiInWeek.Select(s => s.Row.WeekId).Distinct().Count();
        var otherClinicCases = new List<string>();
        if (source == "ssi")
        {
            var kept = ssiInWeek.Where(s => Norm(s.Row.Status) != "DELETED").OrderByDescending(s => s.SourceWeek).ThenBy(s => s.Row.RowNo).ToList();
            var ssiSeen = new HashSet<string>();
            var unique = kept.Where(s => ssiSeen.Add(s.CaseKey)).ToList();
            ssiRepeated = kept.Count - unique.Count;
            cases = unique.Select(s => FromSsi(s,
                (!string.IsNullOrWhiteSpace(s.Row.OtReservationId) ? byReservation.GetValueOrDefault(s.Row.OtReservationId!.Trim()) : null)
                ?? (!string.IsNullOrWhiteSpace(s.Row.AdmissionNo) ? byAdmission.GetValueOrDefault(s.Row.AdmissionNo!.Trim()) : null)))
                .OrderBy(c => c.Date).ThenBy(c => c.RoomIn).ToList();
        }
        else
        {
            var caseSeen = new HashSet<string>();
            cases = pool.Where(p => p.Performed && InWeek(p.CaseDate) && listA.ContainsKey(Norm(p.Row.ClinicName)))
                .OrderByDescending(p => p.SourceWeek).ThenBy(p => p.Row.RowNo)
                .Where(p => caseSeen.Add(p.CaseKey))
                .Select(p => FromAdmissions(p, listA[Norm(p.Row.ClinicName)], p.CaseDate!.Value)).ToList();
            otherClinicCases = pool.Where(p => p.Performed && InWeek(p.CaseDate) && !string.IsNullOrWhiteSpace(p.Row.ClinicName) && !listA.ContainsKey(Norm(p.Row.ClinicName)))
                .Select(p => p.Row.ClinicName!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
        }
        var fromSurgeryDate = cases.Count(c => c.FromSurgeryDate);
        var matched = cases.Count(c => c.Matched);

        // A9: performed cases from OPD ÷ performed cases with a known origin.
        var opdCases = cases.Count(c => c.Origin == "OPD");
        var erCases = cases.Count(c => c.Origin == "ER");
        var originUnknown = cases.Count - opdCases - erCases;
        Put("A9", new KpiAgg("rate", opdCases, opdCases + erCases), $"OPD {opdCases:N0} · ER {erCases:N0} · origin unknown {originUnknown:N0} of {cases.Count:N0} cases");
        var origins = cases.GroupBy(c => c.Clinic).Select(g =>
        {
            int o = g.Count(c => c.Origin == "OPD"), e = g.Count(c => c.Origin == "ER");
            return new KpiOriginCount(g.Key, g.Count(), o, e, g.Count() - o - e, Ratio(o, o + e));
        }).OrderByDescending(x => x.Cases).ThenBy(x => x.Clinic).ToList();

        // ── Intra-op (C) ──────────────────────────────────────────────────────────
        Put("C1", new KpiAgg("count", Sum: cases.Count), $"OPD {opdCases:N0} · ER {erCases:N0}" + (originUnknown > 0 ? $" · origin unknown {originUnknown:N0}" : "")
            + (source == "ssi" ? " · SSI report" : " · admissions file (no SSI report)"));
        var room = cases.Select(c => c.Minutes(c.RoomIn, c.RoomOut)).Where(m => m is > 0 and <= 720).Select(m => m!.Value).ToList();
        var op = cases.Select(c => c.Minutes(c.OpStart, c.OpEnd)).Where(m => m is > 0 and <= 720).Select(m => m!.Value).ToList();
        var prep = cases.Select(c => c.Minutes(c.RoomIn, c.OpStart)).Where(m => m is >= 0 and <= 120).Select(m => m!.Value).ToArray();
        var exit = cases.Select(c => c.Minutes(c.OpEnd, c.RoomOut)).Where(m => m is >= 0 and <= 120).Select(m => m!.Value).ToArray();
        Put("C2", new KpiAgg("mean", Sum: room.Sum(), N: room.Count), $"median {F(KpiMath.Median(room), "0")} min");
        Put("C3", new KpiAgg("mean", Sum: op.Sum(), N: op.Count), $"median {F(KpiMath.Median(op), "0")} min");
        Put("C4", new KpiAgg("median", Samples: prep), $"{prep.Length:N0} cases · mean {F(Mean(prep), "0")} min");
        Put("C5", new KpiAgg("median", Samples: exit), $"{exit.Length:N0} cases · mean {F(Mean(exit), "0")} min");

        var roomDays = cases.Where(c => c.Room != "" && c.RoomIn.HasValue).GroupBy(c => (Room: Norm(c.Room), c.Date)).ToList();
        var turnovers = new List<(string Room, double Min)>();
        foreach (var g in roomDays)
        {
            var ordered = g.Where(c => c.RoomOut.HasValue).OrderBy(c => c.RoomIn).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                var gap = (ordered[i].RoomIn!.Value - ordered[i - 1].RoomOut!.Value).TotalMinutes;
                if (gap is >= 0 and <= 180) turnovers.Add((g.Key.Room, gap));
            }
        }
        var turnMin = turnovers.Select(t => t.Min).ToList();
        var turnTarget = Target("C6");
        Put("C6", new KpiAgg("mean", Sum: turnMin.Sum(), N: turnMin.Count),
            $"median {F(KpiMath.Median(turnMin), "0")} min" + (turnTarget is { } tt ? $" · {P(Ratio(turnMin.Count(m => m <= tt), turnMin.Count))} within {tt:0} min" : ""));

        var grace = TimeSpan.FromMinutes(15);
        var firstCases = new List<Case>();
        var followOn = new List<Case>();
        foreach (var g in cases.Where(c => c.Room != "" && c.ResStart.HasValue && c.RoomIn.HasValue).GroupBy(c => (Room: Norm(c.Room), c.Date)))
        {
            var ordered = g.OrderBy(c => c.ResStart).ThenBy(c => c.RoomIn).ToList();
            firstCases.Add(ordered[0]);
            followOn.AddRange(ordered.Skip(1));
        }
        bool OnTime(Case c) => c.RoomIn <= c.ResStart + grace;
        Put("C7", new KpiAgg("rate", firstCases.Count(OnTime), firstCases.Count));
        var delays = firstCases.Select(c => (c.RoomIn!.Value - c.ResStart!.Value).TotalMinutes).ToArray();
        Put("C8", new KpiAgg("median", Samples: delays), $"{delays.Length:N0} room-days · mean {F(Mean(delays), "0")} min");
        Put("C9", new KpiAgg("rate", followOn.Count(OnTime), followOn.Count));
        var withRes = cases.Where(c => c.ResStart.HasValue && c.RoomIn.HasValue).ToList();
        Put("C10", new KpiAgg("rate", withRes.Count(c => !OnTime(c)), withRes.Count));

        var booked = cases.Where(c => c.ReservedMinutes is > 0 && c.Minutes(c.RoomIn, c.RoomOut) is > 0 and <= 720)
            .Select(c => c.Minutes(c.RoomIn, c.RoomOut)!.Value / c.ReservedMinutes!.Value).ToList();
        var within = booked.Count(x => x is >= 0.85 and <= 1.15);
        double? overrun = Ratio(booked.Count(x => x > 1.15), booked.Count), early = Ratio(booked.Count(x => x < 0.85), booked.Count);
        Put("C11", new KpiAgg("rate", within, booked.Count), $"overrun {P(overrun)} · early finish {P(early)}");

        // C12: cases entering the room outside the staffed session.
        var ops = cfg.Ops;
        var hoursSet = ops.SessionStart is { } hs && ops.SessionEnd is { } he && he > hs && ops.WorkingDays.Count > 0;
        var withIn = cases.Where(c => c.RoomIn.HasValue).ToList();
        bool OutOfHours(Case c) => !ops.WorkingDays.Contains((int)c.RoomIn!.Value.DayOfWeek) || c.RoomIn!.Value.TimeOfDay < ops.SessionStart || c.RoomIn!.Value.TimeOfDay >= ops.SessionEnd;
        var outOfHours = hoursSet ? withIn.Count(OutOfHours) : 0;
        Put("C12", new KpiAgg("rate", outOfHours, hoursSet ? withIn.Count : 0),
            hoursSet ? $"{outOfHours:N0} of {withIn.Count:N0} cases outside {ops.SessionStart:hh\\:mm}–{ops.SessionEnd:hh\\:mm} on working days" : "Set the session hours and working days in Settings → Hospitals");

        // C13: room minutes inside the staffed session ÷ staffed minutes.
        var opsRooms = ops.Rooms.Select(Norm).Where(r => r != "").ToHashSet();
        var sessionsSet = opsRooms.Count > 0 && hoursSet;
        int? staffed = null;
        var usedByRoom = new Dictionary<string, double>();
        if (sessionsSet)
        {
            var days = Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i)).Where(d => ops.WorkingDays.Contains((int)d.DayOfWeek)).ToList();
            var perDay = (ops.SessionEnd!.Value - ops.SessionStart!.Value).TotalMinutes;
            staffed = (int)Math.Round(opsRooms.Count * perDay * days.Count);
            foreach (var c in cases.Where(c => opsRooms.Contains(Norm(c.Room)) && c.RoomIn.HasValue && c.RoomOut.HasValue && c.RoomOut > c.RoomIn))
                foreach (var d in days)
                {
                    var (from, to) = (d + ops.SessionStart.Value, d + ops.SessionEnd.Value);
                    var overlap = (Min(c.RoomOut!.Value, to) - Max(c.RoomIn!.Value, from)).TotalMinutes;
                    if (overlap > 0) usedByRoom[Norm(c.Room)] = usedByRoom.GetValueOrDefault(Norm(c.Room)) + overlap;
                }
        }
        Put("C13", new KpiAgg("rate", usedByRoom.Values.Sum(), staffed ?? 0),
            sessionsSet ? $"{usedByRoom.Values.Sum():N0} of {staffed:N0} staffed minutes · {opsRooms.Count} rooms" : "Set the OR rooms and session hours in Settings → Hospitals");

        // C14: from the SSI report's anaesthesia times; for a week with no SSI report, the duration entered on the week.
        var anaesMin = cases.Where(c => c.AnaesthesiaMinutes.HasValue).Select(c => c.AnaesthesiaMinutes!.Value).ToList();
        if (source == "ssi")
            Put("C14", new KpiAgg("mean", Sum: anaesMin.Sum(), N: anaesMin.Count),
                anaesMin.Count == 0 ? "No anaesthesia start / end times in the SSI report" : $"{anaesMin.Count:N0} of {cases.Count:N0} cases with anaesthesia times · median {F(KpiMath.Median(anaesMin), "0")} min");
        else
        {
            var anaesN = entries.AnaesthesiaMinutes is null ? 0 : Math.Max(1, entries.AnaesthesiaCases ?? 1);
            Put("C14", new KpiAgg("mean", Sum: (entries.AnaesthesiaMinutes ?? 0) * anaesN, N: anaesN),
                entries.AnaesthesiaMinutes is null ? "Upload the SSI report, or enter the average anaesthesia duration on the week" : $"{anaesN} case(s), entered on the week");
        }

        var rooms = cases.Where(c => c.Room != "").GroupBy(c => c.Room, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var key = Norm(g.Key);
            var mins = g.Select(c => c.Minutes(c.RoomIn, c.RoomOut)).Where(m => m is > 0 and <= 720).Sum(m => m!.Value);
            var perRoom = staffed is { } st && opsRooms.Contains(key) ? usedByRoom.GetValueOrDefault(key) / (st / (double)opsRooms.Count) : (double?)null;
            var firsts = firstCases.Where(c => Norm(c.Room) == key).ToList();
            var turns = turnovers.Where(t => t.Room == key).Select(t => t.Min).ToList();
            return new KpiRoom(g.Key, g.Count(), (int)Math.Round(mins), perRoom, firsts.Count, firsts.Count(OnTime), Mean(turns));
        }).OrderBy(r => int.TryParse(r.Room, out var n) ? n : int.MaxValue).ThenBy(r => r.Room).ToList();
        var caseClinics = cases.GroupBy(c => c.Clinic).Select(g =>
        {
            var rm = g.Select(c => c.Minutes(c.RoomIn, c.RoomOut)).Where(m => m is > 0 and <= 720).Select(m => m!.Value).ToList();
            var om = g.Select(c => c.Minutes(c.OpStart, c.OpEnd)).Where(m => m is > 0 and <= 720).Select(m => m!.Value).ToList();
            return new KpiClinicCases(g.Key, g.Count(), Mean(rm), Mean(om));
        }).OrderByDescending(c => c.Cases).ThenBy(c => c.Clinic).ToList();

        // ── Approval Desk ─────────────────────────────────────────────────────────
        static string St(KpiApprovalRow a) => Norm(a.ApprovalStatus);
        var types = KpiCatalog.ApprovalTypes.ToHashSet();
        var noApprovalDate = approvals.Count(a => a.ApprovalDate is null);
        var approvalsOutside = approvals.Count(a => a.ApprovalDate is not null && !InWeek(a.ApprovalDate));
        var typed = approvals.Where(a => InWeek(a.ApprovalDate) && types.Contains(Norm(a.ApprovalType)) && listB.ContainsKey(Norm(StripPrefix(a.ClinicName))))
            .OrderBy(a => a.RowNo).ToList();
        var apprSeen = new HashSet<string>();
        var unique2 = typed.Where(a => string.IsNullOrWhiteSpace(a.ApprovalNo) || apprSeen.Add(a.ApprovalNo.Trim())).ToList();
        var dupApprovalNo = typed.Count - unique2.Count;
        bool AlreadyApproved(KpiApprovalRow a) => St(a) == "DISAPPROVED" && Norm(a.ReasonCategory).StartsWith("APPROVED", StringComparison.Ordinal);
        var inScope = unique2.Where(a => !AlreadyApproved(a)).ToList();
        var dupRejections = unique2.Count - inScope.Count;
        KpiApprovalGroup Group(string name, IEnumerable<KpiApprovalRow> rows)
        {
            var l = rows.ToList();
            int c(string s) => l.Count(a => St(a) == s);
            var (ap, pa, di) = (c("APPROVED"), c("PARTIAL APPROVED"), c("DISAPPROVED"));
            return new KpiApprovalGroup(name, ap, pa, di, c("IN PROGRESS"), c("CANCELLED"), Ratio(di, ap + pa + di));
        }
        var total = Group("All", inScope);
        var decided = total.Approved + total.Partial + total.DisApproved;
        Put("A2", new KpiAgg("rate", total.DisApproved, decided));
        Put("D2", new KpiAgg("rate", total.Approved + total.Partial, decided));
        Put("D3", new KpiAgg("rate", total.InProgress, inScope.Count), $"{total.InProgress} of {inScope.Count} approvals");
        var statusTotal = inScope.Count;
        var statuses = new List<KpiStatusCount>
        {
            new("Approved", total.Approved, Ratio(total.Approved, statusTotal)),
            new("Partial approved", total.Partial, Ratio(total.Partial, statusTotal)),
            new("DisApproved", total.DisApproved, Ratio(total.DisApproved, statusTotal)),
            new("In Progress", total.InProgress, Ratio(total.InProgress, statusTotal)),
            new("Cancelled", total.Cancelled, Ratio(total.Cancelled, statusTotal)),
            new("Other", statusTotal - total.Approved - total.Partial - total.DisApproved - total.InProgress - total.Cancelled, null),
        }.Where(s => s.Status != "Other" || s.Count > 0).ToList();
        var byClinicAppr = listB.Select(kv => Group(kv.Value, inScope.Where(a => Norm(StripPrefix(a.ClinicName)) == kv.Key)))
            .Where(g => g.Approved + g.Partial + g.DisApproved + g.InProgress + g.Cancelled > 0)
            .OrderByDescending(g => g.Rate ?? -1).ThenByDescending(g => g.DisApproved).ToList();
        var byDoctor = inScope.GroupBy(a => Norm(StripPrefix(a.DoctorName))).Where(g => g.Key != "")
            .Select(g => Group(DoctorDisplay(StripPrefix(g.First().DoctorName)), g))
            .Where(g => g.DisApproved > 0).OrderByDescending(g => g.DisApproved).ThenByDescending(g => g.Rate).Take(20).ToList();
        var fromReport = approvals.Any(a => !string.IsNullOrWhiteSpace(a.ReasonCategory));
        // The rejection categories of the settings; the report's own category ("Policy Issue") gets the first one its text contains.
        var rejCats = cfg.RejectionCategories.Where(c => !string.Equals(c, KpiCatalog.Unclassified, StringComparison.OrdinalIgnoreCase)).ToList();
        string? ReportCategory(string? c)
        {
            var n = Norm(c);
            if (n == "") return null;
            return rejCats.FirstOrDefault(x => Norm(x) != "" && n.Contains(Norm(x), StringComparison.Ordinal)) ?? KpiCatalog.Unclassified;
        }
        var rejRules = cfg.RejectionRules.Where(r => string.Equals(r.Category, KpiCatalog.Unclassified, StringComparison.OrdinalIgnoreCase)
                                                     || rejCats.Any(c => string.Equals(c, r.Category, StringComparison.OrdinalIgnoreCase))).ToList();
        var rejections = inScope.Where(a => St(a) == "DISAPPROVED").Select((a, i) =>
        {
            var no = a.ApprovalNo?.Trim() ?? $"row {a.RowNo}";
            var fromSheet = ReportCategory(a.ReasonCategory);
            var rule = fromSheet is null ? MatchRule(a.LastRemark, rejRules) : null;
            var cat = fromSheet ?? (rule is null ? KpiCatalog.Unclassified
                : rejCats.FirstOrDefault(c => string.Equals(c, rule.Category, StringComparison.OrdinalIgnoreCase)) ?? KpiCatalog.Unclassified);
            return new KpiRejection(i + 1, no, a.ApprovalDate is null ? null : D(a.ApprovalDate), StripPrefix(a.ClinicName), DoctorDisplay(StripPrefix(a.DoctorName)),
                StripPrefix(a.CompanyName), a.LastRemark, cat, fromSheet is not null ? "report" : rule?.Phrase);
        }).ToList();
        var rejAll = rejCats.Append(KpiCatalog.Unclassified).ToList();
        var reasons = rejAll.Select(c => new KpiReasonCount(c, rejections.Count(r => r.Category == c), Ratio(rejections.Count(r => r.Category == c), rejections.Count))).ToList();
        var unclassified = rejections.Count(r => r.Category == KpiCatalog.Unclassified && r.Rule is null);

        // ── Same-day cancellations (hand form) ────────────────────────────────────
        var cxCats = cfg.CancellationCategories.Where(c => !string.Equals(c.Name, KpiCatalog.Unclassified, StringComparison.OrdinalIgnoreCase)).ToList();
        var cxAll = cxCats.Select(c => c.Name).Append(KpiCatalog.Unclassified).ToList();
        var noShowCats = cxCats.Where(c => c.NoShow).Select(c => c.Name).ToHashSet();
        DateTime? Swapped(DateTime d) => d.Day <= 12 && d.Day != d.Month ? new DateTime(d.Year, d.Day, Math.Min(d.Month, DateTime.DaysInMonth(d.Year, d.Day))) is var s && s.Day == d.Month ? s : null : null;
        var cxCases = new List<KpiCancellationCase>();
        int counted = 0, cxOutside = 0, cxNoDate = 0, cxOtherFormat = 0, cxSwapped = 0, cxAmbiguous = 0, yes = 0, noShow = 0, reasonUnclassified = 0, reschedBlank = 0, reschedInvalid = 0;
        var reasonCounts = cxAll.ToDictionary(r => r, _ => 0);
        foreach (var c in cancellations.OrderBy(c => c.RowNo))
        {
            if (string.IsNullOrWhiteSpace(c.PatientName)) continue;
            string? problem = null, category = null, rule = null;
            var ok = false;
            if (c.CancelledOn is null)
            {
                cxNoDate++;
                if (c.DateNote == "other-format") { cxOtherFormat++; problem = "The date fits the other date format, not the one chosen on import"; }
                else problem = "No readable date";
            }
            else if (!InWeek(c.CancelledOn))
            {
                cxOutside++;
                if (Swapped(c.CancelledOn.Value) is { } sw && InWeek(sw)) { cxSwapped++; problem = $"Outside the week, but inside it read the other way ({sw:dd/MM/yyyy}): check the date format"; }
                else problem = "Outside the reporting week";
            }
            else ok = true;
            if (ok)
            {
                counted++;
                if (c.DateNote == "ambiguous") cxAmbiguous++;
                (category, rule) = CancellationCategory(c.Reason, c.SpecifyReason, cxCats, cfg.CancellationRules);
                reasonCounts[category]++;
                if (noShowCats.Contains(category)) noShow++;
                if (category == KpiCatalog.Unclassified) { reasonUnclassified++; problem = string.IsNullOrWhiteSpace(c.Reason) && string.IsNullOrWhiteSpace(c.SpecifyReason) ? "Reason not given" : "Reason matched no category"; }
                var r = Norm(c.Rescheduled);
                if (r == "YES") yes++;
                else if (r == "") reschedBlank++;
                else if (r != "NO") { reschedInvalid++; problem ??= "Rescheduled is not Yes or No"; }
            }
            cxCases.Add(new KpiCancellationCase(c.RowNo, c.CancelledOn is null ? c.DateText : D(c.CancelledOn), c.PatientId, c.PatientName, c.Surgeon, c.ProcedureName,
                c.Reason, c.SpecifyReason, c.Rescheduled, ok, problem, category, rule));
        }
        var cxReasons = cxAll.Select(r => new KpiReasonCount(r, reasonCounts[r], Ratio(reasonCounts[r], counted))).ToList();
        var casesSource = week.ElectiveCasesPerformed is not null ? "typed" : source;
        var performed = week.ElectiveCasesPerformed ?? cases.Count;
        var scheduled = performed + counted;
        Put("A6", new KpiAgg("rate", counted, scheduled),
            $"{counted} cancelled of {scheduled} scheduled · cases performed {performed}" + casesSource switch
            {
                "typed" => " (typed)", "ssi" => " (SSI report)", _ => " (admissions file: no SSI report)",
            });
        Put("A7", new KpiAgg("rate", yes, counted));
        Put("D6", new KpiAgg("rate", noShow, scheduled));
        var a6 = Ratio(counted, scheduled);
        var a7 = Ratio(yes, counted);

        // ── KPI values ────────────────────────────────────────────────────────────
        var kpis = Values(cfg, aggs);

        // ── Data checks ───────────────────────────────────────────────────────────
        var ssiHint = "Matched by OTReservationID, then AdmissionNo, to the admission requests of every uploaded week of this hospital. " +
                      "Unmatched cases have no origin (left out of A9) and no reserved start or duration (left out of C7–C11).";
        var checks = new List<KpiCheck>
        {
            new("Hospital and reporting week", $"{cfg.Hospital.Name} · {weekStart:dd/MM/yyyy} – {weekStart.AddDays(6):dd/MM/yyyy} ({(week.WeekStartFixed ? "set manually" : "automatic")})", "OK",
                "Automatic = the Sunday–Saturday week that holds most of the admission request dates."),
            new("Admission export: rows read", $"{weekRows.Count:N0}", weekRows.Count == 0 ? "CHECK" : "OK", "0 = no admission requests file, or no rows below its header."),
            new("Rows with a missing or unreadable AdmissionRequestDate (left out)", $"{badDate:N0}", badDate == 0 ? "OK" : "CHECK", "The export's date format changed."),
            new("Rows without an AdmissionRequestNo (left out)", $"{noNumber:N0}", noNumber == 0 ? "OK" : "CHECK", "Usually blank lines in the export."),
            new("Rows dated outside the reporting week (not counted in request-dated KPIs)", $"{outside:N0}", outside == 0 ? "OK" : "LOOK", "Rows from another week."),
            new("Duplicate rows removed (same AdmissionRequestNo — first row kept)", $"{candidates.Count - reqs.Count:N0}", "INFO", "Normal: the export repeats a request once per approval line."),
            new("Unique admission requests used (list A clinics)", $"{reqs.Count:N0} (OPD {opd.Count:N0} · ER {er.Count:N0})", reqs.Count == 0 ? "CHECK" : "OK", "Clinic list A is in Settings → Clinics."),
            new("Requests that are neither OPD nor ER", $"{reqs.Count - opd.Count - er.Count:N0}", reqs.Count - opd.Count - er.Count == 0 ? "OK" : "CHECK",
                "Unexpected value in 'Admitted From ER'. Such requests are not counted in the OPD or ER KPIs."),
            source == "ssi"
                ? new("Cases performed: source", $"SSI report · {cases.Count:N0} cases from {ssiInWeek.Count:N0} rows dated in the week ({ssiDeleted:N0} Deleted left out · {ssiRepeated:N0} more rows of a case)",
                    cases.Count == 0 ? "LOOK" : "OK", ssiUploads > 1 ? $"Rows of this week come from {ssiUploads} SSI uploads of this hospital; the latest upload of a case is used." :
                    "Surgical volume, A9, the intra-op KPIs and the cancellation rate's cases performed come from the SSI report rows dated in the week, whichever week they were uploaded with.")
                : new("Cases performed: source", $"No SSI report covers this week · {cases.Count:N0} cases from the admissions files (Procedure ID, surgery date in the week)",
                    "LOOK", "Spec v1.1 takes surgical volume and the intra-op KPIs from the SSI report. Upload the SSI report of this week (with this week or another one: it is matched by Surgery Date)."),
            source == "ssi"
                ? new("SSI cases matched to an admission request (origin and OR reservation)", $"{matched:N0} of {cases.Count:N0}", matched == cases.Count ? "OK" : "LOOK", ssiHint)
                : new("Cases performed with the surgery date from Surgery Date", $"{fromSurgeryDate:N0} of {cases.Count:N0} (the others from the OR reservation)", "INFO",
                    "Read from every uploaded week of this hospital, so a surgery this week of an earlier request counts too."),
            new("Cases with no OPD / ER origin (left out of A9)", $"{originUnknown:N0} of {cases.Count:N0}", originUnknown == 0 ? "OK" : "LOOK",
                source == "ssi" ? "The SSI report has no origin: it comes from the matched admission request's Admitted From ER. Upload the admissions files of the weeks the requests were made." :
                "Unexpected value in 'Admitted From ER'."),
        };
        if (source == "admissions")
            checks.Add(new("Clinics with surgeries this week that are NOT in list A", otherClinicCases.Count == 0 ? "0" : $"{otherClinicCases.Count}: {string.Join(", ", otherClinicCases)}",
                otherClinicCases.Count == 0 ? "OK" : "LOOK", "A clinic name changed or a new surgical clinic appeared. If it belongs in scope, add it to list A."));
        checks.AddRange(
        [
            new("Cases with room and operation times", $"{cases.Count(c => c.RoomIn.HasValue && c.RoomOut.HasValue):N0} of {cases.Count:N0}", "INFO",
                source == "ssi" ? "Cases without room in / room out in the SSI report are left out of the intra-op times." : "Cases without Room Time Start / End are left out of the intra-op times."),
            new("Cases with a reserved start (C7–C10)", $"{withRes.Count:N0} of {cases.Count:N0}", "INFO", "From the matched admission request's OR Reservation Start Date&Time."),
            new("OPD doctors not on the surgeon roster", $"{extraDoctors:N0} doctors", "INFO", "Shown with the name in the report. Their cases count in every total."),
            new("Approval Desk: rows read", $"{approvals.Count:N0}", approvals.Count == 0 ? "CHECK" : "OK", "0 = no Approval Desk file (use sheet 'All')."),
            new("Approval Desk: approvals dated outside the week, or without a date (left out)", $"{approvalsOutside:N0} outside · {noApprovalDate:N0} without a date",
                approvalsOutside + noApprovalDate == 0 ? "OK" : "LOOK", "A2 counts approvals by ApprovalDate in the week."),
            new("Approval Desk: approvals in scope (types and list B clinics)", $"{inScope.Count:N0} (DisApproved {total.DisApproved:N0})", inScope.Count == 0 ? "CHECK" : "OK",
                "Types: " + string.Join(", ", KpiCatalog.ApprovalTypes) + ". Clinic list B is in Settings → Clinics."),
            new("Repeated ApprovalNo removed (one row per approval)", $"{dupApprovalNo:N0}", "INFO", ""),
            new("Rejections of requests already approved on another request (left out)", fromReport ? $"{dupRejections:N0}" : "—", "INFO",
                fromReport ? "Rejection reason Category starting \"Approved\"." : "Needs the report's rejection reasons sheet (AdmissionRequestNo, Category)."),
            new("Rejection categories", fromReport ? "From the report's rejection reasons sheet" : $"From the rejection reason mapping · {unclassified} of {rejections.Count} matched no rule",
                !fromReport && unclassified > 0 ? "TO DO" : "OK", "Rejections without a category count as Unclassified, so the split adds up to A2."),
            new("Cancellations in the week", $"{counted} (outside the week {cxOutside} · no readable date {cxNoDate})",
                cxNoDate > 0 ? "CHECK" : counted == 0 || cxOutside > 0 ? "LOOK" : "OK",
                "Dates are read with the format chosen when the file was added (DD/MM/YYYY unless MM/DD/YYYY was chosen). Rows from another week are ignored."),
            new("Cancellation dates that fit only the other date format (not read)", $"{cxOtherFormat}", cxOtherFormat > 0 ? "CHECK" : "OK",
                "Add the cancellation file again and choose the other date format."),
            new("Cancellation dates outside the week that fall inside it read the other way", $"{cxSwapped}", cxSwapped > 0 ? "CHECK" : "OK",
                "Day and month may be swapped: check the form's date format, then add the file again with the right one."),
            new("Ambiguous cancellation dates (day and month both 12 or less), read with the chosen format", $"{cxAmbiguous} of {counted}", "INFO", ""),
            new("Cancellation reason categorised", $"{counted - reasonUnclassified} of {counted}", reasonUnclassified > 0 ? "TO DO" : "OK",
                "Each reason gets a category from the cancellation reason mapping (Settings): the reason itself when it is a category, else the first rule whose phrase the reason or specify-reason text contains. The others are Unclassified."),
            new("Rescheduled Yes / No chosen", $"{counted - reschedBlank - reschedInvalid} of {counted}", reschedInvalid > 0 ? "CHECK" : reschedBlank > 0 ? "TO DO" : "OK",
                "Blank counts as not rescheduled."),
            new("Cases performed for the cancellation rate", casesSource switch
                {
                    "typed" => $"{week.ElectiveCasesPerformed:N0} (typed on the week)", "ssi" => $"{cases.Count:N0} (SSI report)", _ => $"{cases.Count:N0} (admissions file: no SSI report)",
                }, "INFO", "Type a number on the week only to override the count."),
            new("OR sessions for out-of-hours (C12) and utilisation (C13)", sessionsSet ? $"{opsRooms.Count} rooms · {ops.SessionStart:hh\\:mm}–{ops.SessionEnd:hh\\:mm}" : hoursSet ? "hours set, no rooms" : "not set",
                sessionsSet ? "OK" : "LOOK", "Set the OR rooms and session hours in Settings → Hospitals."),
            source == "ssi"
                ? new("Cases with anaesthesia start and end (C14)", $"{anaesMin.Count:N0} of {cases.Count:N0}", anaesMin.Count == 0 ? "LOOK" : "OK",
                    "From the SSI report. With none, C14 is N/A (spec v1.1: no other source).")
                : new("Anaesthesia duration entered (C14)", entries.AnaesthesiaMinutes is { } am ? $"{am:0.#} min" : "not entered", entries.AnaesthesiaMinutes is null ? "TO DO" : "OK",
                    "No SSI report covers this week: enter it on the week, or upload the SSI report."),
        ]);

        var summary = Summary(week, cfg.Hospital, "", kpis.ToDictionary(k => k.Code, k => k.Value));
        return new KpiWeekResult(
            summary with { Status = checks.Any(c => c.Status == "CHECK") ? "CHECK" : "READY" },
            kpis,
            new KpiOpd(opd.Count, reserved, ByClinic(opd, r => r.Reserved), doctors,
                Above(toClear, clearLimit), Above(toRes, resLimit), clearLimit, resLimit),
            new KpiEr(er.Count, erReached, ByClinic(er, ReachedSurgery)),
            new KpiInsurance(statuses, decided, byClinicAppr, byDoctor, reasons, rejections.Count, dupRejections, fromReport, rejections),
            new KpiBooking(counted, performed, week.ElectiveCasesPerformed is not null, casesSource, yes, noShow, a6, a7,
                a6 is null ? null : a6 - a6 * (a7 ?? 0), a6 is null ? null : a6 * (a7 ?? 0), cxReasons, cxCases),
            new KpiIntraOp(source, cases.Count, cases.Count(c => c.RoomIn.HasValue && c.RoomOut.HasValue), rooms, caseClinics, overrun, early, staffed, sessionsSet,
                matched, opdCases, erCases, originUnknown, origins),
            entries, cfg.ClinicsA.ToList(), checks, rejAll, cxAll);
    }

    /// <summary>Every KPI of the catalog from its aggregate, with its target and status.</summary>
    private static List<KpiValue> Values(Config cfg, Dictionary<string, (KpiAgg Agg, string? Detail)> aggs) => KpiCatalog.All.Select(d =>
    {
        var (agg, detail) = aggs.TryGetValue(d.Code, out var x) ? x : (new KpiAgg(d.Agg), null);
        var v = agg.Value;
        if (d.Agg == "rate" && agg.Den == 0) v = null;
        var (baseline, target) = cfg.Targets.GetValueOrDefault(d.Code);
        var stat = v is null ? "nodata" : target is null || d.Better == "none" ? "none" : (d.Better == "higher" ? v >= target : v <= target) ? "on" : "off";
        int? num = d.Agg == "rate" ? (int)Math.Round(agg.Num) : null, den = d.Agg == "rate" ? (int)Math.Round(agg.Den) : null;
        int? basis = d.Agg switch { "rate" => den, "mean" => agg.N, "median" => agg.Samples?.Length ?? 0, _ => (int)agg.Sum };
        return new KpiValue(d.Code, d.Group, d.Name, d.Unit, d.Better, d.Method, d.Source, v, num, den, basis, detail, baseline, target, stat,
            v is null || target is null ? null : Math.Abs(v.Value - target.Value), agg);
    }).ToList();

    /// <summary>
    /// A week imported from a compiled WDS workbook: only its KPI values, no rows. Each value counts as one unit when weeks or
    /// hospitals are added up (rolling values, the group), since the workbook has no numerators or denominators.
    /// </summary>
    public static KpiWeekResult Imported(KpiWeek week, Config cfg, IReadOnlyDictionary<string, double?> values)
    {
        var aggs = new Dictionary<string, (KpiAgg Agg, string? Detail)>();
        foreach (var d in KpiCatalog.All)
        {
            if (values.GetValueOrDefault(d.Code) is not { } v) continue;
            aggs[d.Code] = (d.Agg switch
            {
                "rate" => new KpiAgg("rate", v, 1),
                "mean" => new KpiAgg("mean", Sum: v, N: 1),
                "median" => new KpiAgg("median", Samples: [v]),
                _ => new KpiAgg("count", Sum: v),
            }, $"imported from {week.ImportedFrom}");
        }
        var kpis = Values(cfg, aggs);
        var checks = new List<KpiCheck>
        {
            new("Imported week", $"{values.Count(v => v.Value.HasValue)} KPI values from {week.ImportedFrom}", "INFO",
                "Only the KPI values of the compiled WDS workbook (KPI Ref week columns): no rows, breakdowns or lists. Add the week's files to replace it."),
        };
        var summary = Summary(week, cfg.Hospital, "IMPORTED", kpis.ToDictionary(k => k.Code, k => k.Value));
        var rejAll = cfg.RejectionCategories.Append(KpiCatalog.Unclassified).ToList();
        var cxAll = cfg.CancellationCategories.Select(c => c.Name).Append(KpiCatalog.Unclassified).ToList();
        return new KpiWeekResult(summary, kpis,
            new KpiOpd(0, 0, [], [], [], [], null, null), new KpiEr(0, 0, []),
            new KpiInsurance([], 0, [], [], [], 0, 0, false, []),
            new KpiBooking(0, 0, false, "none", 0, 0, null, null, null, null, [], []),
            new KpiIntraOp("none", 0, 0, [], [], null, null, null, false, 0, 0, 0, 0, []),
            new KpiWeekEntries(null, null), cfg.ClinicsA.ToList(), checks, rejAll, cxAll);
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    public static KpiWeekSummary Summary(KpiWeek w, KpiHospitalRef hospital, string status, Dictionary<string, double?> kpis) =>
        new(w.Id, hospital, w.Title, D(w.WeekStart), D(w.WeekStart.AddDays(6)), w.WeekStartFixed, w.ElectiveCasesPerformed,
            w.AdmissionFile, w.AdmissionRows, w.ApprovalFile, w.ApprovalRows, w.CancellationFile, w.CancellationRows,
            w.SsiFile, w.SsiRows, w.Imported, w.ImportedFrom,
            w.CreatedBy, w.CreatedAt, w.UpdatedBy, w.UpdatedAt, kpis, status);
}
