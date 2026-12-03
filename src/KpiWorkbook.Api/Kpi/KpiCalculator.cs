using System.Globalization;
using System.Text.RegularExpressions;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The WDS weekly workbook's calculations (tabs Engine, Filtered Cloud, Approval Desk calc, WDS1 OPD, Cancellations,
/// KPI Ref), done on the stored rows of one week. docs/kpi-workbook/ANALYSIS.md states each rule.
/// </summary>
public static class KpiCalculator
{
    public sealed record Config(IReadOnlyList<string> Clinics, IReadOnlyList<KpiSurgeon> Surgeons, IReadOnlyDictionary<string, (double? Baseline, double? Target)> Targets,
        IReadOnlyList<KpiRuleDto> RejectionRules);

    /// <summary>Text for matching a remark to a rule: invisible characters dropped, spaces collapsed, upper case.</summary>
    public static string RemarkKey(string? s) => s is null ? "" : Norm(Regex.Replace(s, @"[\u200B-\u200D\uFEFF]", "").Replace('\u00A0', ' '));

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

    /// <summary>The Sunday of the week holding the median of the dates (the workbook's automatic reporting week).</summary>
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

    private sealed record Req(KpiAdmissionRow Row, string Clinic, string Source, bool OrDone, double? ReqToClear, double? ClearToRes)
    {
        public bool Latest { get; set; }
    }

    private static string D(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    private static double? Ratio(int num, int den) => den == 0 ? null : (double)num / den;

    private static double? Median(List<double> xs)
    {
        if (xs.Count == 0) return null;
        var s = xs.Order().ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    public static KpiWeekResult Calculate(KpiWeek week, string status, IReadOnlyList<KpiAdmissionRow> admissions, IReadOnlyList<KpiApprovalRow> approvals,
        IReadOnlyList<KpiCancellationRow> cancellations, Config cfg)
    {
        var weekStart = week.WeekStart.Date;
        var weekEnd = weekStart.AddDays(7);
        bool InWeek(DateTime? d) => d.HasValue && d.Value >= weekStart && d.Value < weekEnd;
        var clinicSet = cfg.Clinics.Select(Norm).ToHashSet();
        var clinicName = cfg.Clinics.GroupBy(Norm).ToDictionary(g => g.Key, g => g.First().Trim());
        var surgeonByKey = cfg.Surgeons.Where(s => !string.IsNullOrWhiteSpace(s.ReportName)).GroupBy(s => Norm(s.ReportName)).ToDictionary(g => g.Key, g => g.First());
        string DoctorDisplay(string? raw) => surgeonByKey.TryGetValue(Norm(raw), out var s) ? s.DisplayName : (raw?.Trim() ?? "");

        // ── Step A: admission requests (Engine → Filtered Cloud) ─────────────────
        var withNo = admissions.Where(r => !string.IsNullOrWhiteSpace(r.RequestNo)).ToList();
        var noNumber = admissions.Count - withNo.Count;
        var badDate = withNo.Count(r => r.RequestedAt is null);
        var outside = withNo.Count(r => r.RequestedAt is not null && !InWeek(r.RequestedAt));
        var candidates = withNo.Where(r => InWeek(r.RequestedAt) && clinicSet.Contains(Norm(r.ClinicName))).OrderBy(r => r.RowNo).ToList();
        var seen = new HashSet<string>();
        var reqs = new List<Req>();
        foreach (var r in candidates)
        {
            if (!seen.Add(r.RequestNo!.Trim())) continue;
            double? toClear = r.AnaesthesiaClearedAt is { } c && r.RequestedAt is { } q ? (c - q).TotalDays : null;
            double? toRes = r.OrReservationAt is { } o && r.AnaesthesiaClearedAt is { } c2 ? (o - c2).TotalDays : null;
            reqs.Add(new Req(r, clinicName[Norm(r.ClinicName)], Norm(r.AdmittedFrom), !string.IsNullOrWhiteSpace(r.OperationStart), toClear, toRes));
        }
        // Latest request per patient: later request time (to the minute) wins, then the later row.
        foreach (var g in reqs.GroupBy(x => x.Row.PatientId?.Trim() ?? ""))
        {
            if (g.Key == "") { foreach (var x in g) x.Latest = true; continue; }
            var latest = g.OrderByDescending(x => Math.Round(x.Row.RequestedAt!.Value.Ticks / (double)TimeSpan.TicksPerMinute)).ThenByDescending(x => x.Row.RowNo).First();
            latest.Latest = true;
        }
        var notInList = withNo.Where(r => InWeek(r.RequestedAt) && !string.IsNullOrWhiteSpace(r.ClinicName) && !clinicSet.Contains(Norm(r.ClinicName))
                                          && !string.IsNullOrWhiteSpace(r.OperationStart))
            .Select(r => r.ClinicName!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();

        var opd = reqs.Where(x => x.Source == "OPD").ToList();
        var er = reqs.Where(x => x.Source == "ER").ToList();
        var opdLatest = opd.Where(x => x.Latest).ToList();
        var erLatest = er.Where(x => x.Latest).ToList();

        List<KpiClinicConversion> ByClinic(List<Req> latest) => latest.GroupBy(x => x.Clinic)
            .Select(g => new KpiClinicConversion(g.Key, g.Count(), g.Count(x => x.OrDone), Ratio(g.Count(x => x.OrDone), g.Count())))
            .OrderByDescending(c => c.Requests).ThenBy(c => cfg.Clinics.ToList().FindIndex(n => Norm(n) == Norm(c.Clinic))).ToList();
        var opdClinics = ByClinic(opdLatest);
        var conversionChart = opdClinics.Take(13).OrderByDescending(c => c.Rate ?? -1).ToList();

        var reqClear = opd.Where(x => x.ReqToClear is >= 0).ToList();
        var clearRes = opd.Where(x => x.ClearToRes is > 0).ToList();
        var k3 = Median(reqClear.Select(x => x.ReqToClear!.Value).ToList());
        var k4 = Median(clearRes.Select(x => x.ClearToRes!.Value).ToList());
        var t3 = cfg.Targets.GetValueOrDefault("K3").Target;
        var t4 = cfg.Targets.GetValueOrDefault("K4").Target;
        List<KpiLeadCase> Above(List<Req> cases, Func<Req, double> days, double? target) => target is null ? [] :
            cases.Where(x => days(x) > target).OrderByDescending(days).ThenBy(x => x.Row.RowNo)
                .Select((x, i) => new KpiLeadCase(i + 1, x.Row.PatientId, x.Row.PatientName, DoctorDisplay(x.Row.RequesterDoctor), x.Clinic, x.Row.RequestNo, days(x))).ToList();

        // Doctor rankings: roster surgeons, OPD unique requests (every request, not only the latest).
        var opdByDoctor = opd.GroupBy(x => Norm(x.Row.RequesterDoctor)).ToDictionary(g => g.Key, g => g.Count());
        var roster = cfg.Surgeons.Select((s, i) => (s, i, n: string.IsNullOrWhiteSpace(s.ReportName) ? 0 : opdByDoctor.GetValueOrDefault(Norm(s.ReportName)))).ToList();
        var top = roster.OrderByDescending(x => x.n).ThenBy(x => x.i).Take(10).Select((x, k) => new KpiDoctorCount(k + 1, x.s.DisplayName, x.n)).ToList();
        var bottom = roster.OrderBy(x => x.n).ThenBy(x => x.i).Take(10).Select((x, k) => new KpiDoctorCount(k + 1, x.s.DisplayName, x.n)).ToList();
        var extraDoctors = opd.Select(x => Norm(x.Row.RequesterDoctor)).Where(n => n != "" && !surgeonByKey.ContainsKey(n)).Distinct().Count();

        // ── Step B: Approval Desk (INPATIENT, surgical clinics) ──────────────────
        var inScope = approvals.Where(a => Norm(a.ApprovalType) == "INPATIENT" && clinicSet.Contains(Norm(StripPrefix(a.ClinicName)))).OrderBy(a => a.RowNo).ToList();
        static string St(KpiApprovalRow a) => Norm(a.ApprovalStatus);
        KpiApprovalGroup Group(string name, IEnumerable<KpiApprovalRow> rows)
        {
            var l = rows.ToList();
            int c(string s) => l.Count(a => St(a) == s);
            var (ap, pa, di) = (c("APPROVED"), c("PARTIAL APPROVED"), c("DISAPPROVED"));
            return new KpiApprovalGroup(name, ap, pa, di, c("IN PROGRESS"), c("CANCELLED"), Ratio(di, ap + pa + di));
        }
        var total = Group("All", inScope);
        var decided = total.Approved + total.Partial + total.DisApproved;
        var statusTotal = decided + total.InProgress + total.Cancelled;
        var statuses = new List<KpiStatusCount>
        {
            new("Approved", total.Approved, Ratio(total.Approved, statusTotal)),
            new("Partial approved", total.Partial, Ratio(total.Partial, statusTotal)),
            new("DisApproved", total.DisApproved, Ratio(total.DisApproved, statusTotal)),
            new("In Progress", total.InProgress, Ratio(total.InProgress, statusTotal)),
            new("Cancelled", total.Cancelled, Ratio(total.Cancelled, statusTotal)),
        };
        var byClinic = cfg.Clinics.Select(c => Group(c.Trim(), inScope.Where(a => Norm(StripPrefix(a.ClinicName)) == Norm(c)))).ToList();
        var clinicChart = byClinic.Where(g => g.DisApproved > 0).OrderByDescending(g => g.Rate).ThenByDescending(g => g.DisApproved).ToList();
        var doctorChart = inScope.GroupBy(a => Norm(StripPrefix(a.DoctorName)))
            .Where(g => g.Key != "" && surgeonByKey.ContainsKey(g.Key))
            .Select(g => Group(surgeonByKey[g.Key].DisplayName, g))
            .Where(g => g.DisApproved > 0).OrderByDescending(g => g.Rate).ThenByDescending(g => g.DisApproved).Take(16).ToList();

        var rejections = inScope.Where(a => St(a) == "DISAPPROVED").Select((a, i) =>
        {
            var no = a.ApprovalNo?.Trim() ?? $"row {a.RowNo}";
            var rule = MatchRule(a.LastRemark, cfg.RejectionRules);
            return new KpiRejection(i + 1, no, a.ApprovalDate is null ? null : D(a.ApprovalDate), StripPrefix(a.ClinicName), DoctorDisplay(StripPrefix(a.DoctorName)),
                StripPrefix(a.CompanyName), a.LastRemark, rule?.Category, rule?.Phrase);
        }).ToList();
        var categorised = rejections.Where(r => r.Category is not null && KpiCatalog.RejectionCategories.Contains(r.Category)).ToList();
        var reasons = KpiCatalog.RejectionCategories.Select(c => new KpiReasonCount(c, categorised.Count(r => r.Category == c), Ratio(categorised.Count(r => r.Category == c), categorised.Count))).ToList();
        var approvalDates = approvals.Where(a => a.ApprovalDate.HasValue).Select(a => a.ApprovalDate!.Value).ToList();

        // ── Step C: cancellations ───────────────────────────────────────────────
        var cases = new List<KpiCancellationCase>();
        int counted = 0, cxOutside = 0, cxNoDate = 0, yes = 0, reasonMissing = 0, reasonInvalid = 0, reschedBlank = 0, reschedInvalid = 0;
        var reasonCounts = KpiCatalog.CancellationReasons.ToDictionary(r => r, _ => 0);
        foreach (var c in cancellations.OrderBy(c => c.RowNo))
        {
            if (string.IsNullOrWhiteSpace(c.PatientName)) continue;
            string? problem = null;
            var ok = false;
            if (c.CancelledOn is null) { cxNoDate++; problem = "No readable date"; }
            else if (!InWeek(c.CancelledOn)) { cxOutside++; problem = "Outside the reporting week"; }
            else ok = true;
            if (ok)
            {
                counted++;
                var reason = KpiCatalog.CancellationReasons.FirstOrDefault(r => Norm(r) == Norm(c.Reason));
                if (string.IsNullOrWhiteSpace(c.Reason)) { reasonMissing++; problem = "Reason not chosen"; }
                else if (reason is null) { reasonInvalid++; problem = "Reason not from the list"; }
                else reasonCounts[reason]++;
                var r = Norm(c.Rescheduled);
                if (r == "YES") yes++;
                else if (r == "") reschedBlank++;
                else if (r != "NO") { reschedInvalid++; problem ??= "Rescheduled is not Yes or No"; }
            }
            cases.Add(new KpiCancellationCase(c.RowNo, c.CancelledOn is null ? c.DateText : D(c.CancelledOn), c.PatientId, c.PatientName, c.Surgeon, c.ProcedureName,
                c.Reason, c.SpecifyReason, c.Rescheduled, ok, problem));
        }
        var withReason = reasonCounts.Values.Sum();
        var cxReasons = KpiCatalog.CancellationReasons.Select(r => new KpiReasonCount(r, reasonCounts[r], Ratio(reasonCounts[r], withReason))).ToList();
        double? k6 = week.ElectiveCasesPerformed is { } perf && perf + counted > 0 ? (double)counted / (perf + counted) : null;
        var k7 = Ratio(yes, counted);

        // ── KPI values ──────────────────────────────────────────────────────────
        var values = new Dictionary<string, (double? V, int? Num, int? Den, int? N)>
        {
            ["K1"] = (Ratio(opdLatest.Count(x => x.OrDone), opdLatest.Count), opdLatest.Count(x => x.OrDone), opdLatest.Count, opdLatest.Count),
            ["K2"] = (Ratio(total.DisApproved, decided), total.DisApproved, decided, decided),
            ["K3"] = (k3, null, null, reqClear.Count),
            ["K4"] = (k4, null, null, clearRes.Count),
            ["K5"] = (Ratio(opdLatest.Count(x => x.Row.OrReservationAt.HasValue), opdLatest.Count), opdLatest.Count(x => x.Row.OrReservationAt.HasValue), opdLatest.Count, opdLatest.Count),
            ["K6"] = (k6, counted, week.ElectiveCasesPerformed is { } p ? p + counted : null, counted),
            ["K7"] = (k7, yes, counted, counted),
            ["K8"] = (Ratio(erLatest.Count(x => x.OrDone), erLatest.Count), erLatest.Count(x => x.OrDone), erLatest.Count, erLatest.Count),
        };
        var kpis = KpiCatalog.All.Select(d =>
        {
            var (v, num, den, n) = values[d.Code];
            var (baseline, target) = cfg.Targets.GetValueOrDefault(d.Code);
            var stat = v is null ? "nodata" : target is null ? "none" : (d.Better == "higher" ? v >= target : v <= target) ? "on" : "off";
            return new KpiValue(d.Code, d.Name, d.Unit, d.Better, d.Method, d.Source, v, num, den, n, baseline, target, stat,
                v is null || target is null ? null : Math.Abs(v.Value - target.Value));
        }).ToList();

        // ── Data checks (the START HERE status list) ─────────────────────────────
        var checks = new List<KpiCheck>
        {
            new("Reporting week", $"{weekStart:dd/MM/yyyy} – {weekStart.AddDays(6):dd/MM/yyyy} ({(week.WeekStartFixed ? "set manually" : "automatic")})", "OK",
                "Automatic = the Sunday–Saturday week that holds most of the admission request dates."),
            new("Admission export: rows read", $"{admissions.Count:N0}", admissions.Count == 0 ? "CHECK" : "OK", "0 = no admission requests file, or no rows below its header."),
            new("Rows with a missing or unreadable AdmissionRequestDate (left out)", $"{badDate:N0}", badDate == 0 ? "OK" : "CHECK", "The export's date format changed."),
            new("Rows without an AdmissionRequestNo (left out)", $"{noNumber:N0}", noNumber == 0 ? "OK" : "CHECK", "Usually blank lines in the export."),
            new("Rows dated outside the reporting week (ignored)", $"{outside:N0}", outside == 0 ? "OK" : "CHECK", "Rows from another week. They are not counted."),
            new("Rows in surgical clinics within the week", $"{candidates.Count:N0}", "INFO", "The clinic list is on the Settings tab."),
            new("Duplicate rows removed (same AdmissionRequestNo — first row kept)", $"{candidates.Count - reqs.Count:N0}", "INFO", "Normal: the export repeats a request once per approval line."),
            new("Unique admission requests used", $"{reqs.Count:N0} (OPD {opd.Count:N0} · ER {er.Count:N0}; OR done {reqs.Count(x => x.OrDone):N0})", reqs.Count == 0 ? "CHECK" : "OK", ""),
            new("Earlier requests of the same patient set aside", $"{reqs.Count(x => !x.Latest):N0} of {reqs.Count:N0}", "INFO",
                "The conversion KPIs count each patient once: the latest request of the week."),
            new("Requests that are neither OPD nor ER", $"{reqs.Count - opd.Count - er.Count:N0}", reqs.Count - opd.Count - er.Count == 0 ? "OK" : "CHECK",
                "Unexpected value in 'Admitted From ER'. Such requests are not counted in the OPD or ER KPIs."),
            new("Clinics with surgeries this week that are NOT in the clinic list", notInList.Count == 0 ? "0" : $"{notInList.Count}: {string.Join(", ", notInList)}",
                notInList.Count == 0 ? "OK" : "LOOK", "A clinic name changed or a new surgical clinic appeared. If it belongs in scope, add it on the Settings tab."),
            new("OPD doctors not on the surgeon list (left out of the doctor rankings)", $"{extraDoctors:N0} doctors", "INFO", "Their cases still count in the KPI totals."),
            new("Approval Desk: rows read", $"{approvals.Count:N0}", approvals.Count == 0 ? "CHECK" : "OK", "0 = no Approval Desk file (use sheet 'All')."),
            new("Approval Desk: INPATIENT approvals in the surgical clinics", $"{inScope.Count:N0} (DisApproved {total.DisApproved:N0})", inScope.Count == 0 ? "CHECK" : "OK",
                "0 = no INPATIENT rows matched the clinic list."),
            new("Approval Desk: approval dates", approvalDates.Count == 0 ? "—" : $"{approvalDates.Min():dd/MM/yyyy} – {approvalDates.Max():dd/MM/yyyy}",
                approvalDates.Count > 0 && approvalDates.Min() >= weekStart && approvalDates.Max() < weekEnd ? "OK" : "LOOK",
                "LOOK = some approval dates fall outside the week: confirm the right report was uploaded."),
            new("Rejections still without a category", $"{rejections.Count - categorised.Count} of {rejections.Count}", rejections.Count - categorised.Count > 0 ? "TO DO" : "OK",
                "No rule in Settings → Rejection reason mapping matched their Last Remark. Add a rule there if they belong to a category; uncategorised rejections are left out of the reasons chart."),
            new("Cancellations in the week", $"{counted} (outside the week {cxOutside} · no readable date {cxNoDate})",
                cxNoDate > 0 ? "CHECK" : counted == 0 || cxOutside > 0 ? "LOOK" : "OK", "Dates are read day/month/year. Rows from another week are ignored."),
            new("Cancellation reason chosen", $"{counted - reasonMissing - reasonInvalid} of {counted}", reasonInvalid > 0 ? "CHECK" : reasonMissing > 0 ? "TO DO" : "OK",
                "Fill the Cancellation reason column in the file with one of: " + string.Join(", ", KpiCatalog.CancellationReasons) + "."),
            new("Rescheduled Yes / No chosen", $"{counted - reschedBlank - reschedInvalid} of {counted}", reschedInvalid > 0 ? "CHECK" : reschedBlank > 0 ? "TO DO" : "OK",
                "Blank counts as not rescheduled."),
            new("Elective cases performed this week", week.ElectiveCasesPerformed?.ToString("N0") ?? "not entered", week.ElectiveCasesPerformed is null ? "CHECK" : "OK",
                "Enter it on the week (Edit). Without it the cancellation rate stays blank."),
        };

        var summary = Summary(week, status, kpis.ToDictionary(k => k.Code, k => k.Value));
        return new KpiWeekResult(
            summary with { Status = checks.Any(c => c.Status == "CHECK") ? "CHECK" : "READY" },
            kpis,
            new KpiOpd(opdLatest.Count, opdLatest.Count(x => x.OrDone), opdClinics, conversionChart, top, bottom,
                Above(reqClear, x => x.ReqToClear!.Value, t3), Above(clearRes, x => x.ClearToRes!.Value, t4)),
            new KpiEr(erLatest.Count, erLatest.Count(x => x.OrDone), ByClinic(erLatest)),
            new KpiInsurance(statuses, decided, byClinic, clinicChart, doctorChart, reasons, rejections.Count, rejections.Count - categorised.Count, rejections),
            new KpiBooking(counted, week.ElectiveCasesPerformed, yes, k6, k7, k6 is null ? null : k6 - k6 * (k7 ?? 0), k6 is null ? null : k6 * (k7 ?? 0), cxReasons, cases),
            checks, KpiCatalog.RejectionCategories, KpiCatalog.CancellationReasons);
    }

    public static KpiWeekSummary Summary(KpiWeek w, string status, Dictionary<string, double?> kpis) =>
        new(w.Id, w.Title, D(w.WeekStart), D(w.WeekStart.AddDays(6)), w.WeekStartFixed, w.ElectiveCasesPerformed,
            w.AdmissionFile, w.AdmissionRows, w.ApprovalFile, w.ApprovalRows, w.CancellationFile, w.CancellationRows,
            w.CreatedBy, w.CreatedAt, w.UpdatedBy, w.UpdatedAt, kpis, status);
}
