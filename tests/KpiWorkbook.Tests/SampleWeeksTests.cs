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
                    Assert.Equal(4, files.Count);
                    var kinds = new[] { KpiService.Admissions, KpiService.Approvals, KpiService.Cancellations, KpiService.Ssi };
                    var uploads = files.Select((f, i) => new KpiUpload(kinds[i], Path.GetFileName(f), File.OpenRead(f))).ToList();
                    var r = await service.CreateAsync("test", hospital!, "Week " + Path.GetFileName(weekDir), null, null, uploads, default);
                    foreach (var u in uploads) await u.Content.DisposeAsync();

                    var k = r.Kpis.ToDictionary(x => x.Code);
                    output.WriteLine($"{hospital} {r.Week.WeekStart} " + string.Join(" ", new[] { "A2", "A3", "A4", "A5", "A6", "A7", "A8", "A9", "C1", "C2", "C7", "C14", "D1" }
                        .Select(c => $"{c}={k[c].Value:0.###}")) + $" · checks: {string.Join(", ", r.Checks.Where(c => c.Status is "CHECK").Select(c => c.Check))}");
                    Assert.DoesNotContain(r.Checks, c => c.Status == "CHECK");
                    Assert.EndsWith(Path.GetFileName(weekDir)[5..7], r.Week.WeekStart);   // week-08-14-nov → 2026-11-08
                    foreach (var code in new[] { "A2", "A3", "A4", "A5", "A6", "A8", "A9", "C1", "C2", "C7", "C14", "D1" })
                        Assert.True(k[code].Value is not null, $"{hospital} {r.Week.WeekStart}: {code} has no value");
                    // The SSI report is the source of the theatre cases, and its booked cases match their admission requests.
                    Assert.Equal("ssi", r.IntraOp.Source);
                    Assert.True(r.IntraOp.Matched * 2 > r.IntraOp.Cases, $"{hospital} {r.Week.WeekStart}: {r.IntraOp.Matched} of {r.IntraOp.Cases} SSI cases matched");
                }
            }
        }
        finally { data.Delete(true); }
    }

    /// <summary>Each hospital's roster workbook reads in Import Setting as a roster only, and names every doctor of its sample files.</summary>
    [Fact]
    public void Every_sample_roster_imports_and_covers_the_doctors()
    {
        var folder = SamplesFolder();
        if (folder is null) { output.WriteLine("Skipped: no samples folder."); return; }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        foreach (var dir in Directory.GetDirectories(folder).Order())
        {
            var hospital = Path.GetFileName(dir);
            var file = Path.Combine(dir, $"surgeon-roster-{hospital}.xlsx");
            Assert.True(File.Exists(file), $"{file} is missing");
            using var stream = File.OpenRead(file);
            var p = SettingsImport.Read(Path.GetFileName(file), stream, []);
            Assert.Null(p.Clinics);      // the roster only: clinics and targets stay as they are
            Assert.Empty(p.Targets);
            Assert.NotNull(p.Surgeons);
            Assert.All(p.Surgeons!, s => Assert.False(string.IsNullOrWhiteSpace(s.DisplayName) || string.IsNullOrWhiteSpace(s.ReportName)
                                                      || string.IsNullOrWhiteSpace(s.EmployeeNo) || string.IsNullOrWhiteSpace(s.Specialty)));
            var onRoster = p.Surgeons!.Select(s => KpiCalculator.Norm(s.ReportName)).ToHashSet();

            var defaults = Path.Combine(folder, "..", "src", "KpiWorkbook.Api", "Kpi", "defaults.json");
            var listA = System.Text.Json.JsonDocument.Parse(File.ReadAllText(defaults)).RootElement.GetProperty("clinicsA")
                .EnumerateArray().Select(e => KpiCalculator.Norm(e.GetString())).ToHashSet();
            var doctors = new HashSet<string>();
            foreach (var csv in Directory.GetFiles(dir, "1-admission-requests-*.csv", SearchOption.AllDirectories))
            {
                using var s = File.OpenRead(csv);
                foreach (var row in KpiService.ParseAdmissions(csv, KpiFileReader.Read(csv, s)))
                    if (listA.Contains(KpiCalculator.Norm(row.ClinicName)) && row.RequesterDoctor is { } d) doctors.Add(KpiCalculator.Norm(d));
            }
            var missing = doctors.Where(d => !onRoster.Contains(d)).ToList();
            output.WriteLine($"{hospital}: {p.Surgeons!.Count} surgeons on the roster, {doctors.Count} doctors in the files, {missing.Count} missing");
            Assert.Empty(missing);
        }
    }
}
