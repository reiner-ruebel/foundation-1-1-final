using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationUiPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UiPreferences",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ValueJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UiPreferences", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UiPreferences_Scope_Key",
                schema: "Foundation",
                table: "UiPreferences",
                columns: new[] { "Scope", "Key" });

            migrationBuilder.CreateIndex(
                name: "IX_UiPreferences_UpdatedAtUtc",
                schema: "Foundation",
                table: "UiPreferences",
                column: "UpdatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_UiPreferences_User_Scope_Key",
                schema: "Foundation",
                table: "UiPreferences",
                columns: new[] { "UserId", "Scope", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UiPreferences",
                schema: "Foundation");
        }
    }
}
