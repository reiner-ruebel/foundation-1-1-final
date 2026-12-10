using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationUserTwoFactorPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TwoFactorEnrollmentCompletedAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TwoFactorRequired",
                schema: "Foundation",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "TwoFactorRequiredAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_TwoFactorRequired",
                schema: "Foundation",
                table: "Users",
                column: "TwoFactorRequired");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_TwoFactorRequired",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoFactorEnrollmentCompletedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoFactorRequired",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoFactorRequiredAtUtc",
                schema: "Foundation",
                table: "Users");
        }
    }
}
