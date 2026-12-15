using System.Text.Json;
using ClosedXML.Excel;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// The KPI Engine's setup as a workbook to read and review: every KPI's definition and published formula, the published datasets
/// (one row per step) and the parameters with their values and defaults.
/// </summary>
public static class KpiEngineSetupExcel
{
    private static readonly XLColor Head = XLColor.FromHtml("#E6F2F1"), Accent = XLColor.FromHtml("#0F766E"), Faint = XLColor.FromHtml("#6B7280");

    private sealed record Col(string Name, double Width);

    public static byte[] Build(EngineSetupFile f, IReadOnlyList<KpiDefinition> defs, IReadOnlyList<KpiParameter> parameters)
    {
        using var wb = new XLWorkbook();
        var sub = $"Exported by {f.ExportedBy}, {f.ExportedAt:dd/MM/yyyy HH:mm} UTC · calculation source: "
                  + (f.CalculationSource == KpiFormulaStore.Engine ? "KPI Engine formulas" : "built-in code");
        var byCode = defs.ToDictionary(d => d.Code, StringComparer.OrdinalIgnoreCase);

        Sheet(wb.AddWorksheet("KPIs"), "KPI ENGINE — KPIS", sub,
            [new("Code", 7), new("Group", 7), new("Name", 36), new("Unit", 7), new("Better", 8), new("Aggregation", 11), new("Rolling", 8),
             new("Method", 50), new("Source", 30), new("Version", 8), new("Mode", 11), new("Dataset", 22), new("Filter", 40), new("Numerator", 40),
             new("Denominator", 30), new("Value", 36), new("Min", 14), new("Min incl.", 8), new("Max", 18), new("Max incl.", 8), new("Detail", 40), new("Notes", 40)],
            f.Kpis.Select(k =>
            {
                var d = byCode.GetValueOrDefault(k.Code);
                var x = k.Formula;
                return new object?[]
                {
                    k.Code, d?.Group, k.Definition.Name, k.Definition.Unit, k.Definition.Better, d?.Aggregation, k.Definition.Rolling ? "yes" : "no",
                    k.Definition.Method, k.Definition.SourceText, k.Version, x?.Mode ?? "no formula", x?.DatasetKey, x?.FilterExpr, x?.NumeratorExpr,
                    x?.DenominatorExpr, x?.ValueExpr, x?.MinExpr, x is null || x.MinExpr is null ? null : x.MinInclusive ? "yes" : "no",
                    x?.MaxExpr, x is null || x.MaxExpr is null ? null : x.MaxInclusive ? "yes" : "no", x?.DetailTemplate, x?.Notes,
                };
            }));

        Sheet(wb.AddWorksheet("Datasets"), "KPI ENGINE — DATASETS", sub + " · one row per step",
            [new("Dataset", 22), new("Version", 8), new("Name", 30), new("Description", 40), new("Starts from", 18), new("Step", 6), new("Op", 10),
             new("Expression", 50), new("Key", 30), new("Order", 30), new("Alias", 14), new("Ref. dataset", 18), new("Ref. key", 30), new("Notes", 40)],
            f.Datasets.SelectMany(d => d.Dataset.Steps.Count == 0
                ? [new object?[] { d.Key, d.Version, d.Dataset.Name, d.Dataset.Description, d.Dataset.BaseKey }]
                : d.Dataset.Steps.Select((s, i) => new object?[]
                {
                    d.Key, d.Version, d.Dataset.Name, d.Dataset.Description, d.Dataset.BaseKey, i + 1, s.Op, s.Expr, s.KeyExpr, s.OrderExpr,
                    s.Alias, s.RefDataset, s.RefKeyExpr, s.Notes,
                })));

        Sheet(wb.AddWorksheet("Parameters"), "KPI ENGINE — PARAMETERS", sub,
            [new("Parameter", 24), new("Label", 34), new("Type", 8), new("Value", 30), new("Default", 30), new("Changed", 9), new("Unit", 8),
             new("Min", 8), new("Max", 8), new("Description", 60)],
            parameters.Select(p => new object?[]
            {
                "@" + p.Key, p.Label, p.Type, Shown(p.ValueJson), Shown(p.DefaultJson), Compact(p.ValueJson) == Compact(p.DefaultJson) ? "no" : "yes",
                p.Unit, p.Min, p.Max, p.Description,
            }));

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Sheet(IXLWorksheet ws, string title, string sub, List<Col> cols, IEnumerable<object?[]> rows)
    {
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 11;
        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(15).Font.SetFontColor(Accent);
        ws.Cell(2, 1).Value = sub;
        ws.Cell(2, 1).Style.Font.SetFontColor(Faint);
        const int head = 4;
        for (var i = 0; i < cols.Count; i++)
        {
            var c = ws.Cell(head, i + 1);
            c.Value = cols[i].Name;
            c.Style.Font.SetBold().Fill.SetBackgroundColor(Head).Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            ws.Column(i + 1).Width = cols[i].Width;
        }
        var row = head;
        foreach (var r in rows)
        {
            row++;
            for (var i = 0; i < r.Length && i < cols.Count; i++)
            {
                var c = ws.Cell(row, i + 1);
                c.Value = r[i] switch { null => Blank.Value, int n => n, double d => d, string s => s, var o => o.ToString() };
                c.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top).Alignment.SetWrapText(true);
                c.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                c.Style.Border.BottomBorderColor = XLColor.FromHtml("#D1D5DB");
            }
        }
        if (row > head) ws.Range(head, 1, row, cols.Count).SetAutoFilter();
        ws.SheetView.Freeze(head, 1);
    }

    /// <summary>A stored JSON value as text: 30, text, or a list as "a, b".</summary>
    private static string Shown(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        return e.ValueKind == JsonValueKind.Array ? string.Join(", ", e.EnumerateArray().Select(x => x.ToString())) : e.ToString();
    }

    private static string Compact(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(doc.RootElement);
    }
}
