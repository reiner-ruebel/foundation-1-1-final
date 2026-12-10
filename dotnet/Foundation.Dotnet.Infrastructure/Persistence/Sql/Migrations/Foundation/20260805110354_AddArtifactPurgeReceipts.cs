using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddArtifactPurgeReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArtifactPurgeReceipts",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ArtifactType = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    JobId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Producer = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RetentionCategory = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ContentHash = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: true),
                    ActorUserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    PolicyCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ReasonCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ManualRetentionOverride = table.Column<bool>(type: "bit", nullable: false),
                    EligibleAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    PurgedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    PhysicalCleanupCompleted = table.Column<bool>(type: "bit", nullable: false),
                    PhysicalCleanupCompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArtifactPurgeReceipts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactPurgeReceipts_ArtifactId",
                schema: "Foundation",
                table: "ArtifactPurgeReceipts",
                column: "ArtifactId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactPurgeReceipts_PurgedAtUtc",
                schema: "Foundation",
                table: "ArtifactPurgeReceipts",
                column: "PurgedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactPurgeReceipts_RequestId",
                schema: "Foundation",
                table: "ArtifactPurgeReceipts",
                column: "RequestId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArtifactPurgeReceipts",
                schema: "Foundation");
        }
    }
}
