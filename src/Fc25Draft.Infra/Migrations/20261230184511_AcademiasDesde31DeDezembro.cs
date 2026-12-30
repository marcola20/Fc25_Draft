using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// A Liga das Academias começa na quinta 31/12, ao meio-dia (decisão de 30/12/2026): cada rodada
    /// passa para a data da anterior e a última fica em 13/01. Só mexe no que ainda não foi jogado.
    /// </summary>
    public partial class AcademiasDesde31DeDezembro : Migration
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
                    (1, TIMESTAMP '2026-12-31 12:00'),
                    (2, TIMESTAMP '2027-01-01 12:00'),
                    (3, TIMESTAMP '2027-01-03 12:00'),
                    (4, TIMESTAMP '2027-01-04 12:00'),
                    (5, TIMESTAMP '2027-01-06 12:00'),
                    (6, TIMESTAMP '2027-01-08 12:00'),
                    (7, TIMESTAMP '2027-01-10 12:00'),
                    (8, TIMESTAMP '2027-01-11 12:00'),
                    (9, TIMESTAMP '2027-01-13 12:00')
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

        }
    }
}
