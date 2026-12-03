using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiasFase3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RevendaDeId",
                table: "AcademiaConcessoes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Observacao",
                table: "AcademiaCobrancas",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "QuitadaEm",
                table: "AcademiaCobrancas",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorPerdoado",
                table: "AcademiaCobrancas",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorQuitado",
                table: "AcademiaCobrancas",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "AcademiaIndicacoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DecididaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    AcademiaDestinoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Resposta = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaIndicacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaIndicacoes_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaIndicacoes_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaIndicacoes_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPremiacoes",
                columns: table => new
                {
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    LigaId = table.Column<Guid>(type: "uuid", nullable: false),
                    CampeaTimeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CampeaAcademiaId = table.Column<Guid>(type: "uuid", nullable: true),
                    ViceTimeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ViceAcademiaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Premio = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PagaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Resumo = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPremiacoes", x => x.Temporada);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaScoutRelatorios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Exato = table.Column<bool>(type: "boolean", nullable: false),
                    Potencial = table.Column<int>(type: "integer", nullable: false),
                    Faixa = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaScoutRelatorios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaScoutRelatorios_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaScoutRelatorios_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaScoutRelatorios_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaIndicacoes_AcademiaId_Status",
                table: "AcademiaIndicacoes",
                columns: new[] { "AcademiaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaIndicacoes_PlayerId",
                table: "AcademiaIndicacoes",
                column: "PlayerId",
                unique: true,
                filter: "\"Status\" = 'PENDENTE'");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaIndicacoes_TeamId",
                table: "AcademiaIndicacoes",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaScoutRelatorios_AcademiaId_Temporada",
                table: "AcademiaScoutRelatorios",
                columns: new[] { "AcademiaId", "Temporada" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaScoutRelatorios_PlayerId",
                table: "AcademiaScoutRelatorios",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaScoutRelatorios_TeamId_PlayerId",
                table: "AcademiaScoutRelatorios",
                columns: new[] { "TeamId", "PlayerId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaIndicacoes");

            migrationBuilder.DropTable(
                name: "AcademiaPremiacoes");

            migrationBuilder.DropTable(
                name: "AcademiaScoutRelatorios");

            migrationBuilder.DropColumn(
                name: "RevendaDeId",
                table: "AcademiaConcessoes");

            migrationBuilder.DropColumn(
                name: "Observacao",
                table: "AcademiaCobrancas");

            migrationBuilder.DropColumn(
                name: "QuitadaEm",
                table: "AcademiaCobrancas");

            migrationBuilder.DropColumn(
                name: "ValorPerdoado",
                table: "AcademiaCobrancas");

            migrationBuilder.DropColumn(
                name: "ValorQuitado",
                table: "AcademiaCobrancas");
        }
    }
}
