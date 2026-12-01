using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class LigaDeBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EhBase",
                table: "Teams",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Formacao",
                table: "LigaTimes",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LigaBaseJogadores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LigaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TimeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Papel = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Titular = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LigaBaseJogadores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LigaBaseJogadores_Ligas_LigaId",
                        column: x => x.LigaId,
                        principalTable: "Ligas",
                        principalColumn: "LigaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LigaBaseJogadores_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LigaBaseJogadores_Teams_TimeId",
                        column: x => x.TimeId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LigaBaseJogadores_LigaId_PlayerId",
                table: "LigaBaseJogadores",
                columns: new[] { "LigaId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LigaBaseJogadores_LigaId_TimeId",
                table: "LigaBaseJogadores",
                columns: new[] { "LigaId", "TimeId" });

            migrationBuilder.CreateIndex(
                name: "IX_LigaBaseJogadores_PlayerId",
                table: "LigaBaseJogadores",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_LigaBaseJogadores_TimeId",
                table: "LigaBaseJogadores",
                column: "TimeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LigaBaseJogadores");

            migrationBuilder.DropColumn(
                name: "EhBase",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "Formacao",
                table: "LigaTimes");
        }
    }
}
