using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationDurableOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayloadIntentHash",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BackgroundJobCheckpoints",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackgroundJobId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Ordinal = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ProgressPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    ProgressCurrent = table.Column<long>(type: "bigint", nullable: true),
                    ProgressTotal = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackgroundJobCheckpoints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BackgroundJobCheckpoints_BackgroundJobs_BackgroundJobId",
                        column: x => x.BackgroundJobId,
                        principalSchema: "Foundation",
                        principalTable: "BackgroundJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BackgroundJobTerminalEffects",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackgroundJobId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EffectKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ResultReference = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    CommittedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackgroundJobTerminalEffects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BackgroundJobTerminalEffects_BackgroundJobs_BackgroundJobId",
                        column: x => x.BackgroundJobId,
                        principalSchema: "Foundation",
                        principalTable: "BackgroundJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobs_JobType_QueueName_IdempotencyKey",
                schema: "Foundation",
                table: "BackgroundJobs",
                columns: new[] { "JobType", "QueueName", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobCheckpoints_BackgroundJobId_Key",
                schema: "Foundation",
                table: "BackgroundJobCheckpoints",
                columns: new[] { "BackgroundJobId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobCheckpoints_BackgroundJobId_Ordinal",
                schema: "Foundation",
                table: "BackgroundJobCheckpoints",
                columns: new[] { "BackgroundJobId", "Ordinal" });

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobTerminalEffects_BackgroundJobId_EffectName",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                columns: new[] { "BackgroundJobId", "EffectName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BackgroundJobTerminalEffects_EffectKey",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                column: "EffectKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BackgroundJobCheckpoints",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "BackgroundJobTerminalEffects",
                schema: "Foundation");

            migrationBuilder.DropIndex(
                name: "IX_BackgroundJobs_JobType_QueueName_IdempotencyKey",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.DropColumn(
                name: "PayloadIntentHash",
                schema: "Foundation",
                table: "BackgroundJobs");
        }
    }
}
