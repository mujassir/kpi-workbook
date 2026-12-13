using System.Text;
using ClosedXML.Excel;
using KpiWorkbook.Api.Kpi;

namespace KpiWorkbook.Tests;

/// <summary>
/// The second cancellation layout: the "OR Data request" workbook's tab "Source5 (Cancelation Same day)", read by header name.
/// The rows here are made up; the layout (headers from column B, a summary above, a source note below) is the workbook's.
/// </summary>
public class OrDataCancellationTests
{
    static OrDataCancellationTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static MemoryStream Workbook()
    {
        using var wb = new XLWorkbook();
        // Other tabs come first; Room utilization also has DATE in column A, like the cancellation form.
        var or = wb.AddWorksheet("Source1 (OR ) ");
        or.Cell("A1").Value = "Surgery Date"; or.Cell("B1").Value = "Patient ID"; or.Cell("A2").Value = new DateTime(2026, 11, 8); or.Cell("B2").Value = "1000001";
        var util = wb.AddWorksheet("Source4 (Room utilization) ");
        util.Cell("A3").Value = "DATE"; util.Cell("D3").Value = "AVAILABLE HOURS"; util.Cell("A4").Value = new DateTime(2026, 11, 8); util.Cell("B4").Value = "SUN"; util.Cell("D4").Value = 8;

        var cx = wb.AddWorksheet("Source5 (Cancelation Same day) ");
        cx.Cell("B1").Value = "Canceled OR ( Same Day ) from 8 - 14 Nov 2026";
        cx.Cell("C3").Value = "Total "; cx.Cell("D3").Value = "%";
        cx.Cell("B4").Value = "No Show "; cx.Cell("C4").Value = 2;
        cx.Cell("B5").Value = "Total OR Canceled"; cx.Cell("C5").Value = 5;
        cx.Cell("B6").Value = "Rescheduling"; cx.Cell("C6").Value = 3;
        string[] headers = ["DATE", "FILE NUMBER", "AGE", "GENDER", "PROCEDURE CODE", "Canceled Reason", "SPECIALITY", "SURGEON", "Status ", "Reschdule Data"];
        for (var i = 0; i < headers.Length; i++) cx.Cell(8, 2 + i).Value = headers[i];
        object?[][] rows =
        [
            [new DateTime(2026, 11, 8), "1000101", "46", "F", "07300263", "BLOOD REACTION", "OB", "DR.ONE", "Done", new DateTime(2026, 11, 12)],
            [new DateTime(2026, 11, 10), "1000102", "3Y", "F", "073001659", "NO SHOW", "ENT ", "DR.TWO", "Rebook ", null],
            [new DateTime(2026, 11, 10), "1000103", "2 Y", "M", "073001660", "PATIENT SICK", "ENT", "DR.THREE", "Rebook ", new DateTime(2026, 11, 25)],
            [new DateTime(2026, 11, 11), "1000104", "28", "M", "07300810", "NO SHOW", "URO", "DR.FOUR", "Cancel ", null],
            [new DateTime(2026, 11, 14), "1000105", "40", "F", "073001547", "RESPIRATORY ISSUE", "GS", "DR.FIVE", null, null],
        ];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } v) cx.Cell(9 + r, 2 + c).Value = v is DateTime d ? d : XLCellValue.FromObject(v);
        cx.Cell("B16").Value = "Source: ";
        cx.Cell("B17").Value = "Nursing records + OR coordinator";
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void The_OR_data_request_workbook_is_taken_for_the_cancellation_file()
    {
        using var s = Workbook();
        var (kind, rows, note, _) = KpiService.Detect("OR Data request (8 - 14 Nov 2026).xlsx", s);
        Assert.Equal(KpiService.Cancellations, kind);
        Assert.Equal(5, rows); // the source note below the list is not a row
        Assert.Null(note);
    }

    [Fact]
    public void Its_cancellation_tab_is_read_by_header_name()
    {
        using var s = Workbook();
        var list = KpiService.ParseCancellations(KpiFileReader.Read("OR Data request.xlsx", s));
        Assert.Equal(5, list.Count);

        var first = list[0];
        Assert.Equal(new DateTime(2026, 11, 8), first.CancelledOn);
        Assert.Null(first.DateNote);
        Assert.Equal("1000101", first.PatientId);
        Assert.Null(first.PatientName);
        Assert.Equal("DR.ONE", first.Surgeon);
        Assert.Equal("OB · 07300263", first.ProcedureName);
        Assert.Equal("BLOOD REACTION", first.Reason);
        Assert.Equal("Status: Done · rescheduled to 12/11/2026", first.SpecifyReason);

        // Rescheduled: a reschedule date, or the status Done / Rebook; Cancel or nothing is No. 3 of 5, as the tab's summary says.
        Assert.Equal(["Yes", "Yes", "Yes", "No", "No"], list.Select(x => x.Rescheduled));
        Assert.Null(list[4].SpecifyReason);
    }

    [Fact]
    public void Its_free_text_reasons_are_categorised_by_the_reason_mapping()
    {
        const string noShow = "Patient no-show / not admitted";
        KpiCategoryDto[] cats = [new(noShow, true), new("Patient condition", false), new("Others", false)];
        KpiRuleDto[] rules = [new("NO SHOW", noShow), new("SICK", "Patient condition"), new("RESPIRATORY", "Patient condition"), new("BLOOD", "Patient condition")];
        Assert.Equal((noShow, "NO SHOW"), KpiCalculator.CancellationCategory("NO SHOW", null, cats, rules));
        Assert.Equal(("Patient condition", "SICK"), KpiCalculator.CancellationCategory("PATIENT SICK", null, cats, rules));
        Assert.Equal(("Patient condition", "BLOOD"), KpiCalculator.CancellationCategory("BLOOD REACTION", "Status: Done", cats, rules));
    }

    [Fact]
    public void The_cancellation_form_is_still_read_by_position()
    {
        var csv = "DATE,PATIENT NAME,PATIENT ID#,SURGEON,PROCEDURE,Patient Donot Show / Not Admitted (not used),(Specify Reason),Cancellation reason ▼,Rescheduled ▼ (Yes / No)\n"
                + "2026-11-10,A PATIENT,4358546,DR.X,ADENOIDECTOMY,,has vomiting,Patient condition,Yes\n";
        using var s = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var list = KpiService.ParseCancellations(KpiFileReader.Read("cancellations.csv", s));
        var r = Assert.Single(list);
        Assert.Equal(("A PATIENT", "4358546", "ADENOIDECTOMY", "has vomiting", "Patient condition", "Yes"),
            (r.PatientName, r.PatientId, r.ProcedureName, r.SpecifyReason, r.Reason, r.Rescheduled));
    }
}
