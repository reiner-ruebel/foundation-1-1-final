using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationCompanyHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentCompanyId",
                schema: "Foundation",
                table: "Companies",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Companies_ParentCompanyId",
                schema: "Foundation",
                table: "Companies",
                column: "ParentCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Companies_ParentCompanyId_IsDeleted_IsActive",
                schema: "Foundation",
                table: "Companies",
                columns: new[] { "ParentCompanyId", "IsDeleted", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_Companies_ParentCompanyId_Name",
                schema: "Foundation",
                table: "Companies",
                columns: new[] { "ParentCompanyId", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_Companies_Companies_ParentCompanyId",
                schema: "Foundation",
                table: "Companies",
                column: "ParentCompanyId",
                principalSchema: "Foundation",
                principalTable: "Companies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Companies_Companies_ParentCompanyId",
                schema: "Foundation",
                table: "Companies");

            migrationBuilder.DropIndex(
                name: "IX_Companies_ParentCompanyId",
                schema: "Foundation",
                table: "Companies");

            migrationBuilder.DropIndex(
                name: "IX_Companies_ParentCompanyId_IsDeleted_IsActive",
                schema: "Foundation",
                table: "Companies");

            migrationBuilder.DropIndex(
                name: "IX_Companies_ParentCompanyId_Name",
                schema: "Foundation",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "ParentCompanyId",
                schema: "Foundation",
                table: "Companies");
        }
    }
}
