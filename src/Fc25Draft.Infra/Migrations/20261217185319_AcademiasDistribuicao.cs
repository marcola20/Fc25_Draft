using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiasDistribuicao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcademiaDistribuicoes",
                columns: table => new
                {
                    DistribuicaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    MediaReferencia = table.Column<decimal>(type: "numeric(4,2)", nullable: false),
                    PesoDesempenho = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    LimiteDesempenho = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    JogosMinimos = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DadosEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    SorteadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    AplicadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaDistribuicoes", x => x.DistribuicaoId);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaDistribuicaoAtletas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DistribuicaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Potencial = table.Column<int>(type: "integer", nullable: false),
                    Jogos = table.Column<int>(type: "integer", nullable: false),
                    Media = table.Column<decimal>(type: "numeric(4,2)", nullable: true),
                    Ajuste = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    NivelFixo = table.Column<int>(type: "integer", nullable: true),
                    Excluido = table.Column<bool>(type: "boolean", nullable: false),
                    Nivel = table.Column<int>(type: "integer", nullable: true),
                    Ranking = table.Column<int>(type: "integer", nullable: true),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrdemSorteio = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaDistribuicaoAtletas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaDistribuicaoAtletas_AcademiaDistribuicoes_Distribui~",
                        column: x => x.DistribuicaoId,
                        principalTable: "AcademiaDistribuicoes",
                        principalColumn: "DistribuicaoId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaDistribuicaoAtletas_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AcademiaDistribuicaoAtletas_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaDistribuicaoCotas",
                columns: table => new
                {
                    DistribuicaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Categoria = table.Column<int>(type: "integer", nullable: false),
                    Nivel = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaDistribuicaoCotas", x => new { x.DistribuicaoId, x.Categoria, x.Nivel });
                    table.ForeignKey(
                        name: "FK_AcademiaDistribuicaoCotas_AcademiaDistribuicoes_Distribuica~",
                        column: x => x.DistribuicaoId,
                        principalTable: "AcademiaDistribuicoes",
                        principalColumn: "DistribuicaoId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaDistribuicaoAtletas_AcademiaId",
                table: "AcademiaDistribuicaoAtletas",
                column: "AcademiaId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaDistribuicaoAtletas_DistribuicaoId_PlayerId",
                table: "AcademiaDistribuicaoAtletas",
                columns: new[] { "DistribuicaoId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaDistribuicaoAtletas_PlayerId",
                table: "AcademiaDistribuicaoAtletas",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaDistribuicoes_Temporada",
                table: "AcademiaDistribuicoes",
                column: "Temporada",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaDistribuicaoAtletas");

            migrationBuilder.DropTable(
                name: "AcademiaDistribuicaoCotas");

            migrationBuilder.DropTable(
                name: "AcademiaDistribuicoes");
        }
    }
}
