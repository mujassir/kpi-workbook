namespace KpiWorkbook.Api.Formula;

/// <summary>A problem in an expression: what is wrong, and the character it is about (-1 = the whole expression).</summary>
public sealed record FormulaProblem(string Where, string Message, int Position = -1);

/// <summary>The fields the rows of a dataset hold at some step, and which of them are rows (a lookup, prev) with their own fields.</summary>
public sealed class RowSchema
{
    public HashSet<string> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, RowSchema?> Rows { get; } = new(StringComparer.OrdinalIgnoreCase);

    public RowSchema Copy()
    {
        var s = new RowSchema();
        s.Fields.UnionWith(Fields);
        foreach (var (k, v) in Rows) s.Rows[k] = v;
        return s;
    }
}

/// <summary>
/// Checks expressions before they run: syntax, unknown fields, parameters, functions and datasets, each with its position.
/// The fields of a dataset are worked out from its source and steps, so a step can only read what the steps before it made.
/// </summary>
public sealed class FormulaChecker(IReadOnlyDictionary<string, DatasetDef> datasets, IEnumerable<string> parameters)
{
    private readonly HashSet<string> _params = new(parameters.Concat(["ListA", "ListB"]), StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RowSchema> _schemas = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _building = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, HashSet<string>> Context = FormulaSources.ContextFields.GroupBy(c => c.Object, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.Select(c => c.Field).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

    public bool IsDataset(string key) => FormulaSources.Find(key) is not null || datasets.ContainsKey(key);

    /// <summary>The fields of a dataset's rows after all its steps; null when it is unknown.</summary>
    public RowSchema? Schema(string key) => Schema(key, null);

    private RowSchema? Schema(string key, List<FormulaProblem>? problems)
    {
        if (_schemas.TryGetValue(key, out var s)) return s;
        if (FormulaSources.Find(key) is { } src)
        {
            s = new RowSchema();
            s.Fields.UnionWith(src.Fields.Select(f => f.Name));
            return _schemas[key] = s;
        }
        if (!datasets.TryGetValue(key, out var ds) || !_building.Add(key)) return null;
        try
        {
            s = StepsSchema(ds, ds.Steps.Count, problems);
            if (s is not null) _schemas[key] = s;
            return s;
        }
        finally { _building.Remove(key); }
    }

    /// <summary>The fields after the first <paramref name="upTo"/> steps (checking each step's expressions when problems is given).</summary>
    public RowSchema? StepsSchema(DatasetDef ds, int upTo, List<FormulaProblem>? problems = null)
    {
        var baseSchema = Schema(ds.BaseKey, null);
        if (baseSchema is null)
        {
            problems?.Add(new FormulaProblem("Base", _building.Contains(ds.BaseKey) ? $"'{ds.BaseKey}' depends on this dataset." : $"There is no dataset or source '{ds.BaseKey}'."));
            return null;
        }
        var s = baseSchema.Copy();
        for (var i = 0; i < Math.Min(upTo, ds.Steps.Count); i++)
        {
            var st = ds.Steps[i];
            var where = $"Step {i + 1} ({st.Op})";
            void Row(string? e, string what) { if (problems is not null) CheckText(e, s, problems, $"{where} · {what}", required: true); }
            switch (st.Op)
            {
                case FormulaOps.Filter: Row(st.Expr, "condition"); break;
                case FormulaOps.Order: if (problems is not null) CheckOrder(st.OrderExpr, s, problems, $"{where} · order"); break;
                case FormulaOps.Dedupe: Row(st.KeyExpr, "key"); break;
                case FormulaOps.Derive:
                    Row(st.Expr, "expression");
                    if (string.IsNullOrWhiteSpace(st.Alias)) problems?.Add(new FormulaProblem($"{where} · field name", "Name the new field."));
                    else if (!IsName(st.Alias)) problems?.Add(new FormulaProblem($"{where} · field name", "A field name uses letters, digits and _ only, and starts with a letter."));
                    else s.Fields.Add(st.Alias);
                    break;
                case FormulaOps.Lookup:
                {
                    Row(st.KeyExpr, "this row's key");
                    var refSchema = string.IsNullOrWhiteSpace(st.RefDataset) ? null : Schema(st.RefDataset, null);
                    if (string.IsNullOrWhiteSpace(st.RefDataset)) problems?.Add(new FormulaProblem($"{where} · dataset", "Choose the dataset to look in."));
                    else if (refSchema is null) problems?.Add(new FormulaProblem($"{where} · dataset", $"There is no dataset or source '{st.RefDataset}'."));
                    else if (problems is not null) CheckText(st.RefKeyExpr, refSchema, problems, $"{where} · other dataset's key", required: true);
                    if (string.IsNullOrWhiteSpace(st.Alias) || !IsName(st.Alias)) problems?.Add(new FormulaProblem($"{where} · field name", "Name the matched row (e.g. adm)."));
                    else { s.Fields.Add(st.Alias); s.Rows[st.Alias] = refSchema; }
                    break;
                }
                case FormulaOps.Sequence:
                    Row(st.KeyExpr, "group");
                    if (problems is not null) CheckOrder(st.OrderExpr, s, problems, $"{where} · order");
                    var prev = s.Copy();
                    s.Fields.Add("seqNo");
                    s.Fields.Add("prev");
                    s.Rows["prev"] = prev;
                    break;
                case FormulaOps.Fallback:
                {
                    if (problems is not null) CheckText(st.Expr, null, problems, $"{where} · condition", required: true);
                    var other = string.IsNullOrWhiteSpace(st.RefDataset) ? null : Schema(st.RefDataset, null);
                    if (other is null) problems?.Add(new FormulaProblem($"{where} · dataset", string.IsNullOrWhiteSpace(st.RefDataset) ? "Choose the fallback dataset." : $"There is no dataset or source '{st.RefDataset}'."));
                    else s.Fields.IntersectWith(other.Fields); // either may be used: only the fields both give can be read after it
                    break;
                }
                default: problems?.Add(new FormulaProblem(where, $"Unknown step '{st.Op}'. Use one of: {string.Join(", ", FormulaOps.All)}.")); break;
            }
        }
        return s;
    }

    private static bool IsName(string s) => s.Length > 0 && char.IsLetter(s[0]) && s.All(c => char.IsLetterOrDigit(c) || c == '_');

    /// <summary>Check every step of a dataset.</summary>
    public List<FormulaProblem> CheckDataset(DatasetDef ds)
    {
        var problems = new List<FormulaProblem>();
        if (FormulaSources.Find(ds.Key) is not null) problems.Add(new FormulaProblem("Key", $"'{ds.Key}' is a source's name."));
        if (!IsName(ds.Key.Replace("_", "x"))) problems.Add(new FormulaProblem("Key", "A dataset key uses letters, digits and _ only."));
        StepsSchema(ds, ds.Steps.Count, problems);
        return problems;
    }

    /// <summary>Check a formula: its dataset and every expression in the place it runs.</summary>
    public List<FormulaProblem> CheckFormula(FormulaDef f)
    {
        var problems = new List<FormulaProblem>();
        if (!FormulaOps.Modes.Contains(f.Mode)) { problems.Add(new FormulaProblem("Mode", $"Use one of: {string.Join(", ", FormulaOps.Modes)}.")); return problems; }
        if (f.Mode == FormulaOps.NotMeasured) { CheckTemplate(f.DetailTemplate, f, null, problems); return problems; }
        RowSchema? rows = null;
        if (!string.IsNullOrWhiteSpace(f.DatasetKey))
        {
            rows = Schema(f.DatasetKey);
            if (rows is null) problems.Add(new FormulaProblem("Dataset", $"There is no dataset '{f.DatasetKey}'."));
        }
        if (f.Mode == FormulaOps.Rows)
        {
            if (string.IsNullOrWhiteSpace(f.DatasetKey)) problems.Add(new FormulaProblem("Dataset", "Choose the dataset whose rows are counted."));
            if (rows is not null)
            {
                CheckText(f.FilterExpr, rows, problems, "Rows counted", required: false);
                if (f.Aggregation == "rate") CheckText(f.NumeratorExpr, rows, problems, "Numerator", required: true);
                if (f.Aggregation is "mean" or "median") CheckText(f.ValueExpr, rows, problems, "Value", required: true);
            }
            CheckText(f.MinExpr, null, problems, "Lowest value", required: false);
            CheckText(f.MaxExpr, null, problems, "Highest value", required: false);
        }
        else
        {
            switch (f.Aggregation)
            {
                case "rate":
                    CheckText(f.NumeratorExpr, null, problems, "Numerator", required: true);
                    CheckText(f.DenominatorExpr, null, problems, "Denominator", required: true);
                    break;
                case "mean":
                    CheckText(f.NumeratorExpr, null, problems, "Sum", required: true);
                    CheckText(f.DenominatorExpr, null, problems, "Number of values", required: true);
                    break;
                default:
                    CheckText(f.ValueExpr, null, problems, f.Aggregation == "count" ? "Count" : "Values", required: true);
                    break;
            }
        }
        CheckTemplate(f.DetailTemplate, f, rows, problems);
        return problems;
    }

    /// <summary>Check one expression; row = the fields it can read (null = no row: a scalar).</summary>
    public void CheckText(string? text, RowSchema? row, List<FormulaProblem> problems, string where, bool required, IReadOnlyDictionary<string, RowSchema?>? vars = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            if (required) problems.Add(new FormulaProblem(where, "This cannot be empty."));
            return;
        }
        Node node;
        try { node = FormulaParser.Parse(text); }
        catch (FormulaException e) { problems.Add(new FormulaProblem(where, e.Message, e.Position)); return; }
        Check(node, new Ctx(row, false, null, vars), problems, where);
    }

    public void CheckOrder(string? text, RowSchema row, List<FormulaProblem> problems, string where)
    {
        if (string.IsNullOrWhiteSpace(text)) { problems.Add(new FormulaProblem(where, "This cannot be empty.")); return; }
        try
        {
            foreach (var (e, _) in FormulaParser.ParseOrder(text)) Check(e, new Ctx(row, false, null, null), problems, where);
        }
        catch (FormulaException e) { problems.Add(new FormulaProblem(where, e.Message, e.Position)); }
    }

    /// <summary>Check a detail template's {expressions}, with value, num, den, n, values and rows.</summary>
    public void CheckTemplate(string? template, FormulaDef f, RowSchema? rows, List<FormulaProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(template)) return;
        var vars = new Dictionary<string, RowSchema?>(StringComparer.OrdinalIgnoreCase)
        {
            ["value"] = null, ["num"] = null, ["den"] = null, ["n"] = null, ["values"] = null, ["rows"] = rows ?? new RowSchema(),
        };
        var i = 0;
        while (i < template.Length)
        {
            if (template[i] == '{' && i + 1 < template.Length && template[i + 1] == '{') { i += 2; continue; }
            if (template[i] != '{') { i++; continue; }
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
            if (i >= template.Length) { problems.Add(new FormulaProblem("Detail", "A { is not closed.", start - 1)); return; }
            var expr = template[start..(colon >= 0 ? colon : i)];
            var sub = new List<FormulaProblem>();
            CheckText(expr, null, sub, "Detail", required: true, vars);
            problems.AddRange(sub.Select(p => p with { Position = p.Position < 0 ? start : start + p.Position }));
            i++;
        }
    }

    private readonly record struct Ctx(RowSchema? Row, bool HasIt, RowSchema? ItRow, IReadOnlyDictionary<string, RowSchema?>? Vars);

    private void Check(Node n, Ctx c, List<FormulaProblem> problems, string where)
    {
        switch (n)
        {
            case Lit: return;
            case ListLit l: foreach (var x in l.Items) Check(x, c, problems, where); return;
            case Param p:
                if (!_params.Contains(p.Name)) problems.Add(new FormulaProblem(where, $"There is no parameter @{p.Name}.", p.Pos));
                return;
            case Ident id:
                if (Known(id.Name, c)) return;
                problems.Add(new FormulaProblem(where, IsDataset(id.Name) ? $"The dataset '{id.Name}' can only be used inside count(), sum(), mean(), median() or values()."
                    : c.Row is null && c.ItRow is null ? $"'{id.Name}' is not known here: a row's field can only be read in a step, a row filter or inside an aggregate."
                    : $"The rows have no field '{id.Name}'.", id.Pos));
                return;
            case Member m:
            {
                if (m.Target is Ident t)
                {
                    if (Context.TryGetValue(t.Name, out var fields) && !(c.Row?.Fields.Contains(t.Name) ?? false))
                    {
                        if (!fields.Contains(m.Name)) problems.Add(new FormulaProblem(where, $"{t.Name} has no field '{m.Name}' (it has {string.Join(", ", fields)}).", m.Pos));
                        return;
                    }
                    var rs = RowOf(t.Name, c);
                    if (rs is not null)
                    {
                        if (!rs.Fields.Contains(m.Name)) problems.Add(new FormulaProblem(where, $"The rows of '{t.Name}' have no field '{m.Name}'.", m.Pos));
                        return;
                    }
                }
                Check(m.Target, c, problems, where);
                return;
            }
            case Unary u: Check(u.X, c, problems, where); return;
            case IsBlank b: Check(b.X, c, problems, where); return;
            case Binary b: Check(b.L, c, problems, where); Check(b.R, c, problems, where); return;
            case Call call:
            {
                var name = call.Name;
                if (!FormulaFunctions.Names.Contains(name)) { problems.Add(new FormulaProblem(where, $"There is no function {name}().", call.Pos)); return; }
                if (!FormulaFunctions.AggregateNames.Contains(name))
                {
                    foreach (var a in call.Args) Check(a, c, problems, where);
                    return;
                }
                if (call.Args.Count == 0) { problems.Add(new FormulaProblem(where, $"{name}() needs the rows: a dataset or a list.", call.Pos)); return; }
                var src = call.Args[0];
                RowSchema? item = null;
                if (src is Ident sid && !Known(sid.Name, c) && IsDataset(sid.Name)) item = Schema(sid.Name);
                else
                {
                    Check(src, c, problems, where);
                    if (src is Ident v && c.Vars is not null && c.Vars.TryGetValue(v.Name, out var vs)) item = vs;
                }
                var inner = item is not null ? new Ctx(item, true, item, c.Vars) : new Ctx(c.Row, true, null, c.Vars);
                foreach (var a in call.Args.Skip(1)) Check(a, inner, problems, where);
                return;
            }
        }
    }

    private bool Known(string name, Ctx c) =>
        (c.Vars?.ContainsKey(name) ?? false) || (c.HasIt && string.Equals(name, "it", StringComparison.OrdinalIgnoreCase))
        || (c.Row?.Fields.Contains(name) ?? false) || Context.ContainsKey(name);

    private static RowSchema? RowOf(string name, Ctx c) =>
        c.Row is not null && c.Row.Rows.TryGetValue(name, out var rs) ? rs
        : c.HasIt && c.ItRow is not null && string.Equals(name, "it", StringComparison.OrdinalIgnoreCase) ? c.ItRow : null;
}
