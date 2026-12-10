using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddExternalApiAuditEvidenceDebt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExternalApiAuditEvidenceDebts",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuditAttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PreparedAttemptJson = table.Column<string>(type: "nvarchar(max)", maxLength: 1200000, nullable: true),
                    PreparedAttemptSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CurrentPayloadSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    RequestPayloadExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ResponsePayloadExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    RequestPayloadSuppressedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ResponsePayloadSuppressedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    MaximumAttempts = table.Column<int>(type: "int", nullable: false),
                    InitialRetryDelayTicks = table.Column<long>(type: "bigint", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    LeaseOwner = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    FailureCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    InitialFailureCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalApiAuditEvidenceDebts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditEvidenceDebts_AuditAttemptId",
                schema: "Foundation",
                table: "ExternalApiAuditEvidenceDebts",
                column: "AuditAttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditEvidenceDebts_LeaseExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditEvidenceDebts",
                column: "LeaseExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditEvidenceDebts_RequestPayloadExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditEvidenceDebts",
                column: "RequestPayloadExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditEvidenceDebts_ResponsePayloadExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditEvidenceDebts",
                column: "ResponsePayloadExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditEvidenceDebts_State_NextAttemptAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditEvidenceDebts",
                columns: new[] { "State", "NextAttemptAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExternalApiAuditEvidenceDebts",
                schema: "Foundation");
        }
    }
}
