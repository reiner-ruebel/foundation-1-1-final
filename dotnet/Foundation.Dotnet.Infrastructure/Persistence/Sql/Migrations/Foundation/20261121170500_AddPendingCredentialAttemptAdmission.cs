using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261121170500_AddPendingCredentialAttemptAdmission")]
public partial class AddPendingCredentialAttemptAdmission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "PendingCredentialAttemptCount", schema: "Foundation", table: "Users",
            type: "int", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<Guid>(
            name: "PendingCredentialAttemptRunId", schema: "Foundation", table: "Users",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "PendingCredentialAttemptLeaseToken", schema: "Foundation", table: "Users",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "PendingCredentialAttemptLeaseExpiresAtUtc", schema: "Foundation", table: "Users",
            type: "datetime2(7)", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PendingCredentialAttemptCount", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialAttemptRunId", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialAttemptLeaseToken", "Foundation", "Users");
        migrationBuilder.DropColumn("PendingCredentialAttemptLeaseExpiresAtUtc", "Foundation", "Users");
    }
}
