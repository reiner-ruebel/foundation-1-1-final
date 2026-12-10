using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261121164000_AddPendingCredentialClaimReservation")]
public partial class AddPendingCredentialClaimReservation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "PendingCredentialClaimRunId", schema: "Foundation", table: "Users",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<long>(
            name: "PendingCredentialClaimOtpStep", schema: "Foundation", table: "Users",
            type: "bigint", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "PendingCredentialClaimTokenHash", schema: "Foundation", table: "Users",
            type: "varchar(64)", unicode: false, maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "PendingCredentialClaimExpiresAtUtc", schema: "Foundation", table: "Users",
            type: "datetime2(7)", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PendingCredentialClaimRunId", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialClaimOtpStep", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialClaimTokenHash", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialClaimExpiresAtUtc", "Foundation", "Users");
    }
}
