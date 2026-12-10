using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation;

public partial class AddFoundationClientGrantPurpose : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Purpose", schema: "Foundation", table: "RefreshTokens",
            type: "nvarchar(32)", maxLength: 32, nullable: false, defaultValue: "interactive");
        migrationBuilder.AddColumn<Guid>(name: "ClientCompanyId", schema: "Foundation", table: "RefreshTokens",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "GrantRootId", schema: "Foundation", table: "RefreshTokens",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "GrantRevokedAtUtc", schema: "Foundation", table: "RefreshTokens",
            type: "datetime2(7)", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Auth writers must be drained before schema/binary rollback. Otherwise an
        // old purpose-unaware refresh endpoint could convert a client credential.
        migrationBuilder.Sql("""
            UPDATE token
            SET [RevokedAtUtc] = COALESCE(token.[RevokedAtUtc], SYSUTCDATETIME()),
                [ReasonRevoked] = N'ClientGrantSchemaRollback'
            FROM [Foundation].[RefreshTokens] AS token
            LEFT JOIN [Foundation].[RefreshTokens] AS grantRoot
              ON grantRoot.[Id] = COALESCE(token.[GrantRootId], token.[Id])
            WHERE token.[Purpose] = N'client' OR grantRoot.[GrantRevokedAtUtc] IS NOT NULL;
            """);
        migrationBuilder.DropColumn(name: "GrantRevokedAtUtc", schema: "Foundation", table: "RefreshTokens");
        migrationBuilder.DropColumn(name: "GrantRootId", schema: "Foundation", table: "RefreshTokens");
        migrationBuilder.DropColumn(name: "ClientCompanyId", schema: "Foundation", table: "RefreshTokens");
        migrationBuilder.DropColumn(name: "Purpose", schema: "Foundation", table: "RefreshTokens");
    }
}
