using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261116090000_AddFoundationEmailChangeProof")]
public partial class AddFoundationEmailChangeProof : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "PendingImportProfileEditedAtUtc", schema: "Foundation", table: "Users",
            type: "datetime2(7)", nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "EmailChangePendingAtUtc", schema: "Foundation", table: "Users",
            type: "datetime2(7)", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EmailChangePendingAtUtc", schema: "Foundation", table: "Users");
        migrationBuilder.DropColumn(
            name: "PendingImportProfileEditedAtUtc", schema: "Foundation", table: "Users");
    }
}
