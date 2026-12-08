using System.Text;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace KpiWorkbook.Tests;

/// <summary>
/// The invented sample files in samples/ (scripts/make-samples.py): every week of every hospital imports,
/// lands in its own reporting week, and gives figures for the main KPIs.
/// </summary>
public sealed class SampleWeeksTests(ITestOutputHelper output)
{
    private static string? SamplesFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KpiWorkbook.sln"))) dir = dir.Parent;
        var folder = dir is null ? null : Path.Combine(dir.FullName, "samples");
        return folder is not null && Directory.Exists(folder) ? folder : null;
    }

    [Fact]
    public async Task Every_sample_week_imports_with_figures()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-samples");
        try
        {
            var service = new KpiService(db, new DataPaths(data.FullName));
            await service.SeedAsync(default);
            var hospitals = Directory.GetDirectories(folder).Select(Path.GetFileName).Order().ToList();
            Assert.Equal(["al-rayan", "al-sahafa", "al-suwaidi"], hospitals);
            foreach (var hospital in hospitals)
            {
                foreach (var weekDir in Directory.GetDirectories(Path.Combine(folder, hospital!)).Order())
                {
                    var files = Directory.GetFiles(weekDir).Order().ToList();
                    Assert.Equal(3, files.Count);
                    var kinds = new[] { KpiService.Admissions, KpiService.Approvals, KpiService.Cancellations };
                    var uploads = files.Select((f, i) => new KpiUpload(kinds[i], Path.GetFileName(f), File.OpenRead(f))).ToList();
                    var r = await service.CreateAsync("test", hospital!, "Week " + Path.GetFileName(weekDir), null, null, uploads, default);
                    foreach (var u in uploads) await u.Content.DisposeAsync();

                    var k = r.Kpis.ToDictionary(x => x.Code);
                    output.WriteLine($"{hospital} {r.Week.WeekStart} " + string.Join(" ", new[] { "A2", "A3", "A4", "A5", "A6", "A7", "A8", "C1", "C7", "D1" }
                        .Select(c => $"{c}={k[c].Value:0.###}")) + $" · checks: {string.Join(", ", r.Checks.Where(c => c.Status is "CHECK").Select(c => c.Check))}");
                    Assert.DoesNotContain(r.Checks, c => c.Status == "CHECK");
                    Assert.EndsWith(Path.GetFileName(weekDir)[5..7], r.Week.WeekStart);   // week-08-14-nov → 2026-11-08
                    foreach (var code in new[] { "A2", "A3", "A4", "A5", "A6", "A8", "C1", "C2", "C7", "D1" })
                        Assert.True(k[code].Value is not null, $"{hospital} {r.Week.WeekStart}: {code} has no value");
                }
            }
        }
        finally { data.Delete(true); }
    }
}
