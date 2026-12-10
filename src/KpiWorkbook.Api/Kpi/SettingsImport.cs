using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>A rejection the workbook categorised by hand that the current mapping gives another category (or none).</summary>
public sealed record RuleMismatch(string? ApprovalNo, string Remark, string WorkbookCategory, string? MappingCategory);
/// <summary>How the current rejection mapping compares with the categories chosen in the workbook's Rejection Reasons tab.</summary>
public sealed record RuleCheck(int Categorised, int Agree, List<RuleMismatch> Mismatches);
/// <summary>
/// What a WDS workbook (ORT002) holds for the settings. A null list (or a target missing from Targets) means the workbook
/// did not have it: that section is left as it is.
/// </summary>
public sealed record SettingsImportPreview(string FileName, List<string>? Clinics, List<KpiTargetDto> Targets, List<KpiSurgeonDto>? Surgeons,
    RuleCheck? Rules, List<string> Notes);

/// <summary>
/// Reads the settings from the WDS weekly KPI workbook:
/// the clinics (Settings, column B under "Surgical clinics in scope"), the surgeon roster (Settings, the "Surgeon — name as in
/// the surgeons reference" block: name, employee #, specialty, name in the reports), and each KPI's baseline and target (KPI Ref,
/// columns Baseline and Target of each process block). Nothing is stored.
/// </summary>
public static class SettingsImport
{
    public static SettingsImportPreview Read(string fileName, Stream content, IReadOnlyList<KpiRuleDto> currentRules)
    {
        List<KpiSheet> sheets;
        try { sheets = KpiFileReader.Read(fileName, content); }
        catch (KpiFileException e) { throw AppError.Invalid(e.Message); }
        var notes = new List<string>();
        var settings = Sheet(sheets, "Settings");
        var kpiRef = Sheet(sheets, "KPI Ref");
        if (settings is null && kpiRef is null)
            throw AppError.Invalid($"{fileName} is not a WDS KPI workbook: it has neither a Settings tab nor a KPI Ref tab.");

        List<string>? clinics = null;
        List<KpiSurgeonDto>? surgeons = null;
        if (settings is null) notes.Add("No Settings tab: clinics and surgeons are left as they are.");
        else
        {
            clinics = Clinics(settings);
            if (clinics is null) notes.Add("Settings tab: no \"Surgical clinics in scope\" list found; clinics are left as they are.");
            surgeons = Surgeons(settings);
            if (surgeons is null) notes.Add("Settings tab: no surgeon list found; the roster is left as it is.");
        }
        var targets = kpiRef is null ? [] : Targets(kpiRef);
        if (kpiRef is null) notes.Add("No KPI Ref tab: baselines and targets are left as they are.");
        var missing = KpiCatalog.All.Where(d => WdsCodes.Contains(d.Code) && targets.All(t => t.Code != d.Code)).Select(d => d.Code).ToList();
        if (kpiRef is not null && missing.Count > 0) notes.Add($"KPI Ref has no row for {string.Join(", ", missing)}: kept as they are.");

        var rejections = Sheet(sheets, "Rejection Reasons");
        var rules = rejections is null ? null : CheckRules(rejections, currentRules);
        notes.Add("The rejection mapping is not imported: the workbook has no rules, only a category chosen on each row. The check below compares the current mapping with those rows.");
        return new SettingsImportPreview(fileName, clinics, targets, surgeons, rules, notes);
    }

    public static KpiSheet? Sheet(List<KpiSheet> sheets, string name) =>
        sheets.FirstOrDefault(s => string.Equals(s.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));

    public static string? At(object?[] row, int col) => col >= 0 && col < row.Length ? KpiFileReader.Text(row[col])?.Trim() : null;

    /// <summary>(row, col) of the first cell whose text starts with <paramref name="prefix"/>.</summary>
    private static (int Row, int Col)? Find(KpiSheet s, string prefix, int maxRows = 40)
    {
        for (var r = 0; r < Math.Min(maxRows, s.Rows.Count); r++)
            for (var c = 0; c < s.Rows[r].Length; c++)
                if (At(s.Rows[r], c) is { } t && t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return (r, c);
        return null;
    }

    private static List<string>? Clinics(KpiSheet s)
    {
        if (Find(s, "Surgical clinics in scope") is not var (row, col)) return null;
        var list = new List<string>();
        for (var r = row + 1; r < s.Rows.Count && At(s.Rows[r], col) is { } name; r++) list.Add(name);
        return list.Count > 0 ? list.Distinct(StringComparer.OrdinalIgnoreCase).ToList() : null;
    }

    /// <summary>
    /// The roster block: "Surgeon — name as in the surgeons reference" heads the name column; employee # and specialty follow it,
    /// and the name as the reports spell it is the last of the block's name columns (Z, falling back to Y).
    /// </summary>
    private static List<KpiSurgeonDto>? Surgeons(KpiSheet s)
    {
        if (Find(s, "Surgeon") is not var (row, col)) return null;
        var head = s.Rows[row];
        int Col(string prefix, int fallback)
        {
            for (var c = col; c < Math.Min(head.Length, col + 10); c++)
                if (At(head, c) is { } t && t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return c;
            return fallback;
        }
        var emp = Col("Employee", col + 1);
        var spec = Col("Specialty", col + 2);
        var list = new List<KpiSurgeonDto>();
        for (var r = row + 1; r < s.Rows.Count; r++)
        {
            var name = At(s.Rows[r], col);
            if (name is null) { if (At(s.Rows[r], col - 1) is null) break; continue; }
            list.Add(new KpiSurgeonDto(Guid.Empty, name, At(s.Rows[r], col + 6) ?? At(s.Rows[r], col + 5), At(s.Rows[r], emp), At(s.Rows[r], spec)));
        }
        return list.Count > 0 ? list : null;
    }

    /// <summary>The KPIs the WDS workbook's KPI Ref tab holds (its KPI 2–8 are the specification's A2–A8; its KPI 1, clinic conversion, was removed in v1.1).</summary>
    private static readonly string[] WdsCodes = ["A2", "A3", "A4", "A5", "A6", "A7", "A8"];

    /// <summary>The workbook's rejection categories, by the specification's names.</summary>
    private static string SpecCategory(string c) => c.Trim() switch
    {
        var x when x.Equals("Need Medical Justification", StringComparison.OrdinalIgnoreCase) => "Medical",
        var x when x.Equals("Wrong Code", StringComparison.OrdinalIgnoreCase) => "Technical",
        var x when x.Equals("Others", StringComparison.OrdinalIgnoreCase) => "Unclassified",
        var x => x,
    };

    /// <summary>A KPI row of the KPI Ref tab: its code, row index, and the Baseline and Target columns of its block's header.</summary>
    public sealed record KpiRefRow(string Code, int Row, int BaseCol, int TargetCol);

    /// <summary>
    /// KPI Ref: three process blocks, each with rows numbered 1, 2, … under a header row (# · KPI · … · Baseline · … · Target).
    /// OPD 1 (clinic conversion, A1 before spec v1.1) is left out.
    /// </summary>
    public static List<KpiRefRow> KpiRefRows(KpiSheet s)
    {
        var codes = new Dictionary<(string Block, int No), string>
        {
            [("OPD", 2)] = "A2", [("OPD", 3)] = "A3", [("OPD", 4)] = "A4", [("OPD", 5)] = "A5",
            [("DISCHARGE", 1)] = "A6", [("DISCHARGE", 2)] = "A7", [("ER", 1)] = "A8",
        };
        var found = new List<KpiRefRow>();
        string? block = null;
        int noCol = -1, baseCol = -1, targetCol = -1;
        for (var r = 0; r < s.Rows.Count; r++)
        {
            var row = s.Rows[r];
            var texts = row.Select((c, i) => (i, t: KpiFileReader.Text(c)?.Trim())).Where(x => x.t is not null).ToList();
            var process = texts.FirstOrDefault(x => x.t!.StartsWith("PROCESS", StringComparison.OrdinalIgnoreCase)).t;
            if (process is not null)
            {
                block = process.Contains("DISCHARGE", StringComparison.OrdinalIgnoreCase) ? "DISCHARGE"
                    : process.Contains("ER ADMISSION", StringComparison.OrdinalIgnoreCase) ? "ER"
                    : process.Contains("OPD", StringComparison.OrdinalIgnoreCase) ? "OPD" : null;
                continue;
            }
            if (texts.Any(x => x.t == "#") && texts.Any(x => x.t == "Baseline"))
            {
                noCol = texts.First(x => x.t == "#").i;
                baseCol = texts.First(x => x.t == "Baseline").i;
                targetCol = texts.FirstOrDefault(x => x.t == "Target").i;
                continue;
            }
            if (block is null || noCol < 0 || !int.TryParse(At(row, noCol), out var no) || !codes.TryGetValue((block, no), out var code)) continue;
            if (found.All(f => f.Code != code)) found.Add(new KpiRefRow(code, r, baseCol, targetCol));
        }
        return found;
    }

    private static List<KpiTargetDto> Targets(KpiSheet s)
    {
        var found = KpiRefRows(s).ToDictionary(r => r.Code, r => (Baseline: Number(s.Rows[r.Row], r.BaseCol), Target: r.TargetCol > 0 ? Number(s.Rows[r.Row], r.TargetCol) : null));
        return KpiCatalog.All.Where(d => found.ContainsKey(d.Code))
            .Select(d => new KpiTargetDto(d.Code, d.Group, d.Name, d.Unit, d.Better, found[d.Code].Baseline, found[d.Code].Target)).ToList();
    }

    public static double? Number(object?[] row, int col) =>
        col >= 0 && col < row.Length ? row[col] switch
        {
            double d => d,
            int i => i,
            decimal m => (double)m,
            string t when double.TryParse(t.Trim().TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                => t.Trim().EndsWith('%') ? v / 100 : v,
            _ => null,
        } : null;

    private static RuleCheck? CheckRules(KpiSheet s, IReadOnlyList<KpiRuleDto> rules)
    {
        if (Find(s, "Approval No") is not var (row, noCol)) return null;
        var head = s.Rows[row];
        int Col(string prefix) => Enumerable.Range(0, head.Length).FirstOrDefault(c => At(head, c)?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true, -1);
        var remarkCol = Col("Rejection reason");
        var catCol = Col("Category");
        if (remarkCol < 0 || catCol < 0) return null;
        int categorised = 0, agree = 0;
        var mismatches = new List<RuleMismatch>();
        for (var r = row + 1; r < s.Rows.Count; r++)
        {
            var remark = At(s.Rows[r], remarkCol);
            var cat = At(s.Rows[r], catCol) is { } c ? SpecCategory(c) : null;
            if (remark is null || cat is null) continue;
            categorised++;
            var mapped = KpiCalculator.MatchRule(remark, rules)?.Category;
            if (string.Equals(mapped, cat, StringComparison.OrdinalIgnoreCase)) agree++;
            else mismatches.Add(new RuleMismatch(At(s.Rows[r], noCol), remark, cat, mapped));
        }
        return new RuleCheck(categorised, agree, mismatches);
    }
}
