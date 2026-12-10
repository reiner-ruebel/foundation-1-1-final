using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationIdentitySemanticActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AuthFlow",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AuthPhase",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EventFamily",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FailureReasonBucket",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "KnownUser",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TargetUserId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_CompanyId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_EventFamily",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "EventFamily");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_EventFamily_OccurredAtUtc",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                columns: new[] { "EventFamily", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_EventType_OccurredAtUtc",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                columns: new[] { "EventType", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_TargetUserId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "TargetUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_IdentityAuditEvents_CompanyId",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_IdentityAuditEvents_EventFamily",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_IdentityAuditEvents_EventFamily_OccurredAtUtc",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_IdentityAuditEvents_EventType_OccurredAtUtc",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_IdentityAuditEvents_TargetUserId",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "AuthFlow",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "AuthPhase",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "EventFamily",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "FailureReasonBucket",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "KnownUser",
                schema: "Foundation",
                table: "IdentityAuditEvents");

            migrationBuilder.DropColumn(
                name: "TargetUserId",
                schema: "Foundation",
                table: "IdentityAuditEvents");
        }
    }
}
