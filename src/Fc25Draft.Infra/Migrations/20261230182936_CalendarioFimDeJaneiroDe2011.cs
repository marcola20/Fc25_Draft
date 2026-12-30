using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Fim de 2011 adiantado (decisão de 30/12/2026): a Liga das Academias joga também no domingo e acaba
    /// em 15/01, o playoff de acesso passa para segunda 18/01 e a final da Copa para terça 19/01 (dia
    /// gravado na temporada). Só mexe no que ainda não foi jogado.
    /// </summary>
    public partial class CalendarioFimDeJaneiroDe2011 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinalDaCopa",
                table: "AberturasTemporada",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "AberturasTemporada" SET
                    "PlayoffAcesso" = TIMESTAMP '2027-01-18 00:00',
                    "FinalDaCopa" = TIMESTAMP '2027-01-19 00:00'
                WHERE "Temporada" = 2011;
                """);

            // Rodadas da edição em andamento da base (a 1ª de 2011 está encerrada: Status 4).
            const string RodadasQueMudam = """
                SELECT r."RodadaId", r."DataHora" AS "Antes", m."Quando"
                FROM "LigaRodadas" r
                JOIN "Ligas" l ON l."LigaId" = r."LigaId"
                JOIN (VALUES
                    (1, TIMESTAMP '2027-01-01 12:00'),
                    (2, TIMESTAMP '2027-01-03 12:00'),
                    (3, TIMESTAMP '2027-01-04 12:00'),
                    (4, TIMESTAMP '2027-01-06 12:00'),
                    (5, TIMESTAMP '2027-01-08 12:00'),
                    (6, TIMESTAMP '2027-01-10 12:00'),
                    (7, TIMESTAMP '2027-01-11 12:00'),
                    (8, TIMESTAMP '2027-01-13 12:00'),
                    (9, TIMESTAMP '2027-01-15 12:00')
                ) AS m("Numero", "Quando") ON m."Numero" = r."Numero"
                WHERE l."Temporada" = 2011 AND l."Tipo" = 0 AND l."Divisao" = 3 AND l."Status" <> 4
                  AND NOT r."Desempate"
                  AND NOT EXISTS (SELECT 1 FROM "LigaPartidas" j WHERE j."RodadaId" = r."RodadaId" AND j."Status" <> 0)
                """;

            // Jogos com horário próprio andam junto com a rodada.
            migrationBuilder.Sql($"""
                UPDATE "LigaPartidas" p
                SET "DataHora" = p."DataHora" + (x."Quando" - x."Antes")
                FROM ({RodadasQueMudam}) x
                WHERE p."RodadaId" = x."RodadaId" AND p."DataHora" IS NOT NULL AND x."Antes" IS NOT NULL;
                """);

            migrationBuilder.Sql($"""
                UPDATE "LigaRodadas" r
                SET "DataHora" = x."Quando"
                FROM ({RodadasQueMudam}) x
                WHERE r."RodadaId" = x."RodadaId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalDaCopa",
                table: "AberturasTemporada");
        }
    }
}
