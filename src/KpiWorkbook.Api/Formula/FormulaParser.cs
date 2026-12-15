using System.Globalization;

namespace KpiWorkbook.Api.Formula;

/// <summary>An expression that cannot be read or checked; Position is the 0-based character it is about.</summary>
public sealed class FormulaException(string message, int position = -1) : Exception(message)
{
    public int Position { get; } = position;
}

// ── Syntax tree ──────────────────────────────────────────────────────────────

public abstract record Node(int Pos);
public sealed record Lit(int Pos, object? Value) : Node(Pos);
public sealed record ListLit(int Pos, List<Node> Items) : Node(Pos);
/// <summary>A field of the current row, a context object (Week, Hospital, Entries), a dataset (in an aggregate) or it.</summary>
public sealed record Ident(int Pos, string Name) : Node(Pos);
public sealed record Param(int Pos, string Name) : Node(Pos);
public sealed record Member(int Pos, Node Target, string Name) : Node(Pos);
public sealed record Unary(int Pos, string Op, Node X) : Node(Pos);
public sealed record Binary(int Pos, string Op, Node L, Node R) : Node(Pos);
public sealed record IsBlank(int Pos, Node X, bool Negate) : Node(Pos);
public sealed record Call(int Pos, string Name, List<Node> Args) : Node(Pos);

/// <summary>
/// The formula language: <c>norm(ClinicName) in @ListA and RequestedAt is not blank</c>.
/// <list type="bullet">
/// <item>Literals: 12, 0.5, 'text' (or "text"), true, false, null, [a, b, …].</item>
/// <item>Names: a field of the row (RequestedAt), a field of a matched row (adm.AdmittedFrom, prev.RoomOutAt), Week.Start, @parameter.</item>
/// <item>Operators, loosest first: or · and · not · = != &lt; &lt;= &gt; &gt;= in, not in, is [not] blank · ?? · + - · * / · unary -.</item>
/// <item>Functions: see FormulaFunctions.Catalog.</item>
/// </list>
/// Keywords and function names ignore case; field names ignore case.
/// </summary>
public static class FormulaParser
{
    private enum T { Num, Str, Id, Param, Sym, End }
    private sealed record Tok(T Kind, string Text, int Pos, object? Value = null);

    public static Node Parse(string text)
    {
        var p = new P(Lex(text));
        var n = p.Expr();
        p.ExpectEnd();
        return n;
    }

    /// <summary>An order list: <c>SourceWeek desc, RowNo</c>.</summary>
    public static List<(Node Expr, bool Desc)> ParseOrder(string text)
    {
        var p = new P(Lex(text));
        var list = new List<(Node, bool)>();
        do
        {
            var e = p.Expr();
            var desc = false;
            if (p.IsWord("desc")) { p.Next(); desc = true; }
            else if (p.IsWord("asc")) p.Next();
            list.Add((e, desc));
        } while (p.TrySym(","));
        p.ExpectEnd();
        return list;
    }

    private static readonly string[] Symbols = ["!=", "<>", "<=", ">=", "??", "(", ")", "[", "]", ",", ".", "=", "<", ">", "+", "-", "*", "/"];

    private static List<Tok> Lex(string s)
    {
        var toks = new List<Tok>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            var start = i;
            if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                var t = s[start..i];
                if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw new FormulaException($"'{t}' is not a number.", start);
                toks.Add(new Tok(T.Num, t, start, d));
                continue;
            }
            if (c is '\'' or '"')
            {
                var q = c;
                i++;
                var sb = new System.Text.StringBuilder();
                while (true)
                {
                    if (i >= s.Length) throw new FormulaException("A text in quotes is not closed.", start);
                    if (s[i] == q)
                    {
                        if (i + 1 < s.Length && s[i + 1] == q) { sb.Append(q); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(s[i++]);
                }
                toks.Add(new Tok(T.Str, s[start..i], start, sb.ToString()));
                continue;
            }
            if (c == '@' || char.IsLetter(c) || c == '_')
            {
                i++;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                var word = s[start..i];
                if (c == '@')
                {
                    if (word.Length == 1) throw new FormulaException("A parameter name must follow @.", start);
                    toks.Add(new Tok(T.Param, word[1..], start));
                }
                else toks.Add(new Tok(T.Id, word, start));
                continue;
            }
            var sym = Symbols.FirstOrDefault(x => string.CompareOrdinal(s, i, x, 0, x.Length) == 0);
            if (sym is null) throw new FormulaException($"Unexpected character '{c}'.", i);
            toks.Add(new Tok(T.Sym, sym == "<>" ? "!=" : sym, i));
            i += sym.Length;
        }
        toks.Add(new Tok(T.End, "", s.Length));
        return toks;
    }

    private sealed class P(List<Tok> toks)
    {
        private int _i;
        private Tok Cur => toks[_i];
        public Tok Next() => toks[_i++];
        public bool IsWord(string w) => Cur.Kind == T.Id && string.Equals(Cur.Text, w, StringComparison.OrdinalIgnoreCase);
        private bool IsWordAt(int k, string w) => _i + k < toks.Count && toks[_i + k].Kind == T.Id && string.Equals(toks[_i + k].Text, w, StringComparison.OrdinalIgnoreCase);
        private bool IsSym(string s) => Cur.Kind == T.Sym && Cur.Text == s;
        public bool TrySym(string s) { if (!IsSym(s)) return false; _i++; return true; }

        private void Expect(string s)
        {
            if (!TrySym(s)) throw new FormulaException(Cur.Kind == T.End ? $"'{s}' expected at the end." : $"'{s}' expected, found '{Cur.Text}'.", Cur.Pos);
        }

        public void ExpectEnd()
        {
            if (Cur.Kind != T.End) throw new FormulaException($"Unexpected '{Cur.Text}'.", Cur.Pos);
        }

        public Node Expr() => Or();

        private Node Or()
        {
            var l = And();
            while (IsWord("or")) { var p = Next().Pos; l = new Binary(p, "or", l, And()); }
            return l;
        }

        private Node And()
        {
            var l = Not();
            while (IsWord("and")) { var p = Next().Pos; l = new Binary(p, "and", l, Not()); }
            return l;
        }

        private Node Not()
        {
            if (IsWord("not") && !IsWordAt(1, "in")) { var p = Next().Pos; return new Unary(p, "not", Not()); }
            return Cmp();
        }

        private Node Cmp()
        {
            var l = Coalesce();
            var pos = Cur.Pos;
            if (Cur.Kind == T.Sym && Cur.Text is "=" or "!=" or "<" or "<=" or ">" or ">=")
            {
                var op = Next().Text;
                return new Binary(pos, op, l, Coalesce());
            }
            if (IsWord("in")) { Next(); return new Binary(pos, "in", l, Coalesce()); }
            if (IsWord("not") && IsWordAt(1, "in")) { Next(); Next(); return new Binary(pos, "notin", l, Coalesce()); }
            if (IsWord("is"))
            {
                Next();
                var neg = false;
                if (IsWord("not")) { Next(); neg = true; }
                if (!IsWord("blank")) throw new FormulaException("'is blank' or 'is not blank' expected.", Cur.Pos);
                Next();
                return new IsBlank(pos, l, neg);
            }
            return l;
        }

        private Node Coalesce()
        {
            var l = Add();
            while (IsSym("??")) { var p = Next().Pos; l = new Binary(p, "??", l, Add()); }
            return l;
        }

        private Node Add()
        {
            var l = Mul();
            while (IsSym("+") || IsSym("-")) { var t = Next(); l = new Binary(t.Pos, t.Text, l, Mul()); }
            return l;
        }

        private Node Mul()
        {
            var l = UnaryMinus();
            while (IsSym("*") || IsSym("/")) { var t = Next(); l = new Binary(t.Pos, t.Text, l, UnaryMinus()); }
            return l;
        }

        private Node UnaryMinus()
        {
            if (IsSym("-")) { var p = Next().Pos; return new Unary(p, "-", UnaryMinus()); }
            return Postfix();
        }

        private Node Postfix()
        {
            var n = Primary();
            while (IsSym("."))
            {
                var p = Next().Pos;
                if (Cur.Kind != T.Id) throw new FormulaException("A field name must follow '.'.", Cur.Pos);
                n = new Member(p, n, Next().Text);
            }
            return n;
        }

        private Node Primary()
        {
            var t = Cur;
            switch (t.Kind)
            {
                case T.Num: Next(); return new Lit(t.Pos, t.Value);
                case T.Str: Next(); return new Lit(t.Pos, t.Value);
                case T.Param: Next(); return new Param(t.Pos, t.Text);
                case T.Sym when t.Text == "(":
                {
                    Next();
                    var e = Expr();
                    Expect(")");
                    return e;
                }
                case T.Sym when t.Text == "[":
                {
                    Next();
                    var items = new List<Node>();
                    if (!IsSym("]"))
                        do items.Add(Expr()); while (TrySym(","));
                    Expect("]");
                    return new ListLit(t.Pos, items);
                }
                case T.Id:
                {
                    Next();
                    var w = t.Text.ToLowerInvariant();
                    if (w == "true") return new Lit(t.Pos, true);
                    if (w == "false") return new Lit(t.Pos, false);
                    if (w == "null") return new Lit(t.Pos, null);
                    if (w is "and" or "or" or "not" or "in" or "is" or "blank") throw new FormulaException($"'{t.Text}' cannot start a value.", t.Pos);
                    if (IsSym("("))
                    {
                        Next();
                        var args = new List<Node>();
                        if (!IsSym(")"))
                            do args.Add(Expr()); while (TrySym(","));
                        Expect(")");
                        return new Call(t.Pos, t.Text, args);
                    }
                    return new Ident(t.Pos, t.Text);
                }
                case T.End: throw new FormulaException("The expression ends too soon.", t.Pos);
                default: throw new FormulaException($"Unexpected '{t.Text}'.", t.Pos);
            }
        }
    }
}
