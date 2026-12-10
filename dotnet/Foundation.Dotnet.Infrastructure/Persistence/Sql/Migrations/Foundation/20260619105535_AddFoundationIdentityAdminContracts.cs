using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationIdentityAdminContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConcurrencyStamp",
                schema: "Foundation",
                table: "Companies",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE [Foundation].[Companies] SET [ConcurrencyStamp] = REPLACE(CONVERT(nvarchar(36), NEWID()), '-', '') WHERE [ConcurrencyStamp] IS NULL;");

            migrationBuilder.CreateTable(
                name: "IdentityAuditEvents",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ActorCompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TargetId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TargetDisplayName = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    ReasonCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ReasonText = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    HttpAuditLogId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityAuditEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_ActorUserId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_CorrelationId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_EventType",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "EventType");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_OccurredAtUtc",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_Outcome",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "Outcome");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_TargetType_TargetId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                columns: new[] { "TargetType", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityAuditEvents_TraceId",
                schema: "Foundation",
                table: "IdentityAuditEvents",
                column: "TraceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdentityAuditEvents",
                schema: "Foundation");

            migrationBuilder.DropColumn(
                name: "ConcurrencyStamp",
                schema: "Foundation",
                table: "Companies");
        }
    }
}
