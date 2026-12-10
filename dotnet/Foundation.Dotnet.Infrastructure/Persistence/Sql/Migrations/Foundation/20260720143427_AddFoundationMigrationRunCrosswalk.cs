using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationMigrationRunCrosswalk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MigrationRuns",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntentKeyHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    IntentFingerprint = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ContractFingerprint = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    MappingFingerprint = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ActivatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CancellationRecordedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    TerminalAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MigrationCrosswalks",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MigrationRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntityKind = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    OpaqueReference = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CounterpartReference = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    IntentFingerprint = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationCrosswalks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MigrationCrosswalks_MigrationRuns_MigrationRunId",
                        column: x => x.MigrationRunId,
                        principalSchema: "Foundation",
                        principalTable: "MigrationRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MigrationCrosswalks_MigrationRunId",
                schema: "Foundation",
                table: "MigrationCrosswalks",
                column: "MigrationRunId");

            migrationBuilder.CreateIndex(
                name: "IX_MigrationCrosswalks_MigrationRunId_EntityKind_OpaqueReference",
                schema: "Foundation",
                table: "MigrationCrosswalks",
                columns: new[] { "MigrationRunId", "EntityKind", "OpaqueReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MigrationRuns_IntentKeyHash",
                schema: "Foundation",
                table: "MigrationRuns",
                column: "IntentKeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MigrationRuns_State_CreatedAtUtc",
                schema: "Foundation",
                table: "MigrationRuns",
                columns: new[] { "State", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MigrationCrosswalks",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "MigrationRuns",
                schema: "Foundation");
        }
    }
}
