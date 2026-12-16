using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Kpi;

namespace KpiWorkbook.Api.Data;

/// <summary>
/// What every start does to the database, new or made by an earlier version: create it, bring its tables and columns up to date,
/// and add the seed data it lacks (the admin user, settings, KPI formulas, the dashboards), then recalculate weeks of an older version.
/// The upgrade tests run this same sequence on databases made by earlier versions.
/// </summary>
public static class DatabaseStartup
{
    public static async Task RunAsync(KpiDbContext db, UserService users, KpiService kpi, CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);
        await SchemaUpgrade.RunAsync(db, ct);
        await users.SeedAsync(ct);
        await kpi.SeedAsync(ct);
        await KpiFormulaSeed.RunAsync(db, ct); // the KPI formulas held in the database (Settings → KPI formulas)
        await KpiDashboards.SeedPagesAsync(db, ct); // the custom dashboards, once: copies of the app's own pages
        await kpi.RecalculateOutdatedAsync(ct); // weeks calculated by an earlier version
    }
}
