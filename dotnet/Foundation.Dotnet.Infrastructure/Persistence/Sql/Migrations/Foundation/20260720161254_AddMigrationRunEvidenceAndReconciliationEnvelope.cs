using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddMigrationRunEvidenceAndReconciliationEnvelope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MigrationRunArtifactAssociations",
                schema: "Foundation",
                columns: table => new
                {
                    ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MigrationRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationRunArtifactAssociations", x => x.ArtifactId);
                    table.UniqueConstraint("AK_MigrationRunArtifactAssociations_MigrationRunId_ArtifactId", x => new { x.MigrationRunId, x.ArtifactId });
                    table.ForeignKey(
                        name: "FK_MigrationRunArtifactAssociations_Artifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalSchema: "Foundation",
                        principalTable: "Artifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MigrationRunArtifactAssociations_MigrationRuns_MigrationRunId",
                        column: x => x.MigrationRunId,
                        principalSchema: "Foundation",
                        principalTable: "MigrationRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MigrationRunReconciliationEnvelopes",
                schema: "Foundation",
                columns: table => new
                {
                    MigrationRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TotalCount = table.Column<int>(type: "int", nullable: false),
                    MatchedCount = table.Column<int>(type: "int", nullable: false),
                    ExceptionCount = table.Column<int>(type: "int", nullable: false),
                    EvidenceArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationRunReconciliationEnvelopes", x => x.MigrationRunId);
                    table.CheckConstraint("CK_MigrationRunReconciliationEnvelopes_AggregateCounts", "[TotalCount] >= 0 AND [MatchedCount] >= 0 AND [ExceptionCount] >= 0 AND [MatchedCount] + [ExceptionCount] <= [TotalCount]");
                    table.ForeignKey(
                        name: "FK_MigrationRunReconciliationEnvelopes_MigrationRunArtifactAssociations_MigrationRunId_EvidenceArtifactId",
                        columns: x => new { x.MigrationRunId, x.EvidenceArtifactId },
                        principalSchema: "Foundation",
                        principalTable: "MigrationRunArtifactAssociations",
                        principalColumns: new[] { "MigrationRunId", "ArtifactId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MigrationRunReconciliationEnvelopes_MigrationRuns_MigrationRunId",
                        column: x => x.MigrationRunId,
                        principalSchema: "Foundation",
                        principalTable: "MigrationRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MigrationRunArtifactAssociations_MigrationRunId",
                schema: "Foundation",
                table: "MigrationRunArtifactAssociations",
                column: "MigrationRunId");

            migrationBuilder.CreateIndex(
                name: "IX_MigrationRunReconciliationEnvelopes_MigrationRunId_EvidenceArtifactId",
                schema: "Foundation",
                table: "MigrationRunReconciliationEnvelopes",
                columns: new[] { "MigrationRunId", "EvidenceArtifactId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MigrationRunReconciliationEnvelopes",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "MigrationRunArtifactAssociations",
                schema: "Foundation");
        }
    }
}
