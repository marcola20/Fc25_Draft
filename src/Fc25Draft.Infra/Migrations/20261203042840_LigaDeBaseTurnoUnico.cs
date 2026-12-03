using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// A Liga de Base volta a turno único: 9 rodadas (decisão de 03/12/2026). Apaga as rodadas do returno
    /// (número maior que times - 1) que ainda não tiveram jogo nenhum — sem partida começada/encerrada nem
    /// importação do PES —, acerta o total de rodadas e troca os trechos do anúncio, se ele ainda não foi
    /// enviado nem publicado.
    /// </summary>
    public partial class LigaDeBaseTurnoUnico : Migration
    {
        private const string Anuncio = "3c9d4e2a-7b1f-4a6c-8d2e-5f0a1b2c3d10";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM "LigaRodadas" r
                USING "Ligas" l
                WHERE r."LigaId" = l."LigaId" AND l."Divisao" = 3 AND NOT r."Desempate"
                  AND r."Numero" > (SELECT count(*) - 1 FROM "LigaTimes" t WHERE t."LigaId" = l."LigaId")
                  AND NOT EXISTS (SELECT 1 FROM "LigaPartidas" p
                                  WHERE p."RodadaId" = r."RodadaId" AND p."Status" <> 0)
                  AND NOT EXISTS (SELECT 1 FROM "LigaPartidas" p
                                  JOIN "LigaPartidaImportacoes" i ON i."PartidaId" = p."PartidaId"
                                  WHERE p."RodadaId" = r."RodadaId");

                UPDATE "Ligas" l
                SET "TotalRodadas" = (SELECT count(*) - 1 FROM "LigaTimes" t WHERE t."LigaId" = l."LigaId"),
                    "AtualizadoEm" = now() AT TIME ZONE 'UTC'
                WHERE l."Divisao" = 3 AND (SELECT count(*) FROM "LigaTimes" t WHERE t."LigaId" = l."LigaId") > 1;
                """);

            migrationBuilder.Sql(
                $"""
                UPDATE "Anuncios"
                SET "Texto" = replace("Texto",
                        '- Turno e returno: 18 rodadas, todos contra todos duas vezes, ao longo da temporada.',
                        '- Turno único: 9 rodadas, todos contra todos uma vez.'),
                    "TextoSite" = replace("TextoSite",
                        '- *Turno e returno*: 18 rodadas, todos contra todos duas vezes, ao longo da temporada.',
                        '- *Turno único*: 9 rodadas, todos contra todos uma vez.'),
                    "Resumo" = replace("Resumo", 'em turno e returno', 'em turno único'),
                    "Explicacao" = replace(replace(replace("Explicacao",
                        'TURNO E RETURNO (18 rodadas)', 'TURNO ÚNICO (9 rodadas)'),
                        '(2011: de 02/12 a 11/01). Liga de base nova já nasce com as 18 rodadas ("Gerar Automático"); a que só tem o turno ganha o returno no botão "Gerar returno" (Admin › Liga › Rodadas), com o mando invertido.',
                        '(2011: de 02/12 a 21/12). "Gerar Automático" cria as 9 rodadas.'),
                        ' (turno e returno não se confundem: o mando é diferente)', ''),
                    "AtualizadoEm" = now() AT TIME ZONE 'UTC'
                WHERE "AnuncioId" = '{Anuncio}' AND "EnviadoEm" IS NULL AND "PublicadoEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O returno não volta: as rodadas apagadas se recriam à mão, se um dia precisar.
        }
    }
}
