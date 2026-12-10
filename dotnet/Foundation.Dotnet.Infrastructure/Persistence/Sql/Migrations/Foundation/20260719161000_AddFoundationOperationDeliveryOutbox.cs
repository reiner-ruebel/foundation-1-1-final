using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationOperationDeliveryOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryPreference",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.CreateTable(
                name: "OperationDeliveryOutbox",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackgroundJobId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProducerKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EffectName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EffectKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Preference = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    RecipientAddress = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    RecipientReference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TemplateKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TemplateVersion = table.Column<int>(type: "int", nullable: true),
                    TemplateDataJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ActionReference = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    MaxAttempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    LeaseOwner = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseUntilUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    LastFailureCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationDeliveryOutbox", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OperationDeliveryOutbox_BackgroundJobs_BackgroundJobId",
                        column: x => x.BackgroundJobId,
                        principalSchema: "Foundation",
                        principalTable: "BackgroundJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperationDeliveryOutbox_BackgroundJobId",
                schema: "Foundation",
                table: "OperationDeliveryOutbox",
                column: "BackgroundJobId");

            migrationBuilder.CreateIndex(
                name: "IX_OperationDeliveryOutbox_EffectKey",
                schema: "Foundation",
                table: "OperationDeliveryOutbox",
                column: "EffectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OperationDeliveryOutbox_State_NextAttemptAtUtc",
                schema: "Foundation",
                table: "OperationDeliveryOutbox",
                columns: new[] { "State", "NextAttemptAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperationDeliveryOutbox",
                schema: "Foundation");

            migrationBuilder.DropColumn(
                name: "DeliveryPreference",
                schema: "Foundation",
                table: "BackgroundJobs");
        }
    }
}
