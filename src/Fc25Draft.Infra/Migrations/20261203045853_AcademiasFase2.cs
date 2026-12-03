using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiasFase2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotaPowerRanking",
                table: "AcademiaInfluencias");

            migrationBuilder.DropColumn(
                name: "PosicaoPowerRanking",
                table: "AcademiaInfluencias");

            migrationBuilder.RenameColumn(
                name: "IndiceEsportivo",
                table: "AcademiaInfluencias",
                newName: "IndiceReputacao");

            migrationBuilder.AddColumn<int>(
                name: "Reputacao",
                table: "AcademiaInfluencias",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AcademiaDepartamentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Nivel = table.Column<int>(type: "integer", nullable: false),
                    TotalPago = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    CompradoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaDepartamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaDepartamentos_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPdAtletas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Idade = table.Column<int>(type: "integer", nullable: false),
                    Jogos = table.Column<int>(type: "integer", nullable: false),
                    Media = table.Column<double>(type: "double precision", nullable: true),
                    PotencialAntes = table.Column<int>(type: "integer", nullable: false),
                    PdBase = table.Column<int>(type: "integer", nullable: false),
                    PdIdade = table.Column<int>(type: "integer", nullable: false),
                    PdPotencial = table.Column<int>(type: "integer", nullable: false),
                    PdDesempenho = table.Column<int>(type: "integer", nullable: false),
                    PdCentro = table.Column<int>(type: "integer", nullable: false),
                    PdEspecial = table.Column<int>(type: "integer", nullable: false),
                    PdAnalise = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<int>(type: "integer", nullable: false),
                    Especial = table.Column<int>(type: "integer", nullable: true),
                    Livres = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AtributoEspecial = table.Column<int>(type: "integer", nullable: true),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AplicadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    OverallAntes = table.Column<int>(type: "integer", nullable: true),
                    OverallDepois = table.Column<int>(type: "integer", nullable: true),
                    EvolucaoPesId = table.Column<int>(type: "integer", nullable: true),
                    PotencialDepois = table.Column<int>(type: "integer", nullable: true),
                    PotencialMotivo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPdAtletas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaPdAtletas_Academias_AcademiaId",
                        column: x => x.AcademiaId,
                        principalTable: "Academias",
                        principalColumn: "AcademiaId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademiaPdAtletas_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPdFechamentos",
                columns: table => new
                {
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    AplicadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Atletas = table.Column<int>(type: "integer", nullable: false),
                    Pontos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPdFechamentos", x => x.Temporada);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPdLancamentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtributoIndice = table.Column<int>(type: "integer", nullable: false),
                    Atributo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    Origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EvolucaoPesId = table.Column<int>(type: "integer", nullable: true),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPdLancamentos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaPotenciais",
                columns: table => new
                {
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Potencial = table.Column<int>(type: "integer", nullable: false),
                    PotencialInicial = table.Column<int>(type: "integer", nullable: false),
                    IdadeInicial = table.Column<int>(type: "integer", nullable: false),
                    OverallInicial = table.Column<int>(type: "integer", nullable: false),
                    CalculadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    TemporadasSemPd = table.Column<int>(type: "integer", nullable: false),
                    PerdaARecuperar = table.Column<int>(type: "integer", nullable: false),
                    UltimaTemporada = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPotenciais", x => x.PlayerId);
                    table.ForeignKey(
                        name: "FK_AcademiaPotenciais_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AcademiaReputacoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademiaId = table.Column<Guid>(type: "uuid", nullable: true),
                    PlayerId = table.Column<int>(type: "integer", nullable: true),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Pontos = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaReputacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademiaReputacoes_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaDepartamentos_AcademiaId_Tipo",
                table: "AcademiaDepartamentos",
                columns: new[] { "AcademiaId", "Tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPdAtletas_AcademiaId",
                table: "AcademiaPdAtletas",
                column: "AcademiaId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPdAtletas_PlayerId",
                table: "AcademiaPdAtletas",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPdAtletas_Temporada_PlayerId",
                table: "AcademiaPdAtletas",
                columns: new[] { "Temporada", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaPdLancamentos_Temporada_PlayerId",
                table: "AcademiaPdLancamentos",
                columns: new[] { "Temporada", "PlayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_TeamId",
                table: "AcademiaReputacoes",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Temporada_TeamId",
                table: "AcademiaReputacoes",
                columns: new[] { "Temporada", "TeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaDepartamentos");

            migrationBuilder.DropTable(
                name: "AcademiaPdAtletas");

            migrationBuilder.DropTable(
                name: "AcademiaPdFechamentos");

            migrationBuilder.DropTable(
                name: "AcademiaPdLancamentos");

            migrationBuilder.DropTable(
                name: "AcademiaPotenciais");

            migrationBuilder.DropTable(
                name: "AcademiaReputacoes");

            migrationBuilder.DropColumn(
                name: "Reputacao",
                table: "AcademiaInfluencias");

            migrationBuilder.RenameColumn(
                name: "IndiceReputacao",
                table: "AcademiaInfluencias",
                newName: "IndiceEsportivo");

            migrationBuilder.AddColumn<double>(
                name: "NotaPowerRanking",
                table: "AcademiaInfluencias",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PosicaoPowerRanking",
                table: "AcademiaInfluencias",
                type: "integer",
                nullable: true);
        }
    }
}
