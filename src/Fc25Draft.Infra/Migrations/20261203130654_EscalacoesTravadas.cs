using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class EscalacoesTravadas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EscalacoesTravadas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RodadaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartidaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TimeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Retrato = table.Column<string>(type: "text", nullable: true),
                    TravadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EscalacoesTravadas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EscalacoesTravadas_LigaPartidas_PartidaId",
                        column: x => x.PartidaId,
                        principalTable: "LigaPartidas",
                        principalColumn: "PartidaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EscalacoesTravadas_LigaRodadas_RodadaId",
                        column: x => x.RodadaId,
                        principalTable: "LigaRodadas",
                        principalColumn: "RodadaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EscalacoesTravadas_Teams_TimeId",
                        column: x => x.TimeId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EscalacoesTravadas_PartidaId_TimeId",
                table: "EscalacoesTravadas",
                columns: new[] { "PartidaId", "TimeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EscalacoesTravadas_RodadaId",
                table: "EscalacoesTravadas",
                column: "RodadaId");

            migrationBuilder.CreateIndex(
                name: "IX_EscalacoesTravadas_TimeId",
                table: "EscalacoesTravadas",
                column: "TimeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EscalacoesTravadas");
        }
    }
}
