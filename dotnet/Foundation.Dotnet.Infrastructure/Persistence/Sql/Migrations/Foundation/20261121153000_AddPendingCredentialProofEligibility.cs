using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261121153000_AddPendingCredentialProofEligibility")]
public partial class AddPendingCredentialProofEligibility : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PendingCredentialProofEligible", schema: "Foundation", table: "Users",
            type: "bit", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PendingCredentialProofEligible", schema: "Foundation", table: "Users");
    }
}
