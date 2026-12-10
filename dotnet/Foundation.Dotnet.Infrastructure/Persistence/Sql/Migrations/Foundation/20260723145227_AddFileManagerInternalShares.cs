using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFileManagerInternalShares : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FileManagerShareGrants",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRootKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SourceSegmentsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 256, nullable: false),
                    SourceKind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    GrantorSubjectKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    GranteeSubjectKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    SubmittedReference = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ReceiptConsentGranted = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileManagerShareGrants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FileManagerShareEvents",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ActorSubjectKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileManagerShareEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FileManagerShareEvents_FileManagerShareGrants_GrantId",
                        column: x => x.GrantId,
                        principalSchema: "Foundation",
                        principalTable: "FileManagerShareGrants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileManagerShareEvents_GrantId_OccurredAtUtc",
                schema: "Foundation",
                table: "FileManagerShareEvents",
                columns: new[] { "GrantId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FileManagerShareEvents_OccurredAtUtc",
                schema: "Foundation",
                table: "FileManagerShareEvents",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_FileManagerShareGrants_GranteeSubjectKey_State_ExpiresAtUtc",
                schema: "Foundation",
                table: "FileManagerShareGrants",
                columns: new[] { "GranteeSubjectKey", "State", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FileManagerShareGrants_GrantorSubjectKey_SourceRootKey",
                schema: "Foundation",
                table: "FileManagerShareGrants",
                columns: new[] { "GrantorSubjectKey", "SourceRootKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FileManagerShareEvents",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "FileManagerShareGrants",
                schema: "Foundation");
        }
    }
}
