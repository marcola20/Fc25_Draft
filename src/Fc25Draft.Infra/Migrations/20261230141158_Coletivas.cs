using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class Coletivas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ColetivaConfig",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    Moral = table.Column<int>(type: "integer", nullable: false),
                    HorasParaResponder = table.Column<int>(type: "integer", nullable: false),
                    Desde = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColetivaConfig", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ColetivaPerguntas",
                columns: table => new
                {
                    PerguntaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Respostas = table.Column<string[]>(type: "text[]", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColetivaPerguntas", x => x.PerguntaId);
                });

            migrationBuilder.CreateTable(
                name: "Coletivas",
                columns: table => new
                {
                    ColetivaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartidaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TimeId = table.Column<Guid>(type: "uuid", nullable: false),
                    GolsPro = table.Column<int>(type: "integer", nullable: false),
                    GolsContra = table.Column<int>(type: "integer", nullable: false),
                    TecnicoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    FechaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RespondidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    TreinadorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Moral = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Coletivas", x => x.ColetivaId);
                    table.ForeignKey(
                        name: "FK_Coletivas_LigaPartidas_PartidaId",
                        column: x => x.PartidaId,
                        principalTable: "LigaPartidas",
                        principalColumn: "PartidaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Coletivas_Teams_TimeId",
                        column: x => x.TimeId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Coletivas_Treinadores_TecnicoId",
                        column: x => x.TecnicoId,
                        principalTable: "Treinadores",
                        principalColumn: "TreinadorId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Coletivas_Treinadores_TreinadorId",
                        column: x => x.TreinadorId,
                        principalTable: "Treinadores",
                        principalColumn: "TreinadorId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ColetivaItens",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ColetivaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    PerguntaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Pergunta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Opcoes = table.Column<string[]>(type: "text[]", nullable: false),
                    Resposta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Propria = table.Column<bool>(type: "boolean", nullable: false),
                    Oculta = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColetivaItens", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_ColetivaItens_ColetivaPerguntas_PerguntaId",
                        column: x => x.PerguntaId,
                        principalTable: "ColetivaPerguntas",
                        principalColumn: "PerguntaId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ColetivaItens_Coletivas_ColetivaId",
                        column: x => x.ColetivaId,
                        principalTable: "Coletivas",
                        principalColumn: "ColetivaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ColetivaFrases",
                columns: table => new
                {
                    RodadaId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    Votos = table.Column<int>(type: "integer", nullable: false),
                    ApuradaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColetivaFrases", x => x.RodadaId);
                    table.ForeignKey(
                        name: "FK_ColetivaFrases_ColetivaItens_ItemId",
                        column: x => x.ItemId,
                        principalTable: "ColetivaItens",
                        principalColumn: "ItemId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ColetivaFrases_LigaRodadas_RodadaId",
                        column: x => x.RodadaId,
                        principalTable: "LigaRodadas",
                        principalColumn: "RodadaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ColetivaVotos",
                columns: table => new
                {
                    RodadaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TreinadorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Em = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColetivaVotos", x => new { x.RodadaId, x.TreinadorId });
                    table.ForeignKey(
                        name: "FK_ColetivaVotos_ColetivaItens_ItemId",
                        column: x => x.ItemId,
                        principalTable: "ColetivaItens",
                        principalColumn: "ItemId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ColetivaVotos_LigaRodadas_RodadaId",
                        column: x => x.RodadaId,
                        principalTable: "LigaRodadas",
                        principalColumn: "RodadaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ColetivaVotos_Treinadores_TreinadorId",
                        column: x => x.TreinadorId,
                        principalTable: "Treinadores",
                        principalColumn: "TreinadorId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ColetivaFrases_ItemId",
                table: "ColetivaFrases",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ColetivaItens_ColetivaId",
                table: "ColetivaItens",
                column: "ColetivaId");

            migrationBuilder.CreateIndex(
                name: "IX_ColetivaItens_PerguntaId",
                table: "ColetivaItens",
                column: "PerguntaId");

            migrationBuilder.CreateIndex(
                name: "IX_Coletivas_PartidaId_TimeId",
                table: "Coletivas",
                columns: new[] { "PartidaId", "TimeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Coletivas_TecnicoId",
                table: "Coletivas",
                column: "TecnicoId");

            migrationBuilder.CreateIndex(
                name: "IX_Coletivas_TimeId",
                table: "Coletivas",
                column: "TimeId");

            migrationBuilder.CreateIndex(
                name: "IX_Coletivas_TreinadorId",
                table: "Coletivas",
                column: "TreinadorId");

            migrationBuilder.CreateIndex(
                name: "IX_ColetivaVotos_ItemId",
                table: "ColetivaVotos",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ColetivaVotos_TreinadorId",
                table: "ColetivaVotos",
                column: "TreinadorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ColetivaConfig");

            migrationBuilder.DropTable(
                name: "ColetivaFrases");

            migrationBuilder.DropTable(
                name: "ColetivaVotos");

            migrationBuilder.DropTable(
                name: "ColetivaItens");

            migrationBuilder.DropTable(
                name: "ColetivaPerguntas");

            migrationBuilder.DropTable(
                name: "Coletivas");
        }
    }
}
