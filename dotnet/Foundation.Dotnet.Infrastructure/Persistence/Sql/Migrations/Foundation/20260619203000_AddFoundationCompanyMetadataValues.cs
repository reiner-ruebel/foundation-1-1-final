using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationCompanyMetadataValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompanyMetadataValues",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ValueJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ValueType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyMetadataValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompanyMetadataValues_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Foundation",
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyMetadataValues_AppId_Key",
                schema: "Foundation",
                table: "CompanyMetadataValues",
                columns: new[] { "AppId", "Key" });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyMetadataValues_CompanyId",
                schema: "Foundation",
                table: "CompanyMetadataValues",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyMetadataValues_UpdatedAtUtc",
                schema: "Foundation",
                table: "CompanyMetadataValues",
                column: "UpdatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_CompanyMetadataValues_Company_App_Key",
                schema: "Foundation",
                table: "CompanyMetadataValues",
                columns: new[] { "CompanyId", "AppId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompanyMetadataValues",
                schema: "Foundation");
        }
    }
}
