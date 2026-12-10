using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class ArtifactReusableReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArtifactConsumerReferences",
                schema: "Foundation",
                columns: table => new
                {
                    ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConsumerOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProducerOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProducerRunId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ProducerIntentSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    StorageKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StorageIdentity = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    ContentLength = table.Column<long>(type: "bigint", nullable: false),
                    ContentSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ConsumerIntentSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    InitialLeaseAttempt = table.Column<int>(type: "int", nullable: false),
                    AcquiredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ReleasedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArtifactConsumerReferences", x => new { x.ArtifactId, x.ConsumerOperationId });
                });

            migrationBuilder.CreateTable(
                name: "ArtifactProducerProvenance",
                schema: "Foundation",
                columns: table => new
                {
                    ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProducerOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProducerRunId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ProducerIntentSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    StorageKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StorageIdentity = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    ContentLength = table.Column<long>(type: "bigint", nullable: false),
                    ContentSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArtifactProducerProvenance", x => x.ArtifactId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactConsumerReferences_ArtifactId_ReleasedAtUtc",
                schema: "Foundation",
                table: "ArtifactConsumerReferences",
                columns: new[] { "ArtifactId", "ReleasedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactConsumerReferences_ConsumerOperationId_ReleasedAtUtc",
                schema: "Foundation",
                table: "ArtifactConsumerReferences",
                columns: new[] { "ConsumerOperationId", "ReleasedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactProducerProvenance_ProducerOperationId",
                schema: "Foundation",
                table: "ArtifactProducerProvenance",
                column: "ProducerOperationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArtifactConsumerReferences",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "ArtifactProducerProvenance",
                schema: "Foundation");
        }
    }
}
