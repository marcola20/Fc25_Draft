using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Janeiro de 2011 remarcado (decisão de 29/12/2026): a Liga das Academias começa na sexta 01/01 e
    /// segue segunda, quarta e sexta, ao meio-dia, até 20/01; o playoff da Copa sai do domingo 03/01 para
    /// o sábado 02/01. Só mexe no que ainda não foi jogado. Série A, Série B e o resto da Copa já estão
    /// nos dias certos.
    /// </summary>
    public partial class CalendarioJaneiroDe2011 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rodadas da edição em andamento da base (a 1ª de 2011 está encerrada: Status 4).
            const string RodadasQueMudam = """
                SELECT r."RodadaId", r."DataHora" AS "Antes", m."Quando"
                FROM "LigaRodadas" r
                JOIN "Ligas" l ON l."LigaId" = r."LigaId"
                JOIN (VALUES
                    (1, TIMESTAMP '2027-01-01 12:00'),
                    (2, TIMESTAMP '2027-01-04 12:00'),
                    (3, TIMESTAMP '2027-01-06 12:00'),
                    (4, TIMESTAMP '2027-01-08 12:00'),
                    (5, TIMESTAMP '2027-01-11 12:00'),
                    (6, TIMESTAMP '2027-01-13 12:00'),
                    (7, TIMESTAMP '2027-01-15 12:00'),
                    (8, TIMESTAMP '2027-01-18 12:00'),
                    (9, TIMESTAMP '2027-01-20 12:00')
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

            // Playoff da Copa já sorteado: do domingo 03/01 para o sábado 02/01, na mesma hora.
            migrationBuilder.Sql("""
                UPDATE "LigaPartidas" p
                SET "DataHora" = p."DataHora" - INTERVAL '1 day'
                FROM "LigaRodadas" r
                JOIN "Ligas" l ON l."LigaId" = r."LigaId"
                WHERE p."RodadaId" = r."RodadaId" AND r."Numero" = 0
                  AND l."Temporada" = 2011 AND l."Tipo" = 1
                  AND p."Status" = 0 AND p."DataHora"::date = DATE '2027-01-03';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
