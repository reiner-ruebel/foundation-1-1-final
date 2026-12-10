using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationPasswordChangeRequirement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PasswordChangeRequired",
                schema: "Foundation",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordPolicyConfirmedAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalAccessTokenVersion",
                schema: "Foundation",
                table: "Users",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_PasswordChangeRequired",
                schema: "Foundation",
                table: "Users",
                column: "PasswordChangeRequired");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_PasswordChangeRequired",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordChangeRequired",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordPolicyConfirmedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "NormalAccessTokenVersion",
                schema: "Foundation",
                table: "Users");
        }
    }
}
