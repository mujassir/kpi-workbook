using System.Text;
using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Tests;

/// <summary>Spec v1.1: cancellation date formats, the cancellation reason mapping and past weeks from a compiled workbook.</summary>
public class SpecV11Tests
{
    [Theory]
    [InlineData("03/12/2026", "dmy", "2026-12-03", "ambiguous")]
    [InlineData("03/12/2026", "mdy", "2026-03-12", "ambiguous")]
    [InlineData("25/11/2026", "dmy", "2026-11-25", null)]
    [InlineData("25/11/2026", "mdy", null, "other-format")]
    [InlineData("11/25/2026", "mdy", "2026-11-25", null)]
    [InlineData("11/25/2026", "dmy", null, "other-format")]
    [InlineData("5.12.26", "dmy", "2026-12-05", "ambiguous")]
    [InlineData("12/12/2026", "mdy", "2026-12-12", null)]
    [InlineData("2026-11-25", "mdy", "2026-11-25", null)]
    [InlineData("31/31/2026", "dmy", null, "unreadable")]
    public void Cancellation_dates_read_with_the_chosen_format(string text, string format, string? date, string? note)
    {
        var d = KpiDateFormat.Read(text, format);
        Assert.Equal(date, d.Date?.ToString("yyyy-MM-dd"));
        Assert.Equal(note, d.Note);
    }

    [Fact]
    public void Excel_dates_are_taken_as_they_are()
    {
        Assert.Equal(new DateTime(2026, 11, 3), KpiDateFormat.Read(new DateTime(2026, 11, 3, 9, 0, 0), "mdy").Date);
        Assert.Throws<KpiFileException>(() => KpiDateFormat.Parse("ymd"));
        Assert.Equal("dmy", KpiDateFormat.Parse(null));
    }

    [Fact]
    public void Cancellation_category_from_the_form_then_the_rules()
    {
        List<KpiCategoryDto> cats = [new("Patient no-show / not admitted", true), new("Financial issue"), new("Others")];
        List<KpiRuleDto> rules = [new("did not come", "Patient no-show / not admitted"), new("insurance", "Financial issue"), new("x", "Gone")];
        Assert.Equal(("Financial issue", "form"), KpiCalculator.CancellationCategory("financial  ISSUE", null, cats, rules));
        Assert.Equal(("Others", "form"), KpiCalculator.CancellationCategory("Others", "Patient did not come", cats, rules)); // a category chosen on the form wins
        Assert.Equal(("Patient no-show / not admitted", "did not come"), KpiCalculator.CancellationCategory(null, "Patient did not come", cats, rules));
        Assert.Equal(("Financial issue", "insurance"), KpiCalculator.CancellationCategory("Insurance rejected", null, cats, rules));
        Assert.Equal((KpiCatalog.Unclassified, (string?)null), KpiCalculator.CancellationCategory("x ray", null, cats, rules)); // rule to a removed category ignored
        Assert.Equal((KpiCatalog.Unclassified, (string?)null), KpiCalculator.CancellationCategory(null, null, cats, rules));
    }

    [Theory]
    [InlineData("29 Nov–5 Dec", 2026, "2026-11-29")]
    [InlineData("10–16 May", 2026, "2026-05-10")]
    [InlineData("27 Dec–2 Jan 2027", 2026, "2026-12-27")]
    [InlineData("22-28 Nov", 2026, "2026-11-22")]
    [InlineData("Baseline", 2026, null)]
    public void Week_labels_of_the_compiled_workbook(string label, int year, string? start) =>
        Assert.Equal(start, PastWeeksImport.Start(label, year)?.ToString("yyyy-MM-dd"));

    [Fact]
    public void A1_is_gone_and_A9_C12_are_in_the_catalog()
    {
        var codes = KpiCatalog.All.Select(d => d.Code).ToList();
        Assert.DoesNotContain("A1", codes);
        Assert.Contains("A9", codes);
        Assert.Contains("C12", codes);
    }

    [Fact]
    public async Task Past_weeks_import_from_the_compiled_workbook()
    {
        var folder = ReferenceWeekTests.InputFolder();
        var wds = folder is null ? null : Directory.GetFiles(folder, "ORT002*.xlsx").FirstOrDefault();
        if (wds is null) return;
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
            PastWeeksPreview preview;
            await using (var s = File.OpenRead(wds)) preview = await service.PreviewPastWeeksAsync("al-suwaidi", Path.GetFileName(wds), s, default);
            Assert.NotEmpty(preview.Weeks);
            Assert.DoesNotContain(preview.Kpis, k => k.Code == "A1");
            Assert.All(preview.Weeks, w => Assert.NotNull(w.WeekStart));

            var choices = preview.Weeks.Select((w, i) => new PastWeekChoice(w.Col, new DateTime(2026, 11, 1).AddDays(7 * i).ToString("yyyy-MM-dd"))).ToList();
            PastWeeksResult result;
            await using (var s = File.OpenRead(wds)) result = await service.ImportPastWeeksAsync("test", "al-suwaidi", Path.GetFileName(wds), s, choices, default);
            Assert.Equal(choices.Count, result.Created);
            var weeks = await service.ListAsync("al-suwaidi", default);
            Assert.All(weeks, w => Assert.True(w.Imported));
            var first = weeks.Single(w => w.WeekStart == "2026-11-01");
            Assert.Equal(preview.Weeks[0].Values["A2"], first.Kpis["A2"]);

            // Again: the imported weeks are replaced, not doubled.
            await using (var s = File.OpenRead(wds)) result = await service.ImportPastWeeksAsync("test", "al-suwaidi", Path.GetFileName(wds), s, choices, default);
            Assert.Equal((0, choices.Count), (result.Created, result.Replaced));
            Assert.Equal(choices.Count, (await service.ListAsync("al-suwaidi", default)).Length);
            var trends = await service.TrendsAsync("al-suwaidi", default);
            Assert.Equal(choices.Count, trends.Weeks.Count);
        }
        finally { data.Delete(recursive: true); }
    }
}
