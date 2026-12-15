namespace KpiWorkbook.Api.Formula;

/// <summary>One step of a dataset, as the engine runs it (see KpiDatasetStep for the ops).</summary>
public sealed record StepDef(string Op, string? Expr = null, string? KeyExpr = null, string? OrderExpr = null, string? Alias = null,
    string? RefDataset = null, string? RefKeyExpr = null, string? Notes = null);

public sealed record DatasetDef(string Key, string Name, string? Description, string BaseKey, List<StepDef> Steps);

/// <summary>A KPI's calculation, as the engine runs it (see KpiFormula for the fields).</summary>
public sealed record FormulaDef(string Code, string Aggregation, string Mode, string? DatasetKey, string? FilterExpr = null, string? NumeratorExpr = null,
    string? DenominatorExpr = null, string? ValueExpr = null, string? MinExpr = null, bool MinInclusive = true, string? MaxExpr = null, bool MaxInclusive = true,
    string? DetailTemplate = null);

public static class FormulaOps
{
    public const string Filter = "filter", Order = "order", Dedupe = "dedupe", Derive = "derive", Lookup = "lookup", Sequence = "sequence", Fallback = "fallback";
    public static readonly string[] All = [Filter, Order, Dedupe, Derive, Lookup, Sequence, Fallback];

    public const string Rows = "rows", Scalar = "scalar", NotMeasured = "not-measured";
    public static readonly string[] Modes = [Rows, Scalar, NotMeasured];
    public static readonly string[] Aggregations = ["rate", "mean", "median", "count"];

    /// <summary>What each op reads, for the editor and the checks.</summary>
    public static readonly Dictionary<string, string> Help = new()
    {
        [Filter] = "Keep the rows where Expr is true.",
        [Order] = "Sort the rows by OrderExpr (e.g. SourceWeek desc, RowNo); ties keep their order.",
        [Dedupe] = "Keep the first row of each KeyExpr value; rows with a blank key are all kept.",
        [Derive] = "Add the field Alias = Expr to every row.",
        [Lookup] = "Alias = the first row of RefDataset whose RefKeyExpr equals this row's KeyExpr (blank when none). A second lookup into the same Alias only fills the rows still blank.",
        [Sequence] = "Within each KeyExpr group, sorted by OrderExpr: add seqNo (1 = first) and prev (the row before, blank for the first).",
        [Fallback] = "When Expr is true (e.g. count(ssi_week) = 0), use the rows of RefDataset instead.",
    };
}

/// <summary>A function of the formula language, for the editor's help and autocomplete.</summary>
public sealed record FunctionDef(string Name, string Signature, string Description, bool Aggregate = false);

public static class FormulaFunctions
{
    public static readonly FunctionDef[] Catalog =
    [
        new("norm", "norm(text)", "Trimmed, spaces collapsed, upper case: compare names with it."),
        new("trim", "trim(text)", "Spaces removed at both ends."),
        new("upper", "upper(text)", "Upper case."),
        new("lower", "lower(text)", "Lower case."),
        new("stripPrefix", "stripPrefix(text)", "\"3-OB-GYNE\" → \"OB-GYNE\": the Approval Desk number prefix removed."),
        new("tidy", "tidy(text)", "Non-breaking and repeated spaces made single."),
        new("startsWith", "startsWith(text, prefix)", "True when the text starts with the prefix (case ignored)."),
        new("contains", "contains(text, part)", "True when the text contains the part (case ignored)."),
        new("mask", "mask(id)", "Only the last 3 characters shown."),
        new("number", "number(text)", "The text read as a number; blank when it is not one."),
        new("text", "text(value, format?)", "The value as text: 0.00, N0, 0.## for numbers, pct for a share, yyyy-MM-dd for dates."),
        new("len", "len(list or text)", "Number of items, or of characters."),
        new("inWeek", "inWeek(date)", "True when the date falls in the reporting week (Week.Start ≤ date < Week.End)."),
        new("date", "date(datetime)", "The day only (time removed)."),
        new("addDays", "addDays(date, days)", "The date plus days (negative goes back)."),
        new("addMinutes", "addMinutes(date, minutes)", "The date plus minutes."),
        new("days", "days(from, to)", "to − from in days (decimal); blank when either is blank."),
        new("hours", "hours(from, to)", "to − from in hours."),
        new("minutes", "minutes(from, to)", "to − from in minutes."),
        new("clockAt", "clockAt(day, clockText, after?)", "The day at a clock time written \"0825\", \"8:25\" or as a fraction of a day; the next day when that is earlier than after."),
        new("clockDiff", "clockDiff(startText, endText)", "Minutes from one clock time to the next; past midnight counts on (e.g. 2330 → 0030 = 60)."),
        new("if", "if(condition, then, else)", "then when the condition is true, otherwise else."),
        new("coalesce", "coalesce(a, b, …)", "The first value that is not blank (null)."),
        new("min", "min(a, b)", "The smaller number."),
        new("max", "max(a, b)", "The larger number."),
        new("round", "round(x, digits?)", "Rounded (halves to even, as the calculator does)."),
        new("abs", "abs(x)", "Without its sign."),
        new("ratio", "ratio(a, b)", "a ÷ b; blank when b is 0."),
        new("target", "target(code)", "The KPI's target that applies to this hospital (Settings → Targets)."),
        new("baseline", "baseline(code)", "The KPI's baseline that applies to this hospital."),
        new("cancellationCategory", "cancellationCategory(reason, specify)", "The category the cancellation reason mapping gives (Settings): the reason itself when it is a category, else the first rule that matches; else Unclassified."),
        new("isNoShow", "isNoShow(category)", "True for the cancellation category marked as the patient no-show."),
        new("count", "count(rows, condition?)", "Number of rows (of a dataset, or of a list) where the condition is true.", true),
        new("sum", "sum(rows, value?, condition?)", "Sum of the value over the rows; blanks left out.", true),
        new("mean", "mean(rows, value?, condition?)", "Mean of the value over the rows; blanks left out.", true),
        new("median", "median(rows, value?, condition?)", "Median of the value over the rows; blanks left out.", true),
        new("values", "values(rows, value, condition?)", "The list of the values (not blank) over the rows.", true),
    ];

    public static readonly HashSet<string> AggregateNames = new(Catalog.Where(f => f.Aggregate).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Names = new(Catalog.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>The names a detail template can read besides the row's fields.</summary>
    public static readonly (string Name, string Description)[] TemplateVariables =
    [
        ("value", "The KPI value"),
        ("num", "Numerator (rate) or sum (mean)"),
        ("den", "Denominator (rate) or number of values (mean)"),
        ("n", "Number of values (mean, median) or the denominator (rate) or the count"),
        ("values", "The list of the values (mean, median): e.g. median(values), count(values, it > 1)"),
        ("rows", "The rows counted (after the filter): e.g. count(rows, Origin = 'OPD')"),
    ];
}
