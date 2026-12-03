using System.Text;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace KpiWorkbook.Tests;

/// <summary>
/// The 22–28 Nov 2026 week, checked against the figures validated against the WDS workbook (77/77 checks).
/// The three input files hold patient data, so they are not in the repo: put them in tests/reference-inputs/
/// (gitignored) or point KPI_REFERENCE_INPUTS at their folder. Without them the test passes and says it was skipped.
/// </summary>
public sealed class ReferenceWeekTests(ITestOutputHelper output)
{
    internal static string? InputFolder()
    {
        var env = Environment.GetEnvironmentVariable("KPI_REFERENCE_INPUTS");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) return env;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KpiWorkbook.sln"))) dir = dir.Parent;
        var local = dir is null ? null : Path.Combine(dir.FullName, "tests", "reference-inputs");
        return local is not null && Directory.Exists(local) ? local : null;
    }

    [Fact]
    public async Task Week_22_28_Nov_matches_the_validated_figures()
    {
        var folder = InputFolder();
        string? File(string prefix) => folder is null ? null : Directory.GetFiles(folder, prefix + "*").FirstOrDefault();
        var (adm, appr, canc) = (File("1-"), File("2-"), File("3-"));
        if (adm is null || appr is null || canc is null)
        {
            output.WriteLine("Skipped: reference input files not found (tests/reference-inputs or KPI_REFERENCE_INPUTS).");
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        var data = Directory.CreateTempSubdirectory("kpi-test");
        try
        {
            var service = new KpiService(db, new DataPaths(data.FullName));
            await service.SeedAsync(default);
            var uploads = new[] { (KpiService.Admissions, adm), (KpiService.Approvals, appr), (KpiService.Cancellations, canc) }
                .Select(x => new KpiUpload(x.Item1, Path.GetFileName(x.Item2), System.IO.File.OpenRead(x.Item2))).ToList();
            var r = await service.CreateAsync("test", "Week 22-28 Nov", null, 223, uploads, default);
            foreach (var u in uploads) await u.Content.DisposeAsync();

            Assert.Equal("2026-11-22", r.Week.WeekStart);
            Assert.Equal((1188, 10038, 9), (r.Week.AdmissionRows, r.Week.ApprovalRows, r.Week.CancellationRows));
            var k = r.Kpis.ToDictionary(x => x.Code);
            Assert.Equal((122, 435), (k["K1"].Numerator, k["K1"].Denominator));
            Assert.Equal((55, 428), (k["K2"].Numerator, k["K2"].Denominator));
            Assert.Equal(0.80, k["K3"].Value!.Value, 2);
            Assert.Equal(2.11, k["K4"].Value!.Value, 2);
            Assert.Equal(0.0388, k["K6"].Value!.Value, 4);
            Assert.Equal(0.222, k["K7"].Value!.Value, 3);
            Assert.Equal((17, 74), (k["K8"].Numerator, k["K8"].Denominator));

            var cats = r.Insurance.RejectionList.GroupBy(x => x.Category ?? "").ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(55, r.Insurance.RejectionList.Count);
            Assert.Equal(24, cats["Need Medical Justification"]);
            Assert.Equal(9, cats["Technical"]);
            Assert.Equal(6, cats["Policy"]);
            Assert.Equal(4, cats["Wrong Code"]);
            Assert.Equal(3, cats["Others"]);
            Assert.Equal(9, cats[""]);

            // The stored result is what the dashboards read.
            Assert.Contains("\"kpis\"", await service.ResultJsonAsync(r.Week.Id, default));
            Assert.Single(await service.ListAsync(default));
        }
        finally { data.Delete(recursive: true); }
    }
}
