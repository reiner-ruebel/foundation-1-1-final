using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFencedBackgroundJobLeasesAndRecoverableEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "CommittedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                newName: "UpdatedAtUtc");

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                type: "datetime2(7)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseToken",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "ReservedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                type: "datetime2(7)",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "State",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Reserved");

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseToken",
                schema: "Foundation",
                table: "BackgroundJobs",
                type: "uniqueidentifier",
                nullable: true);

            // Existing records were created by the pre-fix one-step marker.
            // A non-empty reference is already a completed durable result;
            // an empty marker must become recoverable rather than stranding a
            // future retry behind an irreversible no-result row.
            migrationBuilder.Sql("""
                UPDATE [Foundation].[BackgroundJobTerminalEffects]
                SET [State] = CASE
                        WHEN [ResultReference] IS NULL OR LTRIM(RTRIM([ResultReference])) = '' THEN 'Reserved'
                        ELSE 'Completed'
                    END,
                    [ReservedAtUtc] = [UpdatedAtUtc],
                    [CompletedAtUtc] = CASE
                        WHEN [ResultReference] IS NULL OR LTRIM(RTRIM([ResultReference])) = '' THEN NULL
                        ELSE [UpdatedAtUtc]
                    END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects");

            migrationBuilder.DropColumn(
                name: "LeaseToken",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects");

            migrationBuilder.DropColumn(
                name: "ReservedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects");

            migrationBuilder.DropColumn(
                name: "State",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects");

            migrationBuilder.DropColumn(
                name: "LeaseToken",
                schema: "Foundation",
                table: "BackgroundJobs");

            migrationBuilder.RenameColumn(
                name: "UpdatedAtUtc",
                schema: "Foundation",
                table: "BackgroundJobTerminalEffects",
                newName: "CommittedAtUtc");
        }
    }
}
