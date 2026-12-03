using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiasFase1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcademiaEgressos",
                columns: table => new
                {
                    EgressoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Via = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: true),
                    SaiuEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ValorBase = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PrimeiraTransferenciaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    PrimeiraTransferenciaValor = table.Column<decimal>(type: "numeric(18,2)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaEgressos", x => x.EgressoId);
                    table.ForeignKey(
                        name: "FK_AcademiaEgressos_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaEgressos_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaInfluencias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Influencia = table.Column<int>(type: "integer", nullable: false),
                    Caixa = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    IndiceCaixa = table.Column<double>(type: "double precision", nullable: false),
                    PosicaoPowerRanking = table.Column<int>(type: "integer", nullable: true),
                    NotaPowerRanking = table.Column<double>(type: "double precision", nullable: true),
                    IndiceEsportivo = table.Column<double>(type: "double precision", nullable: false),
                    CalculadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaInfluencias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaInfluencias_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Academias",
                columns: table => new
                {
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Categoria = table.Column<int>(type: "integer", nullable: false),
                    TimeBaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Vagas = table.Column<int>(type: "integer", nullable: false),
                    PdBase = table.Column<int>(type: "integer", nullable: false),
                    Saldo = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Academias", x => x.AcademiaId);
                    table.ForeignKey(
                        name: "FK_Academias_Teams_TimeBaseId",
                        column: x => x.TimeBaseId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaCobrancas",
                columns: table => new
                {
                    CobrancaId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PagoPelaAcademia = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PagoPelosClubes = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ValorNaoPago = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ConcessaoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CobradaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaCobrancas", x => x.CobrancaId);
                    table.ForeignKey(
                        name: "FK_AcademiaCobrancas_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaConcessoes",
                columns: table => new
                {
                    ConcessaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdministradorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParceiroId = table.Column<Guid>(type: "uuid", nullable: true),
                    PercentualAdministrador = table.Column<int>(type: "integer", nullable: false),
                    TemporadaInicio = table.Column<int>(type: "integer", nullable: false),
                    TemporadaFim = table.Column<int>(type: "integer", nullable: false),
                    ValorLance = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ValorPago = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DescontoPercentual = table.Column<decimal>(type: "numeric(5,4)", nullable: false),
                    LeilaoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EncerradaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    MotivoEncerramento = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaConcessoes", x => x.ConcessaoId);
                    table.ForeignKey(
                        name: "FK_AcademiaConcessoes_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaConcessoes_Teams_AdministradorId",
                        column: x => x.AdministradorId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AcademiaConcessoes_Teams_ParceiroId",
                        column: x => x.ParceiroId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaLeiloes",
                columns: table => new
                {
                    LeilaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AbertoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EncerradoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ConcessaoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Resultado = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaLeiloes", x => x.LeilaoId);
                    table.ForeignKey(
                        name: "FK_AcademiaLeiloes_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaMovimentos",
                columns: table => new
                {
                    MovimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    DataUtc = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Origem = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: true),
                    PlayerId = table.Column<int>(type: "integer", nullable: true),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaMovimentos", x => x.MovimentoId);
                    table.ForeignKey(
                        name: "FK_AcademiaMovimentos_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaVinculos",
                columns: table => new
                {
                    VinculoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Complemento = table.Column<bool>(type: "boolean", nullable: false),
                    TemporadaEntrada = table.Column<int>(type: "integer", nullable: false),
                    EntradaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    SaidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    MotivoSaida = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaVinculos", x => x.VinculoId);
                    table.ForeignKey(
                        name: "FK_AcademiaVinculos_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaVinculos_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaLances",
                columns: table => new
                {
                    LanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeilaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdministradorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParceiroId = table.Column<Guid>(type: "uuid", nullable: true),
                    PercentualAdministrador = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ParceiroConfirmadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Influencia = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaLances", x => x.LanceId);
                    table.ForeignKey(
                        name: "FK_AcademiaLances_AcademiaLeiloes_LeilaoId",
                        column: x => x.LeilaoId,
                        principalTable: "AcademiaLeiloes",
                        principalColumn: "LeilaoId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaLances_Teams_AdministradorId",
                        column: x => x.AdministradorId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaLances_Teams_ParceiroId",
                        column: x => x.ParceiroId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaCobrancas_AcademiaId_Tipo_Temporada",
                table: "AcademiaCobrancas",
                columns: new[] { "AcademiaId", "Tipo", "Temporada" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaConcessoes_AcademiaId",
                table: "AcademiaConcessoes",
                column: "AcademiaId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaConcessoes_AdministradorId",
                table: "AcademiaConcessoes",
                column: "AdministradorId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaConcessoes_ParceiroId",
                table: "AcademiaConcessoes",
                column: "ParceiroId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaEgressos_PlayerId",
                table: "AcademiaEgressos",
                column: "PlayerId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaEgressos_TeamId",
                table: "AcademiaEgressos",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaInfluencias_TeamId",
                table: "AcademiaInfluencias",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaInfluencias_Temporada_TeamId",
                table: "AcademiaInfluencias",
                columns: new[] { "Temporada", "TeamId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaLances_AdministradorId",
                table: "AcademiaLances",
                column: "AdministradorId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaLances_LeilaoId_AdministradorId",
                table: "AcademiaLances",
                columns: new[] { "LeilaoId", "AdministradorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaLances_ParceiroId",
                table: "AcademiaLances",
                column: "ParceiroId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaLeiloes_AcademiaId_Status",
                table: "AcademiaLeiloes",
                columns: new[] { "AcademiaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaMovimentos_AcademiaId_DataUtc",
                table: "AcademiaMovimentos",
                columns: new[] { "AcademiaId", "DataUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Academias_TimeBaseId",
                table: "Academias",
                column: "TimeBaseId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaVinculos_AcademiaId_SaidaEm",
                table: "AcademiaVinculos",
                columns: new[] { "AcademiaId", "SaidaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaVinculos_PlayerId",
                table: "AcademiaVinculos",
                column: "PlayerId",
                unique: true,
                filter: "\"SaidaEm\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaCobrancas");

            migrationBuilder.DropTable(
                name: "AcademiaConcessoes");

            migrationBuilder.DropTable(
                name: "AcademiaEgressos");

            migrationBuilder.DropTable(
                name: "AcademiaInfluencias");

            migrationBuilder.DropTable(
                name: "AcademiaLances");

            migrationBuilder.DropTable(
                name: "AcademiaMovimentos");

            migrationBuilder.DropTable(
                name: "AcademiaVinculos");

            migrationBuilder.DropTable(
                name: "AcademiaLeiloes");

            migrationBuilder.DropTable(
                name: "Academias");
        }
    }
}
