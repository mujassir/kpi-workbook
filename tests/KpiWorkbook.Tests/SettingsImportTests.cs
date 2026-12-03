using System.Text;
using KpiWorkbook.Api.Kpi;
using Xunit.Abstractions;

namespace KpiWorkbook.Tests;

/// <summary>
/// The WDS workbook of 22–28 Nov (ORT002_*.xlsx, in tests/reference-inputs or KPI_REFERENCE_INPUTS) is where the app's
/// defaults came from, so importing it must give the defaults back exactly.
/// </summary>
public sealed class SettingsImportTests(ITestOutputHelper output)
{
    [Fact]
    public void The_reference_workbook_gives_back_the_defaults()
    {
        var folder = ReferenceWeekTests.InputFolder();
        var file = folder is null ? null : Directory.GetFiles(folder, "ORT002*.xlsx").FirstOrDefault();
        if (file is null) { output.WriteLine("Skipped: ORT002 workbook not found."); return; }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var d = Defaults.Load();
        using var s = File.OpenRead(file);
        var p = SettingsImport.Read(Path.GetFileName(file), s, d.RejectionRules!);

        Assert.Equal(d.Clinics, p.Clinics);
        Assert.Equal(d.Surgeons.Count, p.Surgeons!.Count);
        for (var i = 0; i < d.Surgeons.Count; i++)
        {
            var (a, b) = (d.Surgeons[i], p.Surgeons[i]);
            Assert.Equal((a.DisplayName, a.EmployeeNo, a.Specialty, a.ReportName), (b.DisplayName, b.EmployeeNo, b.Specialty, b.ReportName));
        }
        foreach (var t in d.Targets.Where(t => t.Code != "K5"))
        {
            var got = p.Targets.Single(x => x.Code == t.Code);
            Assert.Equal((t.Baseline, t.Target), (got.Baseline, got.Target));
        }
        Assert.DoesNotContain(p.Targets, t => t.Code == "K5");
        // The shipped mapping reproduces every category the workbook chose (46 of the 55 rows are categorised).
        Assert.Equal(46, p.Rules!.Categorised);
        Assert.Empty(p.Rules.Mismatches);
    }
}
