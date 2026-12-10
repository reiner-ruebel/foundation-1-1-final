using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationAuthenticatedNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Notifications",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientSubjectKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ProducerKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TypeKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DestinationKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DestinationReference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DismissedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientSubjectKey_DismissedAtUtc_ExpiresAtUtc",
                schema: "Foundation",
                table: "Notifications",
                columns: new[] { "RecipientSubjectKey", "DismissedAtUtc", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientSubjectKey_ProducerKey_IdempotencyKey",
                schema: "Foundation",
                table: "Notifications",
                columns: new[] { "RecipientSubjectKey", "ProducerKey", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Notifications",
                schema: "Foundation");
        }
    }
}
