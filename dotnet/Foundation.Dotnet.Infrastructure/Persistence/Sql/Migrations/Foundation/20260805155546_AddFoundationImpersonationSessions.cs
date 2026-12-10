using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Migrations.Foundation
{
    /// <inheritdoc />
    public partial class AddFoundationImpersonationSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "RefreshTokens",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ImpersonationSessions",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    AbsoluteExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    StartReason = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EndReason = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImpersonationSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImpersonationSessions_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "Foundation",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImpersonationSessions_Users_EffectiveUserId",
                        column: x => x.EffectiveUserId,
                        principalSchema: "Foundation",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImpersonationTransitions",
                schema: "Foundation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BoundSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ImpersonationSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImpersonationTransitions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_ImpersonationSessionId",
                schema: "Foundation",
                table: "RefreshTokens",
                column: "ImpersonationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationSessions_AbsoluteExpiresAtUtc",
                schema: "Foundation",
                table: "ImpersonationSessions",
                column: "AbsoluteExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationSessions_ActorUserId",
                schema: "Foundation",
                table: "ImpersonationSessions",
                column: "ActorUserId",
                unique: true,
                filter: "[EndedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationSessions_EffectiveSessionId",
                schema: "Foundation",
                table: "ImpersonationSessions",
                column: "EffectiveSessionId",
                unique: true,
                filter: "[EffectiveSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationSessions_EffectiveUserId",
                schema: "Foundation",
                table: "ImpersonationSessions",
                column: "EffectiveUserId",
                unique: true,
                filter: "[EndedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationTransitions_BoundSessionId_Kind_ExpiresAtUtc",
                schema: "Foundation",
                table: "ImpersonationTransitions",
                columns: new[] { "BoundSessionId", "Kind", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationTransitions_ImpersonationSessionId",
                schema: "Foundation",
                table: "ImpersonationTransitions",
                column: "ImpersonationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_ImpersonationTransitions_TokenHash",
                schema: "Foundation",
                table: "ImpersonationTransitions",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImpersonationSessions",
                schema: "Foundation");

            migrationBuilder.DropTable(
                name: "ImpersonationTransitions",
                schema: "Foundation");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_ImpersonationSessionId",
                schema: "Foundation",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "ImpersonationSessionId",
                schema: "Foundation",
                table: "RefreshTokens");
        }
    }
}
