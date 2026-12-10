using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class PropagateFoundationImpersonationContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "Notifications",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "Notifications",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "Notifications",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "Notifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "Artifacts",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "Artifacts",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "Artifacts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "Artifacts",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "Artifacts",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "Artifacts",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_ImpersonationSessionId_CreatedAtUtc",
                schema: "Foundation",
                table: "Notifications",
                columns: new[] { "ImpersonationSessionId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_ImpersonationSessionId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "ImpersonationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_ImpersonationSessionId",
                schema: "Foundation",
                table: "BackgroundJobs",
                column: "ImpersonationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_ImpersonationSessionId",
                schema: "Foundation",
                table: "Artifacts",
                column: "ImpersonationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactLifecycleActivities_ImpersonationSessionId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities",
                column: "ImpersonationSessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notifications_ImpersonationSessionId_CreatedAtUtc",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_HttpAuditLogs_ImpersonationSessionId",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_BackgroundJobs_ImpersonationSessionId",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropIndex(
                name: "IX_Artifacts_ImpersonationSessionId",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropIndex(
                name: "IX_ArtifactLifecycleActivities_ImpersonationSessionId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "HttpAuditLogs");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "ArtifactLifecycleActivities");
        }
    }
}
