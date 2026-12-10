using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationArtifacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Foundation");

            migrationBuilder.CreateTable(
                name: "Artifacts",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArtifactType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StorageKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    Group = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    TagsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MimeType = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    FileExtension = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    StoragePath = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ExternalUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ContentLength = table.Column<long>(type: "bigint", nullable: true),
                    ContentHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RunId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    JobId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ParentArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RequestId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Producer = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ProducerVersion = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    MetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RetentionCategory = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedByUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreatedByCompanyId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedByCompanyName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    AvailableAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Artifacts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ArtifactContents",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContentText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ContentBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArtifactContents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArtifactContents_Artifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalSchema: "Foundation",
                        principalTable: "Artifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArtifactContents_ArtifactId",
                schema: "Foundation",
                table: "ArtifactContents",
                column: "ArtifactId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_ArtifactType",
                schema: "Foundation",
                table: "Artifacts",
                column: "ArtifactType");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_CorrelationId",
                schema: "Foundation",
                table: "Artifacts",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_CreatedAtUtc",
                schema: "Foundation",
                table: "Artifacts",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_Group",
                schema: "Foundation",
                table: "Artifacts",
                column: "Group");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_JobId",
                schema: "Foundation",
                table: "Artifacts",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_Producer",
                schema: "Foundation",
                table: "Artifacts",
                column: "Producer");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_RunId",
                schema: "Foundation",
                table: "Artifacts",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_Status",
                schema: "Foundation",
                table: "Artifacts",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_StorageKind",
                schema: "Foundation",
                table: "Artifacts",
                column: "StorageKind");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_TraceId",
                schema: "Foundation",
                table: "Artifacts",
                column: "TraceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArtifactContents",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "Artifacts",
                schema: "Foundation");
        }
    }
}
