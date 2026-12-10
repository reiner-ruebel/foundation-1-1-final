using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddMigrationRunOperationAssociation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MigrationRunOperationAssociations",
                schema: "Foundation",
                columns: table => new
                {
                    MigrationRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackgroundJobId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MigrationRunOperationAssociations", x => x.MigrationRunId);
                    table.ForeignKey(
                        name: "FK_MigrationRunOperationAssociations_BackgroundJobs_BackgroundJobId",
                        column: x => x.BackgroundJobId,
                        principalSchema: "Foundation",
                        principalTable: "BackgroundJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MigrationRunOperationAssociations_MigrationRuns_MigrationRunId",
                        column: x => x.MigrationRunId,
                        principalSchema: "Foundation",
                        principalTable: "MigrationRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MigrationRunOperationAssociations_BackgroundJobId",
                schema: "Foundation",
                table: "MigrationRunOperationAssociations",
                column: "BackgroundJobId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MigrationRunOperationAssociations",
                schema: "Foundation");
        }
    }
}
