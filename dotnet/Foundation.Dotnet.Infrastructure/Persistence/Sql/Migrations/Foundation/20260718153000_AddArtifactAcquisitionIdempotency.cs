using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

[DbContext(typeof(FoundationDbContext))]
[Migration("20260718153000_AddArtifactAcquisitionIdempotency")]
public partial class AddArtifactAcquisitionIdempotency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AcquisitionKeyHash",
            schema: "Foundation",
            table: "Artifacts",
            type: "varchar(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Artifacts_JobId_RunId_AcquisitionKeyHash",
            schema: "Foundation",
            table: "Artifacts",
            columns: new[] { "JobId", "RunId", "AcquisitionKeyHash" },
            unique: true,
            filter: "[AcquisitionKeyHash] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Artifacts_JobId_RunId_AcquisitionKeyHash",
            schema: "Foundation",
            table: "Artifacts");

        migrationBuilder.DropColumn(
            name: "AcquisitionKeyHash",
            schema: "Foundation",
            table: "Artifacts");
    }
}
