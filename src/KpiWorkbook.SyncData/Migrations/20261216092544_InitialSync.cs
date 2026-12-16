using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KpiWorkbook.SyncData.Migrations
{
    /// <inheritdoc />
    public partial class InitialSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sync");

            migrationBuilder.CreateTable(
                name: "Control",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PausedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ModeChangedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModeChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApplyToDashboards = table.Column<bool>(type: "bit", nullable: false),
                    CurrentWeekMinutes = table.Column<int>(type: "int", nullable: false),
                    RecentWeeks = table.Column<int>(type: "int", nullable: false),
                    RecentWeeksAtMinute = table.Column<int>(type: "int", nullable: false),
                    BackfillWeeks = table.Column<int>(type: "int", nullable: false),
                    BackfillFromHour = table.Column<int>(type: "int", nullable: true),
                    BackfillToHour = table.Column<int>(type: "int", nullable: true),
                    MaxParallelHospitals = table.Column<int>(type: "int", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Control", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ControlLog",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Setting = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OldValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NewValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ControlLog", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ErrorLog",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Level = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Component = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    WeekStart = table.Column<DateTime>(type: "date", nullable: true),
                    JobId = table.Column<long>(type: "bigint", nullable: true),
                    ExceptionType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StackTrace = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Inner = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SqlErrorNumber = table.Column<int>(type: "int", nullable: true),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MachineName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ErrorLog", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HisProject",
                schema: "sync",
                columns: table => new
                {
                    ProjectId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SetupId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SeenAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HisProject", x => x.ProjectId);
                });

            migrationBuilder.CreateTable(
                name: "HospitalControl",
                schema: "sync",
                columns: table => new
                {
                    ProjectId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Enabled = table.Column<bool>(type: "bit", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PausedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ModeChangedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModeChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AdmissionsOn = table.Column<bool>(type: "bit", nullable: false),
                    ApprovalsOn = table.Column<bool>(type: "bit", nullable: false),
                    CancellationsOn = table.Column<bool>(type: "bit", nullable: false),
                    SsiOn = table.Column<bool>(type: "bit", nullable: false),
                    ApplyToDashboards = table.Column<bool>(type: "bit", nullable: false),
                    BackfillFrom = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HospitalControl", x => x.ProjectId);
                });

            migrationBuilder.CreateTable(
                name: "RunRequest",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    FromWeek = table.Column<DateTime>(type: "date", nullable: true),
                    ToWeek = table.Column<DateTime>(type: "date", nullable: true),
                    RequestedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DoneAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Result = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RunRequest", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Snapshot",
                schema: "sync",
                columns: table => new
                {
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WeekStart = table.Column<DateTime>(type: "date", nullable: false),
                    ResultSetsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RowCount = table.Column<int>(type: "int", nullable: false),
                    PulledAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Snapshot", x => new { x.HospitalSlug, x.Source, x.WeekStart });
                });

            migrationBuilder.CreateTable(
                name: "SourceControl",
                schema: "sync",
                columns: table => new
                {
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Enabled = table.Column<bool>(type: "bit", nullable: false),
                    CommandTimeoutSec = table.Column<int>(type: "int", nullable: false),
                    DefaultCommandTimeoutSec = table.Column<int>(type: "int", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceControl", x => x.Kind);
                });

            migrationBuilder.CreateTable(
                name: "SyncJob",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProjectId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WeekStart = table.Column<DateTime>(type: "date", nullable: false),
                    Trigger = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    QueuedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowCount = table.Column<int>(type: "int", nullable: true),
                    Changed = table.Column<bool>(type: "bit", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DurationMs = table.Column<int>(type: "int", nullable: true),
                    RequestId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncJob", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SyncState",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HospitalSlug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WeekStart = table.Column<DateTime>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RowCount = table.Column<int>(type: "int", nullable: false),
                    LastCheckedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextRetryAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LastJobId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncState", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WorkerStatus",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastTickAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Machine = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AppVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    BackfillDone = table.Column<int>(type: "int", nullable: false),
                    BackfillTotal = table.Column<int>(type: "int", nullable: false),
                    BackfillWindowOpen = table.Column<bool>(type: "bit", nullable: false),
                    LastDirectoryRefreshAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DirectoryError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    NextCurrentWeekRun = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextRecentWeeksRun = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProblemsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DroppedLogEntries = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerStatus", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ControlLog_At",
                schema: "sync",
                table: "ControlLog",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_ErrorLog_At",
                schema: "sync",
                table: "ErrorLog",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_ErrorLog_Fingerprint_At",
                schema: "sync",
                table: "ErrorLog",
                columns: new[] { "Fingerprint", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_HospitalControl_HospitalSlug",
                schema: "sync",
                table: "HospitalControl",
                column: "HospitalSlug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RunRequest_DoneAt",
                schema: "sync",
                table: "RunRequest",
                column: "DoneAt");

            migrationBuilder.CreateIndex(
                name: "IX_SyncJob_FinishedAt",
                schema: "sync",
                table: "SyncJob",
                column: "FinishedAt");

            migrationBuilder.CreateIndex(
                name: "IX_SyncJob_Status_Priority_QueuedAt",
                schema: "sync",
                table: "SyncJob",
                columns: new[] { "Status", "Priority", "QueuedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncState_HospitalSlug_Source_WeekStart",
                schema: "sync",
                table: "SyncState",
                columns: new[] { "HospitalSlug", "Source", "WeekStart" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Control",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "ControlLog",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "ErrorLog",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "HisProject",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "HospitalControl",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "RunRequest",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "Snapshot",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "SourceControl",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "SyncJob",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "SyncState",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "WorkerStatus",
                schema: "sync");
        }
    }
}
