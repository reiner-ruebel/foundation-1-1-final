using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.ExternalApis.Migrations
{
    /// <inheritdoc />
    public partial class AddExternalApiAuditAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Foundation");

            migrationBuilder.CreateTable(
                name: "ExternalApiAuditAttempts",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LogicalCallId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessCorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    AttemptOrdinal = table.Column<int>(type: "int", nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EndpointName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    AuditManifestVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    HttpMethod = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Scheme = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Host = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Path = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    QueryNamesJson = table.Column<string>(type: "nvarchar(max)", maxLength: 16384, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    DurationMs = table.Column<long>(type: "bigint", nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StatusCode = table.Column<int>(type: "int", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RequestHeadersJson = table.Column<string>(type: "nvarchar(max)", maxLength: 32768, nullable: false),
                    ResponseHeadersJson = table.Column<string>(type: "nvarchar(max)", maxLength: 32768, nullable: false),
                    RequestBodyState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RequestBody = table.Column<string>(type: "nvarchar(max)", maxLength: 256, nullable: true),
                    RequestOriginalByteCount = table.Column<long>(type: "bigint", nullable: false),
                    RequestRedactedByteCount = table.Column<long>(type: "bigint", nullable: false),
                    RequestRedactedSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RequestBodyTruncated = table.Column<bool>(type: "bit", nullable: false),
                    RequestPayloadExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ResponseBodyState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ResponseBody = table.Column<string>(type: "nvarchar(max)", maxLength: 256, nullable: true),
                    ResponseOriginalByteCount = table.Column<long>(type: "bigint", nullable: false),
                    ResponseRedactedByteCount = table.Column<long>(type: "bigint", nullable: false),
                    ResponseRedactedSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ResponseBodyTruncated = table.Column<bool>(type: "bit", nullable: false),
                    ResponsePayloadExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalApiAuditAttempts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_BusinessCorrelationId",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                column: "BusinessCorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_LogicalCallId_AttemptOrdinal",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                columns: new[] { "LogicalCallId", "AttemptOrdinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_Outcome_StatusCode_StartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                columns: new[] { "Outcome", "StatusCode", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_ProviderName_EndpointName_StartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                columns: new[] { "ProviderName", "EndpointName", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_RequestPayloadExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                column: "RequestPayloadExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_ResponsePayloadExpiresAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                column: "ResponsePayloadExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalApiAuditAttempts_StartedAtUtc",
                schema: "Foundation",
                table: "ExternalApiAuditAttempts",
                column: "StartedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExternalApiAuditAttempts",
                schema: "Foundation");
        }
    }
}
