using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace KpiWorkbook.Api.Data;

/// <summary>The app's single SQLite database (data/kpi.db): hospitals, weeks, their file rows, the settings and the users.</summary>
public sealed class KpiDbContext(DbContextOptions<KpiDbContext> options) : DbContext(options)
{
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<KpiWeek> KpiWeeks => Set<KpiWeek>();
    public DbSet<KpiAdmissionRow> KpiAdmissionRows => Set<KpiAdmissionRow>();
    public DbSet<KpiApprovalRow> KpiApprovalRows => Set<KpiApprovalRow>();
    public DbSet<KpiCancellationRow> KpiCancellationRows => Set<KpiCancellationRow>();
    public DbSet<KpiSsiRow> KpiSsiRows => Set<KpiSsiRow>();
    public DbSet<KpiRejectionRule> KpiRejectionRules => Set<KpiRejectionRule>();
    public DbSet<KpiCancellationRule> KpiCancellationRules => Set<KpiCancellationRule>();
    public DbSet<KpiCategory> KpiCategories => Set<KpiCategory>();
    public DbSet<KpiClinic> KpiClinics => Set<KpiClinic>();
    public DbSet<KpiSurgeon> KpiSurgeons => Set<KpiSurgeon>();
    public DbSet<KpiTarget> KpiTargets => Set<KpiTarget>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<KpiDefinition> KpiDefinitions => Set<KpiDefinition>();
    public DbSet<KpiFormula> KpiFormulas => Set<KpiFormula>();
    public DbSet<KpiDataset> KpiDatasets => Set<KpiDataset>();
    public DbSet<KpiDatasetStep> KpiDatasetSteps => Set<KpiDatasetStep>();
    public DbSet<KpiParameter> KpiParameters => Set<KpiParameter>();
    public DbSet<KpiField> KpiFields => Set<KpiField>();
    public DbSet<KpiParityResult> KpiParityResults => Set<KpiParityResult>();
    public DbSet<KpiEngineSetting> KpiEngineSettings => Set<KpiEngineSetting>();
    public DbSet<KpiEngineChange> KpiEngineChanges => Set<KpiEngineChange>();
    public DbSet<KpiDashboardLayout> KpiDashboardLayouts => Set<KpiDashboardLayout>();
    public DbSet<KpiDashboardPage> KpiDashboardPages => Set<KpiDashboardPage>();
    public DbSet<KpiGroupDefinition> KpiGroups => Set<KpiGroupDefinition>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Hospital>().HasIndex(h => h.Slug).IsUnique();
        b.Entity<KpiWeek>().HasIndex(w => new { w.HospitalId, w.WeekStart });
        b.Entity<KpiAdmissionRow>().HasIndex(r => r.WeekId);
        b.Entity<KpiApprovalRow>().HasIndex(r => r.WeekId);
        b.Entity<KpiCancellationRow>().HasIndex(r => r.WeekId);
        b.Entity<KpiSsiRow>().HasIndex(r => r.WeekId);
        b.Entity<KpiSsiRow>().HasOne<KpiWeek>().WithMany().HasForeignKey(r => r.WeekId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KpiCancellationRule>().HasIndex(r => r.SortOrder);
        b.Entity<KpiCategory>().HasIndex(c => new { c.Kind, c.SortOrder });
        b.Entity<KpiAdmissionRow>().HasOne<KpiWeek>().WithMany().HasForeignKey(r => r.WeekId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KpiApprovalRow>().HasOne<KpiWeek>().WithMany().HasForeignKey(r => r.WeekId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KpiCancellationRow>().HasOne<KpiWeek>().WithMany().HasForeignKey(r => r.WeekId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KpiRejectionRule>().HasIndex(r => r.SortOrder);
        b.Entity<KpiClinic>().HasIndex(c => c.SortOrder);
        b.Entity<KpiSurgeon>().HasIndex(s => s.SortOrder);
        b.Entity<KpiTarget>().HasIndex(t => new { t.Code, t.HospitalId });
        b.Entity<AppUser>().HasIndex(u => u.UserName).IsUnique();
        b.Entity<KpiDefinition>().HasKey(d => d.Code);
        b.Entity<KpiFormula>().HasIndex(f => new { f.Code, f.Version }).IsUnique();
        b.Entity<KpiDataset>().HasIndex(d => new { d.Key, d.Version }).IsUnique();
        b.Entity<KpiDatasetStep>().HasIndex(s => new { s.DatasetId, s.Order });
        b.Entity<KpiDatasetStep>().HasOne<KpiDataset>().WithMany().HasForeignKey(s => s.DatasetId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KpiParameter>().HasKey(p => p.Key);
        b.Entity<KpiField>().HasIndex(f => new { f.Source, f.SortOrder });
        b.Entity<KpiParityResult>().HasKey(p => p.Code);
        b.Entity<KpiEngineSetting>().HasKey(p => p.Key);
        b.Entity<KpiEngineChange>().HasIndex(c => c.At);
        b.Entity<KpiDashboardLayout>().HasKey(l => l.Section);
        b.Entity<KpiDashboardPage>().HasKey(l => l.Key);
        b.Entity<KpiGroupDefinition>().HasKey(g => g.Key);

        // The app's own time stamps are written as DateTime.UtcNow, but SQLite gives them back with no kind, and the browser
        // would read them as local time. Read them as UTC. The times from the hospital files (WeekStart, SurgeryDate, RequestedAt…)
        // are the hospital's clock times and stay as they are.
        var utc = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var utcOrNull = new ValueConverter<DateTime?, DateTime?>(v => v, v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));
        foreach (var e in b.Model.GetEntityTypes())
            foreach (var p in e.GetProperties().Where(p => UtcStamps.Contains(p.Name)))
                if (p.ClrType == typeof(DateTime)) p.SetValueConverter(utc);
                else if (p.ClrType == typeof(DateTime?)) p.SetValueConverter(utcOrNull);
    }

    /// <summary>The columns that hold the app's own UTC time stamps.</summary>
    public static readonly HashSet<string> UtcStamps = ["CreatedAt", "UpdatedAt", "PublishedAt", "CheckedAt", "At", "LockedUntil", "LastSignInAt"];
}
