namespace KpiWorkbook.Api.Data;

// KPI formulas held in the database (Settings → KPI formulas). Every KPI's logic is stored as data: a dataset (a source and
// ordered steps) and a formula (an aggregation with expressions and @parameters). They are seeded from Kpi/formulas.json to
// mirror KpiCalculator exactly; a parity check compares the two. The dashboards still use KpiCalculator (Engine = "code").

/// <summary>What a KPI is: its name, unit, direction and description. One row per KPI code.</summary>
public class KpiDefinition
{
    public string Code { get; set; } = "";
    /// <summary>A headline · B data quality · C intra-op · D supporting.</summary>
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>% · days · min · hours · count.</summary>
    public string Unit { get; set; } = "";
    /// <summary>higher · lower · none.</summary>
    public string Better { get; set; } = "";
    /// <summary>rate · mean · median · count: how hospitals and weeks add up.</summary>
    public string Aggregation { get; set; } = "";
    /// <summary>The method as people read it; {@param} shows a parameter's value.</summary>
    public string Method { get; set; } = "";
    public string SourceText { get; set; } = "";
    public bool Rolling { get; set; }
    public int SortOrder { get; set; }
    /// <summary>code: the dashboards use KpiCalculator · formula: they use the stored formula (a later release).</summary>
    public string Engine { get; set; } = "code";
    /// <summary>Hash of the seeded content; differs from the row's own hash once an admin edits it.</summary>
    public string? SeedHash { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>One version of a KPI's calculation. At most one draft and one published version per code; the others are archived.</summary>
public class KpiFormula
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public int Version { get; set; }
    /// <summary>draft · published · archived.</summary>
    public string Status { get; set; } = "";
    /// <summary>rows (over one dataset) · scalar (aggregates across datasets) · not-measured.</summary>
    public string Mode { get; set; } = "";
    public string? DatasetKey { get; set; }
    /// <summary>rows: the rows counted (the denominator of a rate, the cases of a mean). Blank = every row.</summary>
    public string? FilterExpr { get; set; }
    /// <summary>rows · rate: the rows of the filter that count in the numerator. scalar: the numerator (rate) or the sum (mean).</summary>
    public string? NumeratorExpr { get; set; }
    /// <summary>scalar: the denominator (rate) or the number of cases (mean).</summary>
    public string? DenominatorExpr { get; set; }
    /// <summary>rows · mean / median: the value of a row. scalar · count: the count; scalar · median: the list of values.</summary>
    public string? ValueExpr { get; set; }
    /// <summary>Values outside the range are left out (rows · mean / median). Expressions, e.g. 0 or @maxCaseMinutes.</summary>
    public string? MinExpr { get; set; }
    public bool MinInclusive { get; set; } = true;
    public string? MaxExpr { get; set; }
    public bool MaxInclusive { get; set; } = true;
    /// <summary>The figure's detail line; {expression} or {expression:format} are filled in.</summary>
    public string? DetailTemplate { get; set; }
    public string? Notes { get; set; }
    public string? SeedHash { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? PublishedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
}

/// <summary>One version of a named set of rows: a base (a source or another dataset) and its steps (KpiDatasetStep).</summary>
public class KpiDataset
{
    public Guid Id { get; set; }
    public string Key { get; set; } = "";
    public int Version { get; set; }
    public string Status { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>A source (admissions, admissions_pool, ssi_pool, approvals, cancellations) or another dataset's key.</summary>
    public string BaseKey { get; set; } = "";
    public string? SeedHash { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? PublishedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
}

/// <summary>
/// One step of a dataset version, applied in Order: filter (Expr) · order (OrderExpr) · dedupe (KeyExpr) · derive (Alias = Expr) ·
/// lookup (Alias = the first row of RefDataset whose RefKeyExpr equals KeyExpr; kept when already found) · sequence (partition
/// KeyExpr, order OrderExpr: adds seqNo and prev) · fallback (when Expr is true, the rows of RefDataset instead).
/// </summary>
public class KpiDatasetStep
{
    public Guid Id { get; set; }
    public Guid DatasetId { get; set; }
    public int Order { get; set; }
    public string Op { get; set; } = "";
    public string? Expr { get; set; }
    public string? KeyExpr { get; set; }
    public string? OrderExpr { get; set; }
    public string? Alias { get; set; }
    public string? RefDataset { get; set; }
    public string? RefKeyExpr { get; set; }
    public string? Notes { get; set; }
}

/// <summary>A threshold or list a formula reads as @Key.</summary>
public class KpiParameter
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>number · text · list.</summary>
    public string Type { get; set; } = "";
    public string ValueJson { get; set; } = "null";
    public string DefaultJson { get; set; } = "null";
    public string? Unit { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public string? SeedHash { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>The data dictionary: a field a source's rows hold, for the editor.</summary>
public class KpiField
{
    public Guid Id { get; set; }
    public string Source { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>text · number · date · bool.</summary>
    public string Type { get; set; } = "";
    /// <summary>column · rowjson (a column of the export read from RowJson) · built-in.</summary>
    public string Origin { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// A setting of the KPI Engine as a whole, by key. "calculationSource" says which calculation the app should use for the KPIs: "code"
/// (the built-in calculation) or "engine" (the stored formulas). Today it is a stored choice only: nothing reads it to calculate.
/// </summary>
public class KpiEngineSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// One change to the KPI Engine that affects the KPI values: the calculation source switched, a formula or dataset published,
/// parameters or a definition saved, or a setup file imported. The Engine settings page lists them, newest first.
/// </summary>
public class KpiEngineChange
{
    public Guid Id { get; set; }
    public DateTime At { get; set; }
    public string By { get; set; } = "";
    /// <summary>source · formula · dataset · parameters · definition · import.</summary>
    public string Kind { get; set; } = "";
    /// <summary>What changed: a KPI code, a dataset key, a file name; blank for the engine as a whole.</summary>
    public string Subject { get; set; } = "";
    public string Summary { get; set; } = "";
    /// <summary>The lines behind the summary (a list of texts as JSON), e.g. each item an import changed.</summary>
    public string? DetailsJson { get; set; }
}

/// <summary>The last parity check of a KPI: its published formula against the coded calculation on every stored week.</summary>
public class KpiParityResult
{
    public string Code { get; set; } = "";
    public DateTime CheckedAt { get; set; }
    public int Weeks { get; set; }
    public int Matches { get; set; }
    /// <summary>The first mismatches as JSON: week, hospital, formula value, coded value.</summary>
    public string? MismatchesJson { get; set; }
}

/// <summary>
/// The KPI tiles of one dashboard section (overview, opd, er, booking, intraop, supporting, quality), in order, as a group admin
/// arranged them. A section with no row shows its default tiles. One layout for the group: every hospital sees it.
/// </summary>
public class KpiDashboardLayout
{
    public string Section { get; set; } = "";
    /// <summary>The KPI codes as JSON, in tile order.</summary>
    public string CodesJson { get; set; } = "[]";
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// A custom dashboard, under "Custom dashboards" in the menu: its title and its layout (KPI sections and list widgets). Seeded once
/// as copies of the app's own dashboard pages (which stay as they are); group admins add, edit, lay out, retire (out of the menu,
/// kept) and delete them. One set for the group: every hospital sees them.
/// </summary>
public class KpiDashboardPage
{
    /// <summary>The page's address: /dashboards/{Key}.</summary>
    public string Key { get; set; } = "";
    /// <summary>Its name in the menu.</summary>
    public string Label { get; set; } = "";
    public string Title { get; set; } = "";
    public string Purpose { get; set; } = "";
    public string Icon { get; set; } = "dashboard";
    public int SortOrder { get; set; }
    /// <summary>active · retired (out of the menu; group admins still open it).</summary>
    public string Status { get; set; } = "active";
    /// <summary>A copy of one of the app's own pages, made by the seed: "Default widgets" brings back that page's layout.</summary>
    public bool Seeded { get; set; }
    /// <summary>The layout as JSON (DashboardLayoutJson).</summary>
    public string? LayoutJson { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// A KPI group (A headline, B data quality, C intra-op, D supporting, and any a group admin adds): its name and its place in
/// the order the dashboards, settings and KPI Engine list the groups in. The built-in groups can be renamed, not deleted.
/// </summary>
public class KpiGroupDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}
