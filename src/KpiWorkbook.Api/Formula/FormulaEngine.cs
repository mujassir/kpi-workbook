using System.Collections.Concurrent;
using System.Text;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;

namespace KpiWorkbook.Api.Formula;

/// <summary>One hospital's stored rows and settings: what every week of it reads.</summary>
public sealed class FormulaHospital(KpiCalculator.Config config, IReadOnlyList<AdmRow> pool, IReadOnlyList<SsiRow> ssi)
{
    public KpiCalculator.Config Config { get; } = config;
    public IReadOnlyList<AdmRow> Pool { get; } = pool;
    public IReadOnlyList<SsiRow> Ssi { get; } = ssi;

    private List<FormulaRow>? _pool, _ssi;
    private readonly Dictionary<AdmRow, FormulaRow> _adm = new(ReferenceEqualityComparer.Instance);

    internal FormulaRow Adm(AdmRow a)
    {
        if (!_adm.TryGetValue(a, out var r)) _adm[a] = r = FormulaSources.Row(FormulaSources.Find(FormulaSources.Admissions)!, a);
        return r;
    }

    internal List<FormulaRow> PoolRows() => _pool ??= Pool.Select(Adm).ToList();
    internal List<FormulaRow> SsiRows() => _ssi ??= Ssi.Select(s => FormulaSources.Row(FormulaSources.Find(FormulaSources.SsiPool)!, s)).ToList();
}

/// <summary>One week's own rows (the pool and the SSI report come from the hospital).</summary>
public sealed record FormulaWeekInputs(KpiWeek Week, IReadOnlyList<AdmRow> WeekRows, IReadOnlyList<KpiApprovalRow> Approvals,
    IReadOnlyList<KpiCancellationRow> Cancellations, KpiWeekEntries Entries);

/// <summary>What one step did: rows in and out, and some of the rows it dropped (filter, dedupe).</summary>
public sealed record StepTrace(int Order, string Op, string Label, int In, int Out, List<FormulaRow> Dropped, string? Note);

/// <summary>How a dataset was built: its base, then each step.</summary>
public sealed record DatasetTrace(string Key, string BaseKey, int BaseRows, List<StepTrace> Steps, int Rows);

/// <summary>A formula's result: the aggregate (as KpiCalculator gives it), its value and detail, and the rows behind it.</summary>
public sealed record FormulaOutcome(KpiAgg Agg, double? Value, string? Detail, List<FormulaRow> Rows, List<FormulaRow> Counted, List<double> Values);

/// <summary>
/// Runs stored formulas: the datasets (by key: published ones, or drafts given for a preview) and the parameter values,
/// over one hospital's rows. Week(…) gives the context of one reporting week.
/// </summary>
public sealed class FormulaEngine(IReadOnlyDictionary<string, DatasetDef> datasets, IReadOnlyDictionary<string, object?> parameters, FormulaHospital hospital)
{
    private static readonly ConcurrentDictionary<string, Node> Parsed = new();
    private static readonly ConcurrentDictionary<string, List<(Node, bool)>> ParsedOrders = new();

    public IReadOnlyDictionary<string, DatasetDef> Datasets { get; } = datasets;
    public IReadOnlyDictionary<string, object?> Parameters { get; } = parameters;
    public FormulaHospital Hospital { get; } = hospital;

    public static Node Parse(string expr) => Parsed.GetOrAdd(expr, FormulaParser.Parse);
    public static List<(Node Expr, bool Desc)> ParseOrder(string expr) => ParsedOrders.GetOrAdd(expr, FormulaParser.ParseOrder);

    public FormulaWeek Week(FormulaWeekInputs inputs) => new(this, inputs);
}

public sealed class FormulaWeek
{
    private readonly FormulaEngine _engine;
    private readonly FormulaWeekInputs _in;
    private readonly DateTime _start, _end;
    private readonly FormulaRow _week, _hospital, _entries;
    private readonly Dictionary<string, List<FormulaRow>> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DatasetTrace> _traces = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _building = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, FormulaRow>> _lookups = new();
    private readonly List<KpiCategoryDto> _cxCats;
    private readonly HashSet<string> _noShow;

    /// <summary>Rows kept per step for previews.</summary>
    public int SampleSize { get; init; } = 8;

    internal FormulaWeek(FormulaEngine engine, FormulaWeekInputs inputs)
    {
        _engine = engine;
        _in = inputs;
        _start = inputs.Week.WeekStart.Date;
        _end = _start.AddDays(7);
        _week = new FormulaRow();
        _week.Set("Start", _start);
        _week.Set("End", _end);
        _week.Set("Title", inputs.Week.Title);
        _week.Set("ElectiveCasesPerformed", FormulaValues.Normalize(inputs.Week.ElectiveCasesPerformed));
        var cfg = engine.Hospital.Config;
        _hospital = new FormulaRow();
        _hospital.Set("Name", cfg.Hospital.Name);
        _hospital.Set("Slug", cfg.Hospital.Slug);
        _hospital.Set("CapacityHours", cfg.Ops.CapacityHours);
        _entries = new FormulaRow();
        _entries.Set("AnaesthesiaMinutes", inputs.Entries.AnaesthesiaMinutes);
        _entries.Set("AnaesthesiaCases", FormulaValues.Normalize(inputs.Entries.AnaesthesiaCases));
        _cxCats = cfg.CancellationCategories.Where(c => !string.Equals(c.Name, KpiCatalog.Unclassified, StringComparison.OrdinalIgnoreCase)).ToList();
        _noShow = _cxCats.Where(c => c.NoShow).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public KpiWeek Week => _in.Week;
    public IReadOnlyDictionary<string, DatasetTrace> Traces => _traces;

    public bool IsDataset(string key) => FormulaSources.Find(key) is not null || _engine.Datasets.ContainsKey(key);

    // ── Datasets ─────────────────────────────────────────────────────────────

    /// <summary>The rows of a source or a dataset (built once per week).</summary>
    public List<FormulaRow> Rows(string key)
    {
        if (_rows.TryGetValue(key, out var cached)) return cached;
        var src = FormulaSources.Find(key);
        if (src is not null)
        {
            var h = _engine.Hospital;
            var rows = src.Key switch
            {
                FormulaSources.Admissions => _in.WeekRows.Select(h.Adm).ToList(),
                FormulaSources.AdmissionsPool => h.PoolRows(),
                FormulaSources.SsiPool => h.SsiRows(),
                FormulaSources.Approvals => _in.Approvals.Select(a => FormulaSources.Row(src, a)).ToList(),
                _ => _in.Cancellations.Select(c => FormulaSources.Row(src, c)).ToList(),
            };
            return _rows[key] = rows;
        }
        if (!_engine.Datasets.TryGetValue(key, out var ds)) throw new FormulaException($"There is no dataset or source '{key}'.");
        if (!_building.Add(key)) throw new FormulaException($"Dataset '{key}' depends on itself.");
        try
        {
            var current = Rows(ds.BaseKey);
            var baseCount = current.Count;
            var steps = new List<StepTrace>();
            for (var i = 0; i < ds.Steps.Count; i++)
            {
                var step = ds.Steps[i];
                try { current = Apply(step, current, i + 1, steps); }
                catch (FormulaException e) { throw new FormulaException($"Dataset '{key}', step {i + 1} ({step.Op}): {e.Message}", e.Position); }
            }
            _traces[key] = new DatasetTrace(key, ds.BaseKey, baseCount, steps, current.Count);
            return _rows[key] = current;
        }
        finally { _building.Remove(key); }
    }

    /// <summary>The datasets a dataset is built from, base first, ending with itself.</summary>
    public List<string> Chain(string key)
    {
        var chain = new List<string>();
        var k = key;
        while (k is not null && _engine.Datasets.TryGetValue(k, out var ds) && !chain.Contains(k, StringComparer.OrdinalIgnoreCase))
        {
            chain.Insert(0, k);
            k = ds.BaseKey;
        }
        if (k is not null && FormulaSources.Find(k) is not null) chain.Insert(0, k);
        return chain;
    }

    private static string Need(string? s, string what) => string.IsNullOrWhiteSpace(s) ? throw new FormulaException($"{what} is empty.") : s;

    private List<FormulaRow> Apply(StepDef step, List<FormulaRow> rows, int order, List<StepTrace> trace)
    {
        var dropped = new List<FormulaRow>();
        List<FormulaRow> output;
        string label;
        string? note = null;
        switch (step.Op)
        {
            case FormulaOps.Filter:
            {
                var node = FormulaEngine.Parse(Need(step.Expr, "The condition"));
                output = new List<FormulaRow>(rows.Count);
                foreach (var r in rows)
                    if (FormulaValues.Truthy(Eval(node, new Scope(r)))) output.Add(r);
                    else if (dropped.Count < SampleSize) dropped.Add(r);
                label = step.Expr!;
                break;
            }
            case FormulaOps.Order:
            {
                var keys = FormulaEngine.ParseOrder(Need(step.OrderExpr, "The order"));
                output = rows.Select(r => (r, k: keys.Select(x => Eval(x.Expr, new Scope(r))).ToArray()))
                    .OrderBy(x => x.k, new KeyComparer(keys.Select(x => x.Desc).ToArray())).Select(x => x.r).ToList();
                label = "order by " + step.OrderExpr;
                break;
            }
            case FormulaOps.Dedupe:
            {
                var node = FormulaEngine.Parse(Need(step.KeyExpr, "The key"));
                var seen = new HashSet<string>(StringComparer.Ordinal);
                output = new List<FormulaRow>(rows.Count);
                foreach (var r in rows)
                {
                    var k = FormulaValues.Key(Eval(node, new Scope(r)));
                    if (k is null || seen.Add(k)) output.Add(r);
                    else if (dropped.Count < SampleSize) dropped.Add(r);
                }
                label = "one row per " + step.KeyExpr;
                break;
            }
            case FormulaOps.Derive:
            {
                var alias = Need(step.Alias, "The field name");
                var node = FormulaEngine.Parse(Need(step.Expr, "The expression"));
                output = rows.Select(r =>
                {
                    var c = r.Child();
                    c.Set(alias, Eval(node, new Scope(r)));
                    return c;
                }).ToList();
                label = $"{alias} = {step.Expr}";
                break;
            }
            case FormulaOps.Lookup:
            {
                var alias = Need(step.Alias, "The field name");
                var refKey = Need(step.RefDataset, "The dataset to look in");
                var keyNode = FormulaEngine.Parse(Need(step.KeyExpr, "This row's key"));
                var refNode = FormulaEngine.Parse(Need(step.RefKeyExpr, "The other dataset's key"));
                var index = LookupIndex(refKey, step.RefKeyExpr!, refNode);
                var found = 0;
                output = rows.Select(r =>
                {
                    if (r.TryGet(alias, out var had) && had is not null) { found++; return r; }
                    var c = r.Child();
                    var k = FormulaValues.Key(Eval(keyNode, new Scope(r)));
                    var m = k is not null && index.TryGetValue(k, out var hit) ? hit : null;
                    if (m is not null) found++;
                    c.Set(alias, m);
                    return c;
                }).ToList();
                label = $"{alias} = {refKey} where {step.RefKeyExpr} = {step.KeyExpr}";
                note = $"{found} of {rows.Count} rows matched";
                break;
            }
            case FormulaOps.Sequence:
            {
                var keyNode = FormulaEngine.Parse(Need(step.KeyExpr, "The group"));
                var keys = FormulaEngine.ParseOrder(Need(step.OrderExpr, "The order"));
                var cmp = new KeyComparer(keys.Select(x => x.Desc).ToArray());
                var children = rows.Select(r => r.Child()).ToList();
                foreach (var g in children.Select((r, i) => (r, i)).GroupBy(x => FormulaValues.Key(Eval(keyNode, new Scope(x.r))) ?? ""))
                {
                    FormulaRow? prev = null;
                    var n = 0;
                    foreach (var (r, _) in g.Select(x => (x.r, k: keys.Select(o => Eval(o.Expr, new Scope(x.r))).ToArray())).OrderBy(x => x.k, cmp))
                    {
                        r.Set("seqNo", (double)++n);
                        r.Set("prev", prev);
                        prev = r;
                    }
                }
                output = children;
                label = $"seqNo, prev within {step.KeyExpr} by {step.OrderExpr}";
                break;
            }
            case FormulaOps.Fallback:
            {
                var node = FormulaEngine.Parse(Need(step.Expr, "The condition"));
                var refKey = Need(step.RefDataset, "The fallback dataset");
                if (FormulaValues.Truthy(Eval(node, new Scope(null))))
                {
                    output = Rows(refKey);
                    note = $"used {refKey}";
                }
                else
                {
                    output = rows;
                    note = $"kept these rows ({refKey} not used)";
                }
                label = $"when {step.Expr}: {refKey}";
                break;
            }
            default: throw new FormulaException($"Unknown step '{step.Op}'.");
        }
        trace.Add(new StepTrace(order, step.Op, label, rows.Count, output.Count, dropped, note));
        return output;
    }

    private Dictionary<string, FormulaRow> LookupIndex(string refKey, string refExpr, Node refNode)
    {
        var id = refKey + "\u001f" + refExpr;
        if (_lookups.TryGetValue(id, out var index)) return index;
        index = new Dictionary<string, FormulaRow>(StringComparer.Ordinal);
        foreach (var r in Rows(refKey))
            if (FormulaValues.Key(Eval(refNode, new Scope(r))) is { } k) index.TryAdd(k, r);
        return _lookups[id] = index;
    }

    private sealed class KeyComparer(bool[] desc) : IComparer<object?[]>
    {
        public int Compare(object?[]? a, object?[]? b)
        {
            for (var i = 0; i < desc.Length; i++)
            {
                var c = FormulaValues.SortCompare(a![i], b![i]);
                if (c != 0) return desc[i] ? -c : c;
            }
            return 0;
        }
    }

    // ── Formulas ─────────────────────────────────────────────────────────────

    public FormulaOutcome Evaluate(FormulaDef f)
    {
        var agg = new KpiAgg(f.Aggregation);
        List<FormulaRow> pop = [], counted = [];
        var values = new List<double>();
        try
        {
            switch (f.Mode)
            {
                case FormulaOps.Rows:
                {
                    var rows = Rows(Need(f.DatasetKey, "The dataset"));
                    if (string.IsNullOrWhiteSpace(f.FilterExpr)) pop = rows;
                    else
                    {
                        var filter = FormulaEngine.Parse(f.FilterExpr);
                        pop = rows.Where(r => FormulaValues.Truthy(Eval(filter, new Scope(r)))).ToList();
                    }
                    switch (f.Aggregation)
                    {
                        case "rate":
                        {
                            var num = FormulaEngine.Parse(Need(f.NumeratorExpr, "The numerator"));
                            counted = pop.Where(r => FormulaValues.Truthy(Eval(num, new Scope(r)))).ToList();
                            agg = new KpiAgg("rate", counted.Count, pop.Count);
                            break;
                        }
                        case "count":
                            counted = pop;
                            agg = new KpiAgg("count", Sum: pop.Count);
                            break;
                        default:
                        {
                            var val = FormulaEngine.Parse(Need(f.ValueExpr, "The value"));
                            var lo = string.IsNullOrWhiteSpace(f.MinExpr) ? null : FormulaValues.Num(Eval(FormulaEngine.Parse(f.MinExpr), new Scope(null)));
                            var hi = string.IsNullOrWhiteSpace(f.MaxExpr) ? null : FormulaValues.Num(Eval(FormulaEngine.Parse(f.MaxExpr), new Scope(null)));
                            foreach (var r in pop)
                            {
                                if (FormulaValues.Num(Eval(val, new Scope(r))) is not { } v) continue;
                                if (lo is { } l && (f.MinInclusive ? v < l : v <= l)) continue;
                                if (hi is { } u && (f.MaxInclusive ? v > u : v >= u)) continue;
                                values.Add(v);
                                counted.Add(r);
                            }
                            agg = f.Aggregation == "mean" ? new KpiAgg("mean", Sum: values.Sum(), N: values.Count) : new KpiAgg("median", Samples: values.ToArray());
                            break;
                        }
                    }
                    break;
                }
                case FormulaOps.Scalar:
                {
                    if (!string.IsNullOrWhiteSpace(f.DatasetKey)) pop = Rows(f.DatasetKey);
                    double? Scalar(string? e, string what) => FormulaValues.Num(Eval(FormulaEngine.Parse(Need(e, what)), new Scope(null)));
                    switch (f.Aggregation)
                    {
                        case "rate":
                            agg = new KpiAgg("rate", Scalar(f.NumeratorExpr, "The numerator") ?? 0, Scalar(f.DenominatorExpr, "The denominator") ?? 0);
                            break;
                        case "mean":
                            agg = new KpiAgg("mean", Sum: Scalar(f.NumeratorExpr, "The sum") ?? 0, N: (int)Math.Round(Scalar(f.DenominatorExpr, "The number of values") ?? 0));
                            break;
                        case "count":
                            agg = new KpiAgg("count", Sum: Scalar(f.ValueExpr, "The count") ?? 0);
                            break;
                        default:
                        {
                            var list = Eval(FormulaEngine.Parse(Need(f.ValueExpr, "The values")), new Scope(null));
                            values = list is IEnumerable<object?> xs ? xs.Select(FormulaValues.Num).Where(x => x.HasValue).Select(x => x!.Value).ToList() : [];
                            agg = new KpiAgg("median", Samples: values.ToArray());
                            break;
                        }
                    }
                    break;
                }
                case FormulaOps.NotMeasured:
                    agg = f.Aggregation == "rate" ? new KpiAgg("rate", 0, 0) : new KpiAgg(f.Aggregation);
                    break;
                default: throw new FormulaException($"Unknown mode '{f.Mode}'.");
            }
        }
        catch (FormulaException e) when (!e.Message.StartsWith("Dataset '", StringComparison.Ordinal))
        {
            throw new FormulaException($"{f.Code}: {e.Message}", e.Position);
        }

        var value = agg.Value;
        string? detail = null;
        if (!string.IsNullOrWhiteSpace(f.DetailTemplate))
        {
            var vars = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["value"] = value,
                ["num"] = agg.Kind switch { "rate" => agg.Num, "mean" => agg.Sum, _ => (double?)agg.Sum },
                ["den"] = agg.Kind switch { "rate" => agg.Den, "mean" => agg.N, "median" => agg.Samples?.Length ?? 0, _ => (double?)null },
                ["n"] = (double)(agg.Kind switch { "rate" => (int)agg.Den, "mean" => agg.N, "median" => agg.Samples?.Length ?? 0, _ => (int)agg.Sum }),
                ["values"] = values.Select(v => (object?)v).ToList(),
                ["rows"] = pop.Select(r => (object?)r).ToList(),
            };
            try { detail = Render(f.DetailTemplate, vars); }
            catch (FormulaException e) { throw new FormulaException($"{f.Code} detail: {e.Message}", e.Position); }
        }
        return new FormulaOutcome(agg, value, detail, pop, counted, values);
    }

    /// <summary>Evaluate an expression on a row (or with no row, for a scalar).</summary>
    public object? Eval(string expr, FormulaRow? row = null, IReadOnlyDictionary<string, object?>? vars = null) =>
        Eval(FormulaEngine.Parse(expr), new Scope(row, null, false, vars));

    /// <summary>A detail template: {expression} or {expression:format} filled in; {{ and }} are braces.</summary>
    public string Render(string template, IReadOnlyDictionary<string, object?> vars)
    {
        var sb = new StringBuilder();
        var i = 0;
        while (i < template.Length)
        {
            var c = template[i];
            if (c == '{' && i + 1 < template.Length && template[i + 1] == '{') { sb.Append('{'); i += 2; continue; }
            if (c == '}' && i + 1 < template.Length && template[i + 1] == '}') { sb.Append('}'); i += 2; continue; }
            if (c != '{') { sb.Append(c); i++; continue; }
            var start = ++i;
            int depth = 0, colon = -1;
            char? quote = null;
            while (i < template.Length)
            {
                var ch = template[i];
                if (quote is { } q) { if (ch == q) quote = null; }
                else if (ch is '\'' or '"') quote = ch;
                else if (ch is '(' or '[') depth++;
                else if (ch is ')' or ']') depth--;
                else if (ch == ':' && depth == 0) colon = i;
                else if (ch == '}' && depth == 0) break;
                i++;
            }
            if (i >= template.Length) throw new FormulaException("A { in the detail is not closed.", start - 1);
            var expr = template[start..(colon >= 0 ? colon : i)];
            var fmt = colon >= 0 ? template[(colon + 1)..i].Trim() : null;
            object? v;
            try { v = Eval(FormulaEngine.Parse(expr), new Scope(null, null, false, vars)); }
            catch (FormulaException e) { throw new FormulaException(e.Message, e.Position < 0 ? start : start + e.Position); }
            sb.Append(v is string s && fmt is null ? s : FormulaValues.Format(v, fmt));
            i++;
        }
        return sb.ToString();
    }

    // ── Expressions ──────────────────────────────────────────────────────────

    private readonly record struct Scope(FormulaRow? Row, object? It = null, bool HasIt = false, IReadOnlyDictionary<string, object?>? Vars = null);

    private object? Eval(Node n, Scope s)
    {
        switch (n)
        {
            case Lit l: return l.Value;
            case ListLit l: return l.Items.Select(x => Eval(x, s)).ToList();
            case Param p: return Param(p);
            case Ident id: return Ident(id, s);
            case Member m:
            {
                var t = Eval(m.Target, s);
                return t switch
                {
                    null => null,
                    FormulaRow r => r.TryGet(m.Name, out var v) ? v : null,
                    _ => throw new FormulaException($"'{m.Name}' can only be read from a row (a lookup, prev, Week, Hospital or Entries).", m.Pos),
                };
            }
            case Unary u:
            {
                var x = Eval(u.X, s);
                if (u.Op == "not") return !FormulaValues.Truthy(x);
                return FormulaValues.Num(x) is { } d ? -d : x is null ? null : throw new FormulaException("Only a number can be negated.", u.Pos);
            }
            case IsBlank b: return FormulaValues.IsBlank(Eval(b.X, s)) != b.Negate;
            case Binary b: return Binary(b, s);
            case Call c: return Call(c, s);
            default: throw new FormulaException("Unknown expression.", n.Pos);
        }
    }

    private object? Param(Param p)
    {
        switch (p.Name.ToLowerInvariant())
        {
            case "lista": return _engine.Hospital.Config.ClinicsA.Select(c => (object?)KpiCalculator.Norm(c)).ToList();
            case "listb": return _engine.Hospital.Config.ClinicsB.Select(c => (object?)KpiCalculator.Norm(KpiCalculator.StripPrefix(c))).ToList();
        }
        if (_engine.Parameters.TryGetValue(p.Name, out var v)) return v;
        throw new FormulaException($"There is no parameter @{p.Name}.", p.Pos);
    }

    private object? Ident(Ident id, Scope s)
    {
        if (s.Vars is not null && s.Vars.TryGetValue(id.Name, out var v)) return v;
        if (s.HasIt && string.Equals(id.Name, "it", StringComparison.OrdinalIgnoreCase)) return s.It;
        if (s.Row is not null && s.Row.TryGet(id.Name, out v)) return v;
        switch (id.Name.ToLowerInvariant())
        {
            case "week": return _week;
            case "hospital": return _hospital;
            case "entries": return _entries;
        }
        if (IsDataset(id.Name)) throw new FormulaException($"The dataset '{id.Name}' can only be used inside count(), sum(), mean(), median() or values().", id.Pos);
        throw new FormulaException(s.Row is null ? $"'{id.Name}' is not known here: a row's field can only be read inside a dataset step, a row filter or an aggregate."
            : $"The rows have no field '{id.Name}'.", id.Pos);
    }

    private object? Binary(Binary b, Scope s)
    {
        switch (b.Op)
        {
            case "and": return FormulaValues.Truthy(Eval(b.L, s)) && FormulaValues.Truthy(Eval(b.R, s));
            case "or": return FormulaValues.Truthy(Eval(b.L, s)) || FormulaValues.Truthy(Eval(b.R, s));
            case "??": return Eval(b.L, s) ?? Eval(b.R, s);
        }
        var l = Eval(b.L, s);
        var r = Eval(b.R, s);
        switch (b.Op)
        {
            case "=": return FormulaValues.Eq(l, r);
            case "!=": return !FormulaValues.Eq(l, r);
            case "<": return FormulaValues.Compare(l, r) is < 0;
            case "<=": return FormulaValues.Compare(l, r) is <= 0;
            case ">": return FormulaValues.Compare(l, r) is > 0;
            case ">=": return FormulaValues.Compare(l, r) is >= 0;
            case "in" or "notin":
            {
                var found = r switch
                {
                    null => false,
                    IEnumerable<object?> list => list.Any(x => FormulaValues.Eq(l, x)),
                    string str => l is not null && str.Contains(FormulaValues.Format(l, null), StringComparison.OrdinalIgnoreCase),
                    _ => throw new FormulaException("'in' needs a list on its right, e.g. [ 'OPD', 'ER' ] or @ListA.", b.Pos),
                };
                return b.Op == "in" ? found : !found;
            }
            case "+":
                if (l is string || r is string) return (l is null ? "" : FormulaValues.Format(l, null)) + (r is null ? "" : FormulaValues.Format(r, null));
                if (l is DateTime || r is DateTime) throw new FormulaException("Add to a date with addDays() or addMinutes().", b.Pos);
                return Arith(l, r, b, (x, y) => x + y);
            case "-":
                if (l is DateTime || r is DateTime) throw new FormulaException("Subtract dates with days(), hours() or minutes().", b.Pos);
                return Arith(l, r, b, (x, y) => x - y);
            case "*": return Arith(l, r, b, (x, y) => x * y);
            case "/": return Arith(l, r, b, (x, y) => y == 0 ? null : x / y);
            default: throw new FormulaException($"Unknown operator {b.Op}.", b.Pos);
        }
    }

    private static object? Arith(object? l, object? r, Binary b, Func<double, double, double?> f)
    {
        if (l is null || r is null) return null;
        if (FormulaValues.Num(l) is { } x && FormulaValues.Num(r) is { } y) return f(x, y);
        throw new FormulaException($"'{b.Op}' needs numbers.", b.Pos);
    }

    private static string? Text(object? v) => v switch { null => null, string s => s, _ => FormulaValues.Format(v, null) };
    private static DateTime? Date(object? v) => v as DateTime?;

    private void Args(Call c, int min, int max)
    {
        if (c.Args.Count < min || c.Args.Count > max)
            throw new FormulaException(min == max ? $"{c.Name}() takes {min} value(s)." : $"{c.Name}() takes {min} to {max} values.", c.Pos);
    }

    private object? Call(Call c, Scope s)
    {
        var name = c.Name.ToLowerInvariant();
        if (FormulaFunctions.AggregateNames.Contains(name)) return Aggregate(name, c, s);
        switch (name)
        {
            case "if":
                Args(c, 3, 3);
                return FormulaValues.Truthy(Eval(c.Args[0], s)) ? Eval(c.Args[1], s) : Eval(c.Args[2], s);
            case "coalesce":
                foreach (var a in c.Args)
                    if (Eval(a, s) is { } v) return v;
                return null;
        }
        var x = c.Args.Select(a => Eval(a, s)).ToList();
        switch (name)
        {
            case "norm": Args(c, 1, 1); return KpiCalculator.Norm(Text(x[0]));
            case "trim": Args(c, 1, 1); return Text(x[0])?.Trim();
            case "upper": Args(c, 1, 1); return Text(x[0])?.ToUpperInvariant();
            case "lower": Args(c, 1, 1); return Text(x[0])?.ToLowerInvariant();
            case "stripprefix": Args(c, 1, 1); return KpiCalculator.StripPrefix(Text(x[0]));
            case "tidy": Args(c, 1, 1); return KpiCalculator.Tidy(Text(x[0]));
            case "startswith": Args(c, 2, 2); return Text(x[0]) is { } a && Text(x[1]) is { } p && a.StartsWith(p, StringComparison.OrdinalIgnoreCase);
            case "contains": Args(c, 2, 2); return Text(x[0]) is { } h && Text(x[1]) is { } part && h.Contains(part, StringComparison.OrdinalIgnoreCase);
            case "mask": Args(c, 1, 1); return KpiCalculator.Mask(Text(x[0]));
            case "number":
                Args(c, 1, 1);
                return FormulaValues.Num(x[0]) ?? (double.TryParse(Text(x[0]), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null);
            case "text": Args(c, 1, 2); return FormulaValues.Format(x[0], x.Count > 1 ? Text(x[1]) : null);
            case "len":
                Args(c, 1, 1);
                return x[0] switch { null => 0d, string str => str.Length, System.Collections.ICollection col => col.Count, _ => 1d };
            case "inweek": Args(c, 1, 1); return Date(x[0]) is { } w && w >= _start && w < _end;
            case "date": Args(c, 1, 1); return Date(x[0])?.Date;
            case "adddays": Args(c, 2, 2); return Date(x[0]) is { } d1 && FormulaValues.Num(x[1]) is { } n1 ? d1.AddDays(n1) : null;
            case "addminutes": Args(c, 2, 2); return Date(x[0]) is { } d2 && FormulaValues.Num(x[1]) is { } n2 ? d2.AddMinutes(n2) : null;
            case "days": Args(c, 2, 2); return Date(x[0]) is { } f1 && Date(x[1]) is { } t1 ? (t1 - f1).TotalDays : null;
            case "hours": Args(c, 2, 2); return Date(x[0]) is { } f2 && Date(x[1]) is { } t2 ? (t2 - f2).TotalHours : null;
            case "minutes": Args(c, 2, 2); return Date(x[0]) is { } f3 && Date(x[1]) is { } t3 ? (t3 - f3).TotalMinutes : null;
            case "clockat":
            {
                Args(c, 2, 3);
                if (Date(x[0]) is not { } day || KpiCalculator.Clock(Text(x[1])) is not { } t) return null;
                var at = day + t;
                if (x.Count > 2 && Date(x[2]) is { } after && at < after) at = at.AddDays(1);
                return at;
            }
            case "clockdiff":
            {
                Args(c, 2, 2);
                if (KpiCalculator.Clock(Text(x[0])) is not { } a1 || KpiCalculator.Clock(Text(x[1])) is not { } b1) return null;
                var m = (b1 - a1).TotalMinutes;
                return m < 0 ? m + 1440 : m;
            }
            case "min":
                Args(c, 2, 2);
                return FormulaValues.Num(x[0]) is { } p1 && FormulaValues.Num(x[1]) is { } q1 ? Math.Min(p1, q1) : FormulaValues.Num(x[0]) ?? FormulaValues.Num(x[1]);
            case "max":
                Args(c, 2, 2);
                return FormulaValues.Num(x[0]) is { } p2 && FormulaValues.Num(x[1]) is { } q2 ? Math.Max(p2, q2) : FormulaValues.Num(x[0]) ?? FormulaValues.Num(x[1]);
            case "round":
                Args(c, 1, 2);
                return FormulaValues.Num(x[0]) is { } r1 ? Math.Round(r1, x.Count > 1 ? (int)(FormulaValues.Num(x[1]) ?? 0) : 0) : null;
            case "abs": Args(c, 1, 1); return FormulaValues.Num(x[0]) is { } a2 ? Math.Abs(a2) : null;
            case "ratio":
                Args(c, 2, 2);
                return FormulaValues.Num(x[0]) is { } nn && FormulaValues.Num(x[1]) is { } dd && dd != 0 ? nn / dd : null;
            case "target": Args(c, 1, 1); return _engine.Hospital.Config.Targets.GetValueOrDefault(Text(x[0]) ?? "").Target;
            case "baseline": Args(c, 1, 1); return _engine.Hospital.Config.Targets.GetValueOrDefault(Text(x[0]) ?? "").Baseline;
            case "cancellationcategory":
                Args(c, 2, 2);
                return KpiCalculator.CancellationCategory(Text(x[0]), Text(x[1]), _cxCats, _engine.Hospital.Config.CancellationRules).Category;
            case "isnoshow": Args(c, 1, 1); return Text(x[0]) is { } cat && _noShow.Contains(cat);
            default: throw new FormulaException($"There is no function {c.Name}().", c.Pos);
        }
    }

    /// <summary>count / sum / mean / median / values over the rows of a dataset or the items of a list (each item is it).</summary>
    private object? Aggregate(string name, Call c, Scope s)
    {
        if (c.Args.Count == 0) throw new FormulaException($"{c.Name}() needs the rows: a dataset or a list.", c.Pos);
        IEnumerable<object?> items;
        var src = c.Args[0];
        if (src is Ident id && !(s.Vars?.ContainsKey(id.Name) ?? false) && !(s.Row?.TryGet(id.Name, out _) ?? false) && IsDataset(id.Name))
            items = Rows(id.Name);
        else
            items = Eval(src, s) switch
            {
                null => [],
                IEnumerable<object?> list => list,
                _ => throw new FormulaException($"{c.Name}() needs the rows: a dataset or a list.", src.Pos),
            };
        Scope Item(object? o) => o is FormulaRow r ? new Scope(r, r, true, s.Vars) : new Scope(s.Row, o, true, s.Vars);

        if (name == "count")
        {
            Args(c, 1, 2);
            return (double)(c.Args.Count == 1 ? items.Count() : items.Count(o => FormulaValues.Truthy(Eval(c.Args[1], Item(o)))));
        }
        if (name == "values") Args(c, 2, 3);
        else Args(c, 1, 3);
        var nums = new List<double>();
        foreach (var o in items)
        {
            var sc = Item(o);
            if (c.Args.Count == 3 && !FormulaValues.Truthy(Eval(c.Args[2], sc))) continue;
            var v = c.Args.Count >= 2 ? Eval(c.Args[1], sc) : o;
            if (FormulaValues.Num(v) is { } d) nums.Add(d);
        }
        return name switch
        {
            "sum" => nums.Sum(),
            "mean" => nums.Count == 0 ? null : nums.Average(),
            "median" => KpiMath.Median(nums),
            _ => nums.Select(d => (object?)d).ToList(),
        };
    }
}
