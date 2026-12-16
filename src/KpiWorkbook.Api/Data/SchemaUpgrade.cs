using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Data;

/// <summary>
/// Brings a database made by an earlier version up to date. EnsureCreated only makes a new database, so the tables and
/// columns added since are added here, and the data moved: every step checks first, so it runs safely on every start.
/// <list type="bullet">
/// <item>Hospitals: the three hospitals of the group; the weeks and the surgeon roster made before them belong to Al Suwaidi.</item>
/// <item>Clinic lists A (admissions) and B (Approval Desk): the one earlier list becomes both.</item>
/// <item>KPI codes K1–K8 become A1–A8 (ORT001 specification); rejection categories follow the specification's split.</item>
/// <item>Spec v1.1: the SSI report rows, imported weeks, editable categories and the cancellation reason mapping; A1 is gone.</item>
/// </list>
/// </summary>
public static class SchemaUpgrade
{
    public static readonly (string Slug, string Name)[] Hospitals = [("al-suwaidi", "Al Suwaidi"), ("al-rayan", "Al Rayan"), ("al-sahafa", "Al Sahafa")];

    public static async Task RunAsync(KpiDbContext db, CancellationToken ct = default)
    {
        await Exec(db, """
            CREATE TABLE IF NOT EXISTS "Hospitals" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Hospitals" PRIMARY KEY, "Slug" TEXT NOT NULL, "Name" TEXT NOT NULL, "SortOrder" INTEGER NOT NULL,
                "OrRooms" TEXT NULL, "SessionStart" TEXT NULL, "SessionEnd" TEXT NULL, "WorkingDays" TEXT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Hospitals_Slug" ON "Hospitals" ("Slug");
            """, ct);
        await AddColumn(db, "KpiWeeks", "HospitalId", "TEXT NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'", ct);
        await AddColumn(db, "KpiWeeks", "EntriesJson", "TEXT NULL", ct);
        await AddColumn(db, "KpiWeeks", "CalcVersion", "INTEGER NOT NULL DEFAULT 0", ct);
        await AddColumn(db, "KpiWeeks", "CodedKpisJson", "TEXT NULL", ct);
        await AddColumn(db, "KpiApprovalRows", "ReasonCategory", "TEXT NULL", ct);
        // Spec v1.1: the SSI report (4th file), weeks imported from a compiled workbook, the cancellation date note,
        // editable categories and the cancellation reason mapping.
        await AddColumn(db, "KpiWeeks", "SsiFile", "TEXT NULL", ct);
        await AddColumn(db, "KpiWeeks", "SsiRows", "INTEGER NOT NULL DEFAULT 0", ct);
        await AddColumn(db, "KpiWeeks", "Imported", "INTEGER NOT NULL DEFAULT 0", ct);
        await AddColumn(db, "KpiWeeks", "ImportedValuesJson", "TEXT NULL", ct);
        await AddColumn(db, "KpiWeeks", "ImportedFrom", "TEXT NULL", ct);
        await AddColumn(db, "KpiCancellationRows", "DateNote", "TEXT NULL", ct);
        // HIS sync: where a week's rows come from, and the snapshots a synced week was built from.
        await AddColumn(db, "KpiWeeks", "Origin", "TEXT NOT NULL DEFAULT 'upload'", ct);
        await AddColumn(db, "KpiWeeks", "SyncHash", "TEXT NULL", ct);
        await AddColumn(db, "KpiWeeks", "SyncedAt", "TEXT NULL", ct);
        await Exec(db, """UPDATE "KpiWeeks" SET "Origin" = 'imported' WHERE "Imported" = 1 AND "Origin" = 'upload';""", ct);
        await Exec(db, """
            CREATE TABLE IF NOT EXISTS "KpiSsiRows" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiSsiRows" PRIMARY KEY, "WeekId" TEXT NOT NULL, "RowNo" INTEGER NOT NULL, "SsiId" TEXT NULL,
                "SurgeryDate" TEXT NULL, "PatientId" TEXT NULL, "AdmissionNo" TEXT NULL, "OtReservationId" TEXT NULL, "OrRoom" TEXT NULL,
                "ProcedureCode" TEXT NULL, "ProcedureName" TEXT NULL, "Specialty" TEXT NULL, "Status" TEXT NULL, "Surgeon" TEXT NULL,
                "Anaesthetist" TEXT NULL, "RoomIn" TEXT NULL, "RoomOut" TEXT NULL, "AnaesthesiaStart" TEXT NULL, "AnaesthesiaEnd" TEXT NULL,
                "OperationStart" TEXT NULL, "OperationEnd" TEXT NULL, "RowJson" TEXT NULL,
                CONSTRAINT "FK_KpiSsiRows_KpiWeeks_WeekId" FOREIGN KEY ("WeekId") REFERENCES "KpiWeeks" ("Id") ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS "IX_KpiSsiRows_WeekId" ON "KpiSsiRows" ("WeekId");
            CREATE TABLE IF NOT EXISTS "KpiCategories" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCategories" PRIMARY KEY, "Kind" TEXT NOT NULL, "Name" TEXT NOT NULL, "NoShow" INTEGER NOT NULL, "SortOrder" INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS "IX_KpiCategories_Kind_SortOrder" ON "KpiCategories" ("Kind", "SortOrder");
            CREATE TABLE IF NOT EXISTS "KpiCancellationRules" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCancellationRules" PRIMARY KEY, "Phrase" TEXT NOT NULL, "Category" TEXT NOT NULL, "SortOrder" INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS "IX_KpiCancellationRules_SortOrder" ON "KpiCancellationRules" ("SortOrder");
            """, ct);
        // OR capacity: the weekly capacity hours replace the room list and the session times (their columns stay, unused).
        await AddColumn(db, "Hospitals", "CapacityHours", "REAL NULL", ct);
        var newLists = await AddColumn(db, "KpiClinics", "List", "TEXT NOT NULL DEFAULT 'A'", ct);
        await AddColumn(db, "KpiSurgeons", "HospitalId", "TEXT NULL", ct);
        await AddColumn(db, "KpiTargets", "HospitalId", "TEXT NULL", ct);
        // Users: a hospital (null = the group), and the roles admin / editor / viewer ("office" was the read-and-upload role).
        await AddColumn(db, "Users", "HospitalId", "TEXT NULL", ct);
        await Exec(db, """UPDATE "Users" SET "Role" = 'viewer' WHERE "Role" = 'office';""", ct);
        await Exec(db, """
            DROP INDEX IF EXISTS "IX_KpiTargets_Code";
            CREATE INDEX IF NOT EXISTS "IX_KpiTargets_Code_HospitalId" ON "KpiTargets" ("Code", "HospitalId");
            DROP INDEX IF EXISTS "IX_KpiWeeks_WeekStart";
            CREATE INDEX IF NOT EXISTS "IX_KpiWeeks_HospitalId_WeekStart" ON "KpiWeeks" ("HospitalId", "WeekStart");
            """, ct);

        // KPI formulas held in the database (seeded by KpiFormulaSeed).
        await Exec(db, """
            CREATE TABLE IF NOT EXISTS "KpiDefinitions" (
                "Code" TEXT NOT NULL CONSTRAINT "PK_KpiDefinitions" PRIMARY KEY, "Group" TEXT NOT NULL, "Name" TEXT NOT NULL, "Unit" TEXT NOT NULL,
                "Better" TEXT NOT NULL, "Aggregation" TEXT NOT NULL, "Method" TEXT NOT NULL, "SourceText" TEXT NOT NULL, "Rolling" INTEGER NOT NULL,
                "SortOrder" INTEGER NOT NULL, "Engine" TEXT NOT NULL, "SeedHash" TEXT NULL, "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS "KpiFormulas" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiFormulas" PRIMARY KEY, "Code" TEXT NOT NULL, "Version" INTEGER NOT NULL, "Status" TEXT NOT NULL,
                "Mode" TEXT NOT NULL, "DatasetKey" TEXT NULL, "FilterExpr" TEXT NULL, "NumeratorExpr" TEXT NULL, "DenominatorExpr" TEXT NULL,
                "ValueExpr" TEXT NULL, "MinExpr" TEXT NULL, "MinInclusive" INTEGER NOT NULL, "MaxExpr" TEXT NULL, "MaxInclusive" INTEGER NOT NULL,
                "DetailTemplate" TEXT NULL, "Notes" TEXT NULL, "SeedHash" TEXT NULL, "CreatedBy" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL,
                "PublishedBy" TEXT NULL, "PublishedAt" TEXT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_KpiFormulas_Code_Version" ON "KpiFormulas" ("Code", "Version");
            CREATE TABLE IF NOT EXISTS "KpiDatasets" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiDatasets" PRIMARY KEY, "Key" TEXT NOT NULL, "Version" INTEGER NOT NULL, "Status" TEXT NOT NULL,
                "Name" TEXT NOT NULL, "Description" TEXT NULL, "BaseKey" TEXT NOT NULL, "SeedHash" TEXT NULL, "CreatedBy" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL, "PublishedBy" TEXT NULL, "PublishedAt" TEXT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_KpiDatasets_Key_Version" ON "KpiDatasets" ("Key", "Version");
            CREATE TABLE IF NOT EXISTS "KpiDatasetSteps" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiDatasetSteps" PRIMARY KEY, "DatasetId" TEXT NOT NULL, "Order" INTEGER NOT NULL, "Op" TEXT NOT NULL,
                "Expr" TEXT NULL, "KeyExpr" TEXT NULL, "OrderExpr" TEXT NULL, "Alias" TEXT NULL, "RefDataset" TEXT NULL, "RefKeyExpr" TEXT NULL, "Notes" TEXT NULL,
                CONSTRAINT "FK_KpiDatasetSteps_KpiDatasets_DatasetId" FOREIGN KEY ("DatasetId") REFERENCES "KpiDatasets" ("Id") ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS "IX_KpiDatasetSteps_DatasetId_Order" ON "KpiDatasetSteps" ("DatasetId", "Order");
            CREATE TABLE IF NOT EXISTS "KpiParameters" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_KpiParameters" PRIMARY KEY, "Label" TEXT NOT NULL, "Type" TEXT NOT NULL, "ValueJson" TEXT NOT NULL,
                "DefaultJson" TEXT NOT NULL, "Unit" TEXT NULL, "Min" REAL NULL, "Max" REAL NULL, "Description" TEXT NULL, "SortOrder" INTEGER NOT NULL,
                "SeedHash" TEXT NULL, "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS "KpiFields" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiFields" PRIMARY KEY, "Source" TEXT NOT NULL, "Name" TEXT NOT NULL, "Type" TEXT NOT NULL,
                "Origin" TEXT NOT NULL, "Description" TEXT NULL, "SortOrder" INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS "IX_KpiFields_Source_SortOrder" ON "KpiFields" ("Source", "SortOrder");
            CREATE TABLE IF NOT EXISTS "KpiParityResults" (
                "Code" TEXT NOT NULL CONSTRAINT "PK_KpiParityResults" PRIMARY KEY, "CheckedAt" TEXT NOT NULL, "Weeks" INTEGER NOT NULL,
                "Matches" INTEGER NOT NULL, "MismatchesJson" TEXT NULL);
            CREATE TABLE IF NOT EXISTS "KpiEngineSettings" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_KpiEngineSettings" PRIMARY KEY, "Value" TEXT NOT NULL, "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS "KpiEngineChanges" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_KpiEngineChanges" PRIMARY KEY, "At" TEXT NOT NULL, "By" TEXT NOT NULL, "Kind" TEXT NOT NULL,
                "Subject" TEXT NOT NULL, "Summary" TEXT NOT NULL, "DetailsJson" TEXT NULL);
            CREATE INDEX IF NOT EXISTS "IX_KpiEngineChanges_At" ON "KpiEngineChanges" ("At");
            CREATE TABLE IF NOT EXISTS "KpiDashboardLayouts" (
                "Section" TEXT NOT NULL CONSTRAINT "PK_KpiDashboardLayouts" PRIMARY KEY, "CodesJson" TEXT NOT NULL, "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS "KpiDashboardPages" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_KpiDashboardPages" PRIMARY KEY, "Label" TEXT NOT NULL, "Title" TEXT NOT NULL, "Purpose" TEXT NOT NULL,
                "Icon" TEXT NOT NULL, "SortOrder" INTEGER NOT NULL, "Status" TEXT NOT NULL, "Seeded" INTEGER NOT NULL, "LayoutJson" TEXT NULL,
                "CreatedBy" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS "KpiGroups" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_KpiGroups" PRIMARY KEY, "Name" TEXT NOT NULL, "SortOrder" INTEGER NOT NULL,
                "UpdatedBy" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);
            """, ct);

        // KpiDefinitions had an "Enabled" flag (dropped: nothing used it). The definitions only the seed wrote are removed with it, so the seed
        // writes them again under the new fingerprint; an admin's edited definitions stay.
        if (await HasColumn(db, "KpiDefinitions", "Enabled", ct))
        {
            await Exec(db, """DELETE FROM "KpiDefinitions" WHERE "UpdatedBy" = 'seed'""", ct);
            await Exec(db, """ALTER TABLE "KpiDefinitions" DROP COLUMN "Enabled";""", ct);
        }

        // The three hospitals.
        var have = await db.Hospitals.Select(h => h.Slug).ToListAsync(ct);
        for (var i = 0; i < Hospitals.Length; i++)
            if (!have.Contains(Hospitals[i].Slug))
                db.Hospitals.Add(new Hospital { Id = Guid.NewGuid(), Slug = Hospitals[i].Slug, Name = Hospitals[i].Name, SortOrder = i + 1 });
        await db.SaveChangesAsync(ct);
        var first = await db.Hospitals.OrderBy(h => h.SortOrder).Select(h => h.Id).FirstAsync(ct);

        // Weeks and surgeons from before the hospitals: Al Suwaidi's.
        await db.KpiWeeks.Where(w => w.HospitalId == Guid.Empty).ExecuteUpdateAsync(s => s.SetProperty(w => w.HospitalId, first), ct);
        await db.KpiSurgeons.Where(s => s.HospitalId == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.HospitalId, first), ct);

        // One clinic list before: it becomes list A and list B.
        if (newLists && !await db.KpiClinics.AnyAsync(c => c.List == "B", ct))
        {
            var a = await db.KpiClinics.AsNoTracking().Where(c => c.List == "A").OrderBy(c => c.SortOrder).ToListAsync(ct);
            db.KpiClinics.AddRange(a.Select(c => new KpiClinic { Id = Guid.NewGuid(), List = "B", Name = c.Name, SortOrder = c.SortOrder }));
            await db.SaveChangesAsync(ct);
        }

        // KPI codes and rejection categories of the specification.
        await Exec(db, """
            UPDATE "KpiTargets" SET "Code" = 'A' || substr("Code", 2) WHERE "Code" GLOB 'K[1-8]';
            UPDATE "KpiRejectionRules" SET "Category" = 'Medical' WHERE "Category" = 'Need Medical Justification';
            UPDATE "KpiRejectionRules" SET "Category" = 'Technical' WHERE "Category" = 'Wrong Code';
            UPDATE "KpiRejectionRules" SET "Category" = 'Unclassified' WHERE "Category" = 'Others';
            DELETE FROM "KpiTargets" WHERE "Code" = 'A1';
            """, ct);
        db.ChangeTracker.Clear();
    }

    private static Task Exec(KpiDbContext db, string sql, CancellationToken ct) => db.Database.ExecuteSqlRawAsync(sql, ct);

    private static async Task<bool> HasColumn(KpiDbContext db, string table, string column, CancellationToken ct)
    {
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    /// <summary>Add the column when the table does not have it; true when it was added.</summary>
    private static async Task<bool> AddColumn(KpiDbContext db, string table, string column, string type, CancellationToken ct)
    {
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync(ct);
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) > 0) return false;
        }
        await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {type}", ct);
        return true;
    }
}
