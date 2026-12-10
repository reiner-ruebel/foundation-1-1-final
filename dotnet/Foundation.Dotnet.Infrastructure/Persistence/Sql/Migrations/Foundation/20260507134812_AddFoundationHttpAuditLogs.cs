using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationHttpAuditLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Foundation");

            migrationBuilder.CreateTable(
                name: "HttpAuditLogs",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Direction = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ApplicationName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    EnvironmentName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RequestId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ParentAuditLogId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    DurationMs = table.Column<long>(type: "bigint", nullable: false),
                    HttpMethod = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Scheme = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Host = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Path = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    QueryString = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    RoutePattern = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    TargetUrl = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    StatusCode = table.Column<int>(type: "int", nullable: true),
                    Succeeded = table.Column<bool>(type: "bit", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CompanyId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CompanyName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsAuthenticated = table.Column<bool>(type: "bit", nullable: false),
                    RemoteIpAddress = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    ProviderName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    EndpointName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    RequestHeadersJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ResponseHeadersJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RequestBody = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ResponseBody = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RequestBodyTruncated = table.Column<bool>(type: "bit", nullable: false),
                    ResponseBodyTruncated = table.Column<bool>(type: "bit", nullable: false),
                    RequestHeadersRedacted = table.Column<bool>(type: "bit", nullable: false),
                    ResponseHeadersRedacted = table.Column<bool>(type: "bit", nullable: false),
                    RequestBodyRedacted = table.Column<bool>(type: "bit", nullable: false),
                    ResponseBodyRedacted = table.Column<bool>(type: "bit", nullable: false),
                    ExceptionType = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    ExceptionMessage = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ExceptionStackTrace = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HttpAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_CorrelationId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_Direction_StartedAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs",
                columns: new[] { "Direction", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_Path",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "Path");

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_StartedAtUtc",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "StartedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_StatusCode",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "StatusCode");

            migrationBuilder.CreateIndex(
                name: "IX_HttpAuditLogs_TraceId",
                schema: "Foundation",
                table: "HttpAuditLogs",
                column: "TraceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HttpAuditLogs",
                schema: "Foundation");
        }
    }
}
