using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KpiWorkbook.SyncData;

/// <summary>The "sync" schema. Its migrations are this assembly's, with their history in sync.__EFMigrationsHistory.</summary>
public sealed class SyncDbContext(DbContextOptions<SyncDbContext> options) : DbContext(options)
{
    public const string Schema = "sync";

    public DbSet<SyncControl> Controls => Set<SyncControl>();
    public DbSet<SyncHospitalControl> HospitalControls => Set<SyncHospitalControl>();
    public DbSet<SyncSourceControl> SourceControls => Set<SyncSourceControl>();
    public DbSet<SyncControlLog> ControlLog => Set<SyncControlLog>();
    public DbSet<SyncRunRequest> RunRequests => Set<SyncRunRequest>();
    public DbSet<SyncWorkerStatus> WorkerStatus => Set<SyncWorkerStatus>();
    public DbSet<SyncHisProject> HisProjects => Set<SyncHisProject>();
    public DbSet<SyncState> States => Set<SyncState>();
    public DbSet<SyncSnapshot> Snapshots => Set<SyncSnapshot>();
    public DbSet<SyncJob> Jobs => Set<SyncJob>();
    public DbSet<SyncErrorLog> ErrorLog => Set<SyncErrorLog>();

    /// <summary>SQL Server options for this context, with the migrations history in the sync schema.</summary>
    public static void Configure(DbContextOptionsBuilder b, string connectionString) =>
        b.UseSqlServer(connectionString, o => o.MigrationsHistoryTable("__EFMigrationsHistory", Schema).EnableRetryOnFailure(3));

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.HasDefaultSchema(Schema);

        m.Entity<SyncControl>(e =>
        {
            e.ToTable("Control");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Mode).HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ModeChangedBy).HasMaxLength(100);
            e.Property(x => x.UpdatedBy).HasMaxLength(100);
        });
        m.Entity<SyncHospitalControl>(e =>
        {
            e.ToTable("HospitalControl");
            e.HasKey(x => x.ProjectId);
            e.Property(x => x.ProjectId).HasMaxLength(50);
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.HasIndex(x => x.HospitalSlug).IsUnique();
            e.Property(x => x.Mode).HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ModeChangedBy).HasMaxLength(100);
            e.Property(x => x.CreatedBy).HasMaxLength(100);
            e.Property(x => x.UpdatedBy).HasMaxLength(100);
        });
        m.Entity<SyncSourceControl>(e =>
        {
            e.ToTable("SourceControl");
            e.HasKey(x => x.Kind);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.UpdatedBy).HasMaxLength(100);
        });
        m.Entity<SyncControlLog>(e =>
        {
            e.ToTable("ControlLog");
            e.Property(x => x.UserName).HasMaxLength(100);
            e.Property(x => x.Scope).HasMaxLength(100);
            e.Property(x => x.Setting).HasMaxLength(100);
            e.Property(x => x.OldValue).HasMaxLength(500);
            e.Property(x => x.NewValue).HasMaxLength(500);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => x.At);
        });
        m.Entity<SyncRunRequest>(e =>
        {
            e.ToTable("RunRequest");
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.RequestedBy).HasMaxLength(100);
            e.Property(x => x.Result).HasMaxLength(1000);
            e.Property(x => x.FromWeek).HasColumnType("date");
            e.Property(x => x.ToWeek).HasColumnType("date");
            e.HasIndex(x => x.DoneAt);
        });
        m.Entity<SyncWorkerStatus>(e =>
        {
            e.ToTable("WorkerStatus");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.State).HasMaxLength(20);
            e.Property(x => x.Machine).HasMaxLength(100);
            e.Property(x => x.AppVersion).HasMaxLength(50);
            e.Property(x => x.DirectoryError).HasMaxLength(1000);
        });
        m.Entity<SyncHisProject>(e =>
        {
            e.ToTable("HisProject");
            e.HasKey(x => x.ProjectId);
            e.Property(x => x.ProjectId).HasMaxLength(50);
            e.Property(x => x.SetupId).HasMaxLength(50);
            e.Property(x => x.Name).HasMaxLength(200);
        });
        m.Entity<SyncState>(e =>
        {
            e.ToTable("SyncState");
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.WeekStart).HasColumnType("date");
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Hash).HasMaxLength(64);
            e.Property(x => x.Error).HasMaxLength(1000);
            e.HasIndex(x => new { x.HospitalSlug, x.Source, x.WeekStart }).IsUnique();
        });
        m.Entity<SyncSnapshot>(e =>
        {
            e.ToTable("Snapshot");
            e.HasKey(x => new { x.HospitalSlug, x.Source, x.WeekStart });
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.WeekStart).HasColumnType("date");
            e.Property(x => x.Hash).HasMaxLength(64);
        });
        m.Entity<SyncJob>(e =>
        {
            e.ToTable("SyncJob");
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.Property(x => x.ProjectId).HasMaxLength(50);
            e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.WeekStart).HasColumnType("date");
            e.Property(x => x.Trigger).HasMaxLength(20);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(1000);
            e.HasIndex(x => new { x.Status, x.Priority, x.QueuedAt });
            e.HasIndex(x => x.FinishedAt);
        });
        m.Entity<SyncErrorLog>(e =>
        {
            e.ToTable("ErrorLog");
            e.Property(x => x.Level).HasMaxLength(20);
            e.Property(x => x.Component).HasMaxLength(200);
            e.Property(x => x.HospitalSlug).HasMaxLength(100);
            e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.WeekStart).HasColumnType("date");
            e.Property(x => x.ExceptionType).HasMaxLength(300);
            e.Property(x => x.Fingerprint).HasMaxLength(64);
            e.Property(x => x.MachineName).HasMaxLength(100);
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.Fingerprint, x.At });
        });
    }
}

/// <summary>For `dotnet ef migrations add`: a context with no live database.</summary>
public sealed class SyncDbContextFactory : IDesignTimeDbContextFactory<SyncDbContext>
{
    public SyncDbContext CreateDbContext(string[] args)
    {
        var b = new DbContextOptionsBuilder<SyncDbContext>();
        SyncDbContext.Configure(b, "Server=localhost;Database=design;Trusted_Connection=True;TrustServerCertificate=True");
        return new SyncDbContext(b.Options);
    }
}
