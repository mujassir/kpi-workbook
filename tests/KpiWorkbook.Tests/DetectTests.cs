using System.Text;
using KpiWorkbook.Api.Kpi;

namespace KpiWorkbook.Tests;

/// <summary>New week recognises each dropped file by its content, whatever it is called.</summary>
public class DetectTests
{
    static DetectTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Theory]
    [InlineData("1-admission-requests-22-28-nov.xlsx", KpiService.Admissions, 1188)]
    [InlineData("2-approval-desk-22-28-nov.xlsx", KpiService.Approvals, 10038)]
    [InlineData("3-cancellations-22-28-nov.xlsx", KpiService.Cancellations, 9)]
    public void Recognises_each_reference_file(string file, string kind, int rows)
    {
        var folder = ReferenceWeekTests.InputFolder();
        if (folder is null) return; // reference inputs are not in the repo
        using var s = File.OpenRead(Path.Combine(folder, file));
        var (found, count, note, start) = KpiService.Detect("renamed" + Path.GetExtension(file), s);
        Assert.Equal(kind, found);
        Assert.Equal(rows, count);
        Assert.Null(note);
        if (kind == KpiService.Admissions) Assert.Equal(new DateTime(2026, 11, 22), start);
    }

    [Fact]
    public void The_WDS_workbook_is_not_taken_for_an_input_file()
    {
        var folder = ReferenceWeekTests.InputFolder();
        var path = folder is null ? null : Path.Combine(folder, "ORT002_261201_ASH_WDS_22-28_NOV.xlsx");
        if (path is null || !File.Exists(path)) return;
        using var s = File.OpenRead(path);
        var (found, _, note, _) = KpiService.Detect("ORT002.xlsx", s);
        Assert.Null(found);
        Assert.Contains("KPI Ref", note);
    }

    [Fact]
    public void Workbook_that_is_none_of_the_three_is_not_recognised()
    {
        using var s = new MemoryStream(Encoding.UTF8.GetBytes("Name,Value\nA,1\n"));
        var (found, _, note, _) = KpiService.Detect("other.csv", s);
        Assert.Null(found);
        Assert.NotNull(note);
    }

    [Theory]
    [InlineData(2026, 11, 22, "Week 22-28 Nov")]
    [InlineData(2026, 11, 29, "Week 29 Nov-05 Dec")]
    public void Suggests_a_title_like_the_existing_ones(int y, int m, int d, string title) =>
        Assert.Equal(title, KpiService.SuggestTitle(new DateTime(y, m, d)));
}
