using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationSettingValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SettingValues",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ValueJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ValueType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettingValues", x => x.Id);
                    table.CheckConstraint("CK_SettingValues_Global_UserId_Null", "[Scope] <> 'Global' OR [UserId] IS NULL");
                    table.CheckConstraint("CK_SettingValues_User_UserId_NotNull", "[Scope] <> 'User' OR [UserId] IS NOT NULL");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SettingValues_AppId_Scope",
                schema: "Foundation",
                table: "SettingValues",
                columns: new[] { "AppId", "Scope" });

            migrationBuilder.CreateIndex(
                name: "IX_SettingValues_UpdatedAtUtc",
                schema: "Foundation",
                table: "SettingValues",
                column: "UpdatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SettingValues_UserId",
                schema: "Foundation",
                table: "SettingValues",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_SettingValues_Global",
                schema: "Foundation",
                table: "SettingValues",
                columns: new[] { "AppId", "Key", "Scope" },
                unique: true,
                filter: "[Scope] = 'Global'");

            migrationBuilder.CreateIndex(
                name: "UX_SettingValues_User",
                schema: "Foundation",
                table: "SettingValues",
                columns: new[] { "AppId", "Key", "Scope", "UserId" },
                unique: true,
                filter: "[Scope] = 'User' AND [UserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SettingValues",
                schema: "Foundation");
        }
    }
}
