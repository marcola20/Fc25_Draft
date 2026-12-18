using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaSobeDesce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcademiaCessoes",
                columns: table => new
                {
                    CessaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    TimeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    InicioEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    FimEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    MotivoFim = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaCessoes", x => x.CessaoId);
                    table.ForeignKey(
                        name: "FK_AcademiaCessoes_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaCessoes_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaCessoes_Teams_TimeId",
                        column: x => x.TimeId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaCessoes_AcademiaId_FimEm",
                table: "AcademiaCessoes",
                columns: new[] { "AcademiaId", "FimEm" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaCessoes_PlayerId",
                table: "AcademiaCessoes",
                column: "PlayerId",
                unique: true,
                filter: "\"FimEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaCessoes_TimeId_FimEm",
                table: "AcademiaCessoes",
                columns: new[] { "TimeId", "FimEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaCessoes");
        }
    }
}
