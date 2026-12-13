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
        await SchemaUpgrade.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-test");
        try
        {
            var service = new KpiService(db, new DataPaths(data.FullName));
            await service.SeedAsync(default);
            var uploads = new[] { (KpiService.Admissions, adm), (KpiService.Approvals, appr), (KpiService.Cancellations, canc) }
                .Select(x => new KpiUpload(x.Item1, Path.GetFileName(x.Item2), System.IO.File.OpenRead(x.Item2))).ToList();
            var r = await service.CreateAsync("test", "al-suwaidi", "Week 22-28 Nov", null, 223, uploads, default);
            foreach (var u in uploads) await u.Content.DisposeAsync();

            Assert.Equal("2026-11-22", r.Week.WeekStart);
            Assert.Equal((1188, 10038, 9), (r.Week.AdmissionRows, r.Week.ApprovalRows, r.Week.CancellationRows));
            var k = r.Kpis.ToDictionary(x => x.Code);
            foreach (var x in r.Kpis) output.WriteLine($"{x.Code} {x.Value} {x.Numerator}/{x.Denominator} n={x.Basis} {x.Detail}");
            foreach (var g in r.Insurance.RejectionList.GroupBy(x => x.Category)) output.WriteLine($"{g.Key}: {g.Count()}");
            // ORT001 v1.0 rules. A6 and A7 are as validated against the WDS workbook; the others follow the
            // specification's scope (one row per request, three approval types, duplicates removed), so they differ from it.
            Assert.Equal((61, 530), (k["A2"].Numerator, k["A2"].Denominator));
            Assert.Equal(1.31, k["A3"].Value!.Value, 2);
            Assert.Equal(2.93, k["A4"].Value!.Value, 2);
            Assert.Equal((93, 305), (k["A5"].Numerator, k["A5"].Denominator));
            Assert.Equal(0.0388, k["A6"].Value!.Value, 4);
            Assert.Equal(0.222, k["A7"].Value!.Value, 3);
            Assert.Equal((9, 44), (k["A8"].Numerator, k["A8"].Denominator));
            Assert.Equal(53, k["C1"].Value);
            Assert.Equal(349, k["D1"].Value);
            Assert.Equal((2, 232), (k["D6"].Numerator, k["D6"].Denominator));
            Assert.DoesNotContain("A1", k.Keys); // removed in spec v1.1
            Assert.Equal("admissions", r.IntraOp.Source); // no SSI report yet: the admissions files
            Assert.Null(k["C13"].Value);  // needs the hospital's weekly hour capacity
            Assert.Null(k["C14"].Value);  // no SSI report and nothing entered

            var cats = r.Insurance.RejectionList.GroupBy(x => x.Category).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(61, r.Insurance.RejectionList.Count);
            Assert.Equal((28, 13, 6, 14), (cats["Medical"], cats["Technical"], cats["Policy"], cats["Unclassified"]));

            // With no SSI report, the anaesthesia duration entered on the week.
            r = await service.UpdateAsync("test", r.Week.Id, null, null, false, null, false, new KpiWeekEntries(95, 40), default);
            k = r.Kpis.ToDictionary(x => x.Code);
            Assert.Equal(95, k["C14"].Value);
            Assert.Equal(223, r.Booking.CasesPerformed); // the typed cases performed are kept

            // The SSI report (spec v1.1): surgical volume, A9 and the intra-op KPIs come from it.
            if (File("4-") is { } ssiPath)
            {
                await using (var ssi = System.IO.File.OpenRead(ssiPath))
                    r = await service.ReplaceFileAsync("test", r.Week.Id, new KpiUpload(KpiService.Ssi, Path.GetFileName(ssiPath), ssi), default);
                k = r.Kpis.ToDictionary(x => x.Code);
                foreach (var x in r.Kpis.Where(x => x.Group == "C" || x.Code is "A9" or "A6")) output.WriteLine($"SSI {x.Code} {x.Value} {x.Numerator}/{x.Denominator} n={x.Basis} {x.Detail}");
                foreach (var c in r.Checks) output.WriteLine($"{c.Status} {c.Check}: {c.Result}");
                Assert.Equal("ssi", r.IntraOp.Source);
                Assert.True(r.Week.SsiRows > 900);
                Assert.True(k["C1"].Value > 100, "surgical volume from the SSI report");
                Assert.Equal(r.IntraOp.Cases, (int)k["C1"].Value!.Value);
                Assert.NotNull(k["A9"].Value);
                Assert.Equal(r.IntraOp.Opd + r.IntraOp.Er, k["A9"].Denominator);
                Assert.NotNull(k["C2"].Value);
                Assert.NotEqual(95, k["C14"].Value); // from the SSI times, not the entry
                Assert.Equal(223, r.Booking.CasesPerformed); // still the typed figure
                r = await service.UpdateAsync("test", r.Week.Id, null, null, true, null, false, null, default);
                Assert.Equal("ssi", r.Booking.CasesSource);
                Assert.Equal(r.IntraOp.Cases, r.Booking.CasesPerformed);
            }

            // OR capacity: the weekly capacity hours (all rooms together) give C13.
            var saved = await service.SaveHospitalAsync("al-suwaidi", null, 160, default);
            Assert.Equal(160, saved.CapacityHours);
            await Assert.ThrowsAsync<KpiWorkbook.Api.AppError>(() => service.SaveHospitalAsync("al-suwaidi", null, -5, default));
            await Assert.ThrowsAsync<KpiWorkbook.Api.AppError>(() => service.SaveHospitalAsync("al-suwaidi", null, 0, default));
            r = System.Text.Json.JsonSerializer.Deserialize<KpiWeekResult>(await service.ResultJsonAsync(r.Week.Id, default), KpiService.Json)!;
            Assert.Equal(160 * 60, r.IntraOp.StaffedMinutes);
            var c13 = r.Kpis.Single(x => x.Code == "C13");
            Assert.True(c13.Value > 0);
            Assert.Equal(r.IntraOp.Rooms.Sum(x => x.RoomMinutes) / (160.0 * 60), c13.Value!.Value, 2); // every room's time ÷ the capacity
            Assert.Null(r.Kpis.Single(x => x.Code == "C12").Value); // not measured without session times

            // Comparison (no previous week yet), the group and both workbooks.
            var cmp = await service.ComparisonAsync(r.Week.Id, default);
            Assert.Null(cmp.Previous);
            var group = await service.GroupAsync(null, default);
            Assert.Equal("2026-11-22", group.WeekStart);
            Assert.Equal(3, group.Hospitals.Count);
            Assert.Equal(k["A2"].Value, group.Kpis.Single(x => x.Code == "A2").Total.Value);
            Assert.NotEmpty((await service.ExportAsync(r.Week.Id, default)).Content);
            Assert.NotEmpty((await service.GroupExportAsync(null, default)).Content);

            // The stored result is what the dashboards read.
            Assert.Contains("\"kpis\"", await service.ResultJsonAsync(r.Week.Id, default));
            Assert.Single(await service.ListAsync("al-suwaidi", default));
        }
        finally { data.Delete(recursive: true); }
    }
}
