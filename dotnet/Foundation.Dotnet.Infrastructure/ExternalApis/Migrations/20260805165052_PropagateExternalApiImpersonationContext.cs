using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.ExternalApis.Migrations
{
    /// <inheritdoc />
    public partial class PropagateExternalApiImpersonationContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_ImpersonationSessionId_StartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                columns: new[] { "ImpersonationSessionId", "StartedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExternalApiAuditAttempts_ImpersonationSessionId_StartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "EffectiveSubjectUserId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "ImpersonationAbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "ImpersonationCorrelationId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartReason",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "ImpersonationStartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");

            migrationBuilder.DropColumn(
                name: "OriginalActorUserId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts");
        }
    }
}
