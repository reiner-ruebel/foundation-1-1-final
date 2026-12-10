using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationAuthAbuseEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuthAbuseEvidence",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AuthPhase = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    KnownUser = table.Column<bool>(type: "bit", nullable: true),
                    AccountCohortToken = table.Column<string>(type: "varchar(96)", unicode: false, maxLength: 96, nullable: true),
                    SourceCohortToken = table.Column<string>(type: "varchar(96)", unicode: false, maxLength: 96, nullable: true),
                    WindowStartedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    WindowEndsAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ObservationCount = table.Column<int>(type: "int", nullable: false),
                    DistinctUnknownAccountCount = table.Column<int>(type: "int", nullable: false),
                    Classifier = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ClassifierMetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthAbuseEvidence", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthAbuseEvidence_Classifier_AuthPhase_AccountCohortToken_OccurredAtUtc",
                schema: "Foundation",
                table: "AuthAbuseEvidence",
                columns: new[] { "Classifier", "AuthPhase", "AccountCohortToken", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthAbuseEvidence_Classifier_AuthPhase_SourceCohortToken_WindowEndsAtUtc",
                schema: "Foundation",
                table: "AuthAbuseEvidence",
                columns: new[] { "Classifier", "AuthPhase", "SourceCohortToken", "WindowEndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthAbuseEvidence_ExpiresAtUtc",
                schema: "Foundation",
                table: "AuthAbuseEvidence",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AuthAbuseEvidence_Kind_OccurredAtUtc",
                schema: "Foundation",
                table: "AuthAbuseEvidence",
                columns: new[] { "Kind", "OccurredAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuthAbuseEvidence",
                schema: "Foundation");
        }
    }
}
