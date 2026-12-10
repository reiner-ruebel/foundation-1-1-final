using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationUserInvitationActivation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ActivationExpiresAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActivationRevokedAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitationAcceptedAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvitationDeliveryMessageId",
                schema: "Foundation",
                table: "Users",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitationSentAtUtc",
                schema: "Foundation",
                table: "Users",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_ActivationExpiresAtUtc",
                schema: "Foundation",
                table: "Users",
                column: "ActivationExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Users_ActivationRevokedAtUtc",
                schema: "Foundation",
                table: "Users",
                column: "ActivationRevokedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Users_InvitationAcceptedAtUtc",
                schema: "Foundation",
                table: "Users",
                column: "InvitationAcceptedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_ActivationExpiresAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_ActivationRevokedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_InvitationAcceptedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ActivationExpiresAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ActivationRevokedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InvitationAcceptedAtUtc",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InvitationDeliveryMessageId",
                schema: "Foundation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InvitationSentAtUtc",
                schema: "Foundation",
                table: "Users");
        }
    }
}
