using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationBackgroundJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Foundation");

            migrationBuilder.CreateTable(
                name: "BackgroundJobs",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JobType = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PayloadType = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    QueueName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    MaxAttempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    LockedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    LockedUntilUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    HeartbeatAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    LastErrorType = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    LastErrorMessage = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    LastErrorStackTrace = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ProgressMessage = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ProgressPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    ProgressCurrent = table.Column<long>(type: "bigint", nullable: true),
                    ProgressTotal = table.Column<long>(type: "bigint", nullable: true),
                    ProgressUpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ResultArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultArtifactType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ResultSummaryJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RequestId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedByAuditLogId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedByUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreatedByCompanyId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedByCompanyName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CancellationRequestedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackgroundJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BackgroundJobEvents",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackgroundJobId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    StatusBefore = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    StatusAfter = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ProgressPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    ProgressCurrent = table.Column<long>(type: "bigint", nullable: true),
                    ProgressTotal = table.Column<long>(type: "bigint", nullable: true),
                    DataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ExceptionType = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    ExceptionMessage = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ExceptionStackTrace = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackgroundJobEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BackgroundJobEvents_BackgroundJobs_BackgroundJobId",
                        column: x => x.BackgroundJobId,
                        principalSchema: "Foundation",
                        principalTable: "BackgroundJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobEvents_BackgroundJobId_CreatedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobEvents",
                columns: new[] { "BackgroundJobId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobEvents_EventType",
                schema: "Foundation",
                table: "BackgroundJobEvents",
                column: "EventType");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_CorrelationId",
                schema: "Foundation",
                table: "BackgroundJobs",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_CreatedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_JobType",
                schema: "Foundation",
                table: "BackgroundJobs",
                column: "JobType");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_QueueName_Status_ScheduledAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs",
                columns: new[] { "QueueName", "Status", "ScheduledAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_Status_ScheduledAtUtc_Priority",
                schema: "Foundation",
                table: "BackgroundJobs",
                columns: new[] { "Status", "ScheduledAtUtc", "Priority" });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_TraceId",
                schema: "Foundation",
                table: "BackgroundJobs",
                column: "TraceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BackgroundJobEvents",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "BackgroundJobs",
                schema: "Foundation");
        }
    }
}
