using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaNegocios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcademiaComprasFacilitadas",
                columns: table => new
                {
                    CompraId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    CompradorId = table.Column<Guid>(type: "uuid", nullable: false),
                    OutroSocioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    PedidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RespondidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ExecutadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ValorReferencia = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ValorPago = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Multa = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    TemporadaMetas = table.Column<int>(type: "integer", nullable: false),
                    PodeTreinar = table.Column<bool>(type: "boolean", nullable: false),
                    ConferidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Resultado = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaComprasFacilitadas", x => x.CompraId);
                    table.ForeignKey(
                        name: "FK_AcademiaComprasFacilitadas_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaComprasFacilitadas_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaComprasFacilitadas_Teams_CompradorId",
                        column: x => x.CompradorId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPropostas",
                columns: table => new
                {
                    PropostaId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    CompradorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AceitaPeloAdministradorEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    AceitaPeloParceiroEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    FechadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    FechadaPorId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPropostas", x => x.PropostaId);
                    table.ForeignKey(
                        name: "FK_AcademiaPropostas_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaPropostas_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaPropostas_Teams_CompradorId",
                        column: x => x.CompradorId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaProtecoes",
                columns: table => new
                {
                    ProtecaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    PropostaPorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ConfirmadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ConsumidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaProtecoes", x => x.ProtecaoId);
                    table.ForeignKey(
                        name: "FK_AcademiaProtecoes_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaProtecoes_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaComprasFacilitadas_AcademiaId_Status",
                table: "AcademiaComprasFacilitadas",
                columns: new[] { "AcademiaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaComprasFacilitadas_CompradorId_TemporadaMetas",
                table: "AcademiaComprasFacilitadas",
                columns: new[] { "CompradorId", "TemporadaMetas" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaComprasFacilitadas_PlayerId_Status",
                table: "AcademiaComprasFacilitadas",
                columns: new[] { "PlayerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPropostas_AcademiaId_Status",
                table: "AcademiaPropostas",
                columns: new[] { "AcademiaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPropostas_CompradorId_Status",
                table: "AcademiaPropostas",
                columns: new[] { "CompradorId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPropostas_PlayerId_Status",
                table: "AcademiaPropostas",
                columns: new[] { "PlayerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaProtecoes_AcademiaId_ConsumidaEm",
                table: "AcademiaProtecoes",
                columns: new[] { "AcademiaId", "ConsumidaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaProtecoes_PlayerId_ConsumidaEm",
                table: "AcademiaProtecoes",
                columns: new[] { "PlayerId", "ConsumidaEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaComprasFacilitadas");

            migrationBuilder.DropTable(
                name: "AcademiaPropostas");

            migrationBuilder.DropTable(
                name: "AcademiaProtecoes");
        }
    }
}
