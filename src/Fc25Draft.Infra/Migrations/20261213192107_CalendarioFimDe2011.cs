using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Janela do meio da temporada e dia do playoff de acesso gravados na temporada, e o fim de 2011
    /// remarcado (decisão de 13/12/2026): Série A 23/12, janela abre depois dos jogos e fecha 27/12,
    /// Copa (última da fase de liga) 28/12, Série A 29/12, playoff da Copa 04/01 (quartas, semis e
    /// final seguem nos sábados 09, 16 e 23/01), Série B uma semana depois (05, 12 e 19/01) e playoff
    /// de acesso 22/01. Só mexe nas rodadas ainda não jogadas, achadas pela data de antes.
    /// </summary>
    public partial class CalendarioFimDe2011 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "JanelaDoMeioAbre",
                table: "AberturasTemporada",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "JanelaDoMeioFecha",
                table: "AberturasTemporada",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PlayoffAcesso",
                table: "AberturasTemporada",
                type: "timestamp without time zone",
                nullable: true);

            // Dias a mais em cada data de 2011 (tipo, divisão, dia de antes). Série B das 29/12 em diante
            // anda uma semana. Um UPDATE só por tabela: a rodada que sai de 29/12 para 05/01 não é
            // pega de novo pela de 05/01.
            const string Mudancas = """
                (VALUES
                    (0, 1, DATE '2026-12-24', -1),
                    (0, 1, DATE '2026-12-31', -2),
                    (1, NULL, DATE '2026-12-26', 2),
                    (0, 2, DATE '2026-12-29', 7),
                    (0, 2, DATE '2027-01-05', 7),
                    (0, 2, DATE '2027-01-12', 7)
                ) AS m("Tipo", "Divisao", "Dia", "Dias")
                """;

            const string RodadasQueMudam = $"""
                SELECT r."RodadaId", m."Dias"
                FROM "LigaRodadas" r
                JOIN "Ligas" l ON l."LigaId" = r."LigaId"
                JOIN {Mudancas}
                  ON m."Tipo" = l."Tipo" AND m."Divisao" IS NOT DISTINCT FROM l."Divisao" AND m."Dia" = r."DataHora"::date
                WHERE l."Temporada" = 2011 AND r."Numero" > 0 AND NOT r."Desempate"
                  AND NOT EXISTS (SELECT 1 FROM "LigaPartidas" j WHERE j."RodadaId" = r."RodadaId" AND j."Status" <> 0)
                """;

            // Jogos com horário próprio andam junto com a rodada.
            migrationBuilder.Sql($"""
                UPDATE "LigaPartidas" p
                SET "DataHora" = p."DataHora" + make_interval(days => x."Dias")
                FROM ({RodadasQueMudam}) x
                WHERE p."RodadaId" = x."RodadaId" AND p."DataHora" IS NOT NULL;
                """);

            migrationBuilder.Sql($"""
                UPDATE "LigaRodadas" r
                SET "DataHora" = r."DataHora" + make_interval(days => x."Dias")
                FROM ({RodadasQueMudam}) x
                WHERE r."RodadaId" = x."RodadaId";
                """);

            // Playoff da Copa já sorteado, se houver: de 02/01 para 04/01.
            migrationBuilder.Sql("""
                UPDATE "LigaPartidas" p
                SET "DataHora" = p."DataHora" + INTERVAL '2 days'
                FROM "LigaRodadas" r
                JOIN "Ligas" l ON l."LigaId" = r."LigaId"
                WHERE p."RodadaId" = r."RodadaId" AND r."Numero" = 0
                  AND l."Temporada" = 2011 AND l."Tipo" = 1
                  AND p."Status" = 0 AND p."DataHora"::date = DATE '2027-01-02';
                """);

            migrationBuilder.Sql("""
                UPDATE "AberturasTemporada" SET
                    "JanelaDoMeioAbre" = TIMESTAMP '2026-12-23 20:00',
                    "JanelaDoMeioFecha" = TIMESTAMP '2026-12-27 00:00',
                    "PlayoffAcesso" = TIMESTAMP '2027-01-22 00:00'
                WHERE "Temporada" = 2011;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "JanelaDoMeioAbre",
                table: "AberturasTemporada");

            migrationBuilder.DropColumn(
                name: "JanelaDoMeioFecha",
                table: "AberturasTemporada");

            migrationBuilder.DropColumn(
                name: "PlayoffAcesso",
                table: "AberturasTemporada");
        }
    }
}
