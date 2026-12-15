using KpiWorkbook.Api.Data;
using KpiWorkbook.Api.Formula;
using KpiWorkbook.Api.Kpi;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Tests;

/// <summary>The formula language, the engine's steps and the seed, on small hand-made rows.</summary>
public sealed class FormulaEngineTests
{
    private static FormulaWeek Week(Dictionary<string, DatasetDef>? sets = null, Dictionary<string, object?>? parameters = null, KpiCancellationRow[]? cancellations = null)
    {
        var cfg = new KpiCalculator.Config(new KpiHospitalRef(Guid.NewGuid(), "h", "H"), ["GENERAL SURGERY"], ["3-OB-GYNE"], [], new Dictionary<string, (double?, double?)>
        {
            ["C6"] = (null, 20),
        }, [], new KpiCalculator.Ops(100), [], [new KpiCategoryDto("Patient no-show", true)], [new KpiRuleDto("did not come", "Patient no-show")]);
        var engine = new FormulaEngine(sets ?? [], parameters ?? new() { ["grace"] = 15d }, new FormulaHospital(cfg, [], []));
        return engine.Week(new FormulaWeekInputs(new KpiWeek { WeekStart = new DateTime(2026, 11, 22), Title = "W" }, [], [], cancellations ?? [], new KpiWeekEntries(null, null)));
    }

    [Theory]
    [InlineData("1 + 2 * 3", 7d)]
    [InlineData("(1 + 2) * 3", 9d)]
    [InlineData("null ?? 4", 4d)]
    [InlineData("1 / 0", null)]
    [InlineData("'a' + 1", "a1")]
    [InlineData("norm('  ob   gyne ')", "OB GYNE")]
    [InlineData("stripPrefix('3-OB-GYNE')", "OB-GYNE")]
    [InlineData("if(2 > 1, 'yes', 'no')", "yes")]
    [InlineData("'OPD' in ['opd', 'ER']", true)]
    [InlineData("'X' not in ['opd', 'ER']", true)]
    [InlineData("'' is blank and 'a' is not blank", true)]
    [InlineData("not null", true)]
    [InlineData("null > 1", false)]
    [InlineData("count([1, 5, 9], it > 2)", 2d)]
    [InlineData("median([4, 1, 9])", 4d)]
    [InlineData("clockDiff('2330', '0030')", 60d)]
    [InlineData("target('C6')", 20d)]
    [InlineData("norm('GENERAL  surgery') in @ListA", true)]
    [InlineData("norm(stripPrefix('7-ob-gyne')) in @ListB", true)]
    [InlineData("@grace * 2", 30d)]
    [InlineData("inWeek(Week.Start) and not inWeek(Week.End)", true)]
    [InlineData("Hospital.CapacityHours", 100d)]
    public void Expressions(string expr, object? expected) => Assert.Equal(expected, Week().Eval(expr));

    [Fact]
    public void ClockAt_moves_to_the_next_day_after_an_earlier_time()
    {
        var w = Week();
        var day = new DateTime(2026, 11, 23);
        var row = new FormulaRow();
        row.Set("Day", day);
        Assert.Equal(day.AddHours(23.5), w.Eval("clockAt(Day, '2330')", row));
        Assert.Equal(day.AddDays(1).AddMinutes(15), w.Eval("clockAt(Day, '0015', clockAt(Day, '2330'))", row));
        Assert.Equal(day.AddHours(8.25), w.Eval("clockAt(Day, '8:15')", row));
        Assert.Null(w.Eval("clockAt(Day, 'n/a')", row));
    }

    [Theory]
    [InlineData("1 +", "The expression ends too soon.", 3)]
    [InlineData("'open", "A text in quotes is not closed.", 0)]
    [InlineData("a is maybe", "'is blank' or 'is not blank' expected.", 5)]
    [InlineData("f(1,", "The expression ends too soon.", 4)]
    public void Parse_errors_say_where(string expr, string message, int pos)
    {
        var e = Assert.Throws<FormulaException>(() => FormulaParser.Parse(expr));
        Assert.Equal(message, e.Message);
        Assert.Equal(pos, e.Position);
    }

    [Fact]
    public void Steps_dedupe_lookup_sequence_and_fallback()
    {
        var sets = new Dictionary<string, DatasetDef>
        {
            ["c"] = new("c", "c", null, "cancellations",
            [
                new StepDef("filter", Expr: "PatientName is not blank"),
                new StepDef("order", OrderExpr: "Surgeon, RowNo desc"),
                new StepDef("dedupe", KeyExpr: "PatientId"),
                new StepDef("derive", Expr: "cancellationCategory(Reason, SpecifyReason)", Alias: "Cat"),
                new StepDef("sequence", KeyExpr: "Surgeon", OrderExpr: "RowNo"),
            ]),
            ["firsts"] = new("firsts", "f", null, "c", [new StepDef("filter", Expr: "seqNo = 1")]),
            ["withSame"] = new("withSame", "w", null, "c", [new StepDef("lookup", Alias: "other", RefDataset: "firsts", KeyExpr: "Surgeon", RefKeyExpr: "Surgeon")]),
            ["empty"] = new("empty", "e", null, "c", [new StepDef("filter", Expr: "false"), new StepDef("fallback", Expr: "count(c) > 0", RefDataset: "firsts")]),
        };
        KpiCancellationRow R(int no, string? name, string id, string surgeon, string? reason = null, string? specify = null) =>
            new() { RowNo = no, PatientName = name, PatientId = id, Surgeon = surgeon, Reason = reason, SpecifyReason = specify };
        var w = Week(sets, cancellations:
        [
            R(1, "a", "P1", "S1"), R(2, "b", "P2", "S1", specify: "patient did not come"), R(3, "c", "P1", "S2"), R(4, null, "P9", "S1"), R(5, "e", "P5", "S2"),
        ]);
        var c = w.Rows("c");
        // order Surgeon, RowNo desc: S1 2, S1 1, S2 5, S2 3 → dedupe PatientId keeps 2, 1, 5 (3 repeats P1).
        Assert.Equal([2d, 1d, 5d], c.Select(r => r["RowNo"]));
        Assert.Equal(["Patient no-show", "Unclassified", "Unclassified"], c.Select(r => r["Cat"]));
        Assert.Equal([2d, 1d, 1d], c.Select(r => r["seqNo"]));                      // S1: 1 then 2 by RowNo
        Assert.Same(c[1], c[0]["prev"]);
        Assert.Equal([1d, 5d], w.Rows("firsts").Select(r => r["RowNo"]));
        Assert.All(w.Rows("withSame"), r => Assert.Equal(r["Surgeon"], ((FormulaRow)r["other"]!)["Surgeon"]));
        Assert.Equal(2, w.Rows("empty").Count);
        Assert.Equal("used firsts", w.Traces["empty"].Steps[1].Note);
        Assert.Single(w.Traces["c"].Steps[0].Dropped);                             // the row without a patient
        // The base rows never see a step's fields.
        Assert.False(w.Rows("cancellations")[0].TryGet("Cat", out _));
    }

    [Fact]
    public void Checker_finds_unknown_names_with_their_position()
    {
        var sets = KpiFormulaSeed.Datasets();
        var checker = new FormulaChecker(sets, KpiFormulaSeed.Parameters().Keys);
        var problems = new List<FormulaProblem>();
        checker.CheckText("Reserved and Nope = 1", checker.Schema("requests_opd"), problems, "x", true);
        Assert.Equal(13, Assert.Single(problems).Position);
        problems.Clear();
        checker.CheckText("adm.NoSuch is blank", checker.Schema("cases_ssi"), problems, "x", true);
        Assert.Contains("no field 'NoSuch'", Assert.Single(problems).Message);
        problems.Clear();
        checker.CheckText("count(cases, RoomInAt is not blank) > @nope + count(requests_week)", null, problems, "x", true);
        Assert.Contains("@nope", Assert.Single(problems).Message);
        foreach (var d in sets.Values) Assert.Empty(checker.CheckDataset(d));
        foreach (var f in KpiFormulaSeed.Formulas().Values) Assert.Empty(checker.CheckFormula(f));
    }

    [Fact]
    public async Task Engine_config_defaults_to_code_and_stores_the_choice()
    {
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        await KpiFormulaSeed.RunAsync(db);
        var data = Directory.CreateTempSubdirectory("kpi-engine-config-");
        try
        {
            var s = new KpiFormulaService(db, new KpiService(db, new DataPaths(data.FullName)));
            var c = await s.EngineConfigAsync(default);
            Assert.Equal("code", c.CalculationSource);
            Assert.Null(c.UpdatedBy);
            Assert.Equal(KpiCatalog.All.Length, c.Kpis);

            c = await s.SaveEngineConfigAsync(new EngineConfigEdit("Engine"), "admin", default);
            Assert.Equal("engine", c.CalculationSource);
            Assert.Equal("admin", c.UpdatedBy);
            Assert.Equal("engine", (await s.EngineConfigAsync(default)).CalculationSource);

            var e = await Assert.ThrowsAsync<KpiWorkbook.Api.AppError>(() => s.SaveEngineConfigAsync(new EngineConfigEdit("excel"), "admin", default));
            Assert.Equal(400, e.Status);
        }
        finally { data.Delete(true); }
    }

    [Fact]
    public async Task Seed_is_idempotent_and_keeps_an_admins_edits()
    {
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        await KpiFormulaSeed.RunAsync(db);
        Assert.Equal(KpiCatalog.All.Length, await db.KpiDefinitions.CountAsync());
        Assert.Equal(KpiFormulaSeed.Load().Kpis.Count, await db.KpiFormulas.CountAsync());
        Assert.Equal(KpiFormulaSeed.Load().Datasets.Count, await db.KpiDatasets.CountAsync());
        var steps = await db.KpiDatasetSteps.CountAsync();
        var fields = await db.KpiFields.CountAsync();

        // An admin's edits.
        var p = await db.KpiParameters.FirstAsync(x => x.Key == "onTimeGraceMin");
        p.ValueJson = "20";
        var f = await db.KpiFormulas.FirstAsync(x => x.Code == "C7");
        f.NumeratorExpr = "RoomInAt <= addMinutes(ResStart, 20)";
        f.SeedHash = null;
        var d = await db.KpiDefinitions.FirstAsync(x => x.Code == "C7");
        d.Name = "First case on time";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await KpiFormulaSeed.RunAsync(db);
        Assert.Equal(KpiFormulaSeed.Load().Kpis.Count, await db.KpiFormulas.CountAsync());
        Assert.Equal(steps, await db.KpiDatasetSteps.CountAsync());
        Assert.Equal(fields, await db.KpiFields.CountAsync());
        Assert.Equal("20", (await db.KpiParameters.FirstAsync(x => x.Key == "onTimeGraceMin")).ValueJson);
        Assert.Equal("RoomInAt <= addMinutes(ResStart, 20)", (await db.KpiFormulas.FirstAsync(x => x.Code == "C7")).NumeratorExpr);
        Assert.Equal("First case on time", (await db.KpiDefinitions.FirstAsync(x => x.Code == "C7")).Name);
    }

    [Fact]
    public async Task Seed_updates_a_datasets_wording_in_place()
    {
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        await KpiFormulaSeed.RunAsync(db);

        // As an older seed wrote it: other wording, same steps, its own fingerprint (so unedited).
        var ds = await db.KpiDatasets.FirstAsync(d => d.Key == "turnovers");
        var steps = await db.KpiDatasetSteps.Where(x => x.DatasetId == ds.Id).ToListAsync();
        ds.Description = "Old wording (lines 329-339).";
        steps[0].Notes = "old note";
        ds.SeedHash = KpiFormulaSeed.HashOf(ds, steps);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await KpiFormulaSeed.RunAsync(db);
        var all = await db.KpiDatasets.AsNoTracking().Where(d => d.Key == "turnovers").ToListAsync();
        var now = Assert.Single(all);
        Assert.Equal(1, now.Version);
        Assert.Equal(KpiFormulaSeed.Load().Datasets.First(d => d.Key == "turnovers").Description, now.Description);
        Assert.NotEqual("old note", (await db.KpiDatasetSteps.AsNoTracking().FirstAsync(x => x.DatasetId == now.Id && x.Order == steps[0].Order)).Notes);
    }
}
