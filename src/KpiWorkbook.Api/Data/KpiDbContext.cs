using Microsoft.EntityFrameworkCore;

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
    }
}
