using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationCacheEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Foundation");

            migrationBuilder.CreateTable(
                name: "CacheEntries",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Region = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CacheKey = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    KeyHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Version = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ValueType = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Serializer = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ContentBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    ContentLength = table.Column<long>(type: "bigint", nullable: false),
                    ContentHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    LastAccessedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    SlidingExpirationSeconds = table.Column<int>(type: "int", nullable: true),
                    AccessCount = table.Column<long>(type: "bigint", nullable: false),
                    HitCount = table.Column<long>(type: "bigint", nullable: false),
                    TagsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    InvalidatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    InvalidationReason = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CacheEntries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CacheEntries_ExpiresAtUtc",
                schema: "Foundation",
                table: "CacheEntries",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_CacheEntries_Scope_Region_KeyHash_Version",
                schema: "Foundation",
                table: "CacheEntries",
                columns: new[] { "Scope", "Region", "KeyHash", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CacheEntries_Scope_Region_Status",
                schema: "Foundation",
                table: "CacheEntries",
                columns: new[] { "Scope", "Region", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CacheEntries_Scope_Region_Version",
                schema: "Foundation",
                table: "CacheEntries",
                columns: new[] { "Scope", "Region", "Version" });

            migrationBuilder.CreateIndex(
                name: "IX_CacheEntries_Status",
                schema: "Foundation",
                table: "CacheEntries",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CacheEntries",
                schema: "Foundation");
        }
    }
}
