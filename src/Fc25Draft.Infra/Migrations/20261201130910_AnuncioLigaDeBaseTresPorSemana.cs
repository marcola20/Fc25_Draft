using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// A Liga de Base passou a três rodadas por semana (segunda, quarta e sexta; decisão de 01/12/2026) e termina
    /// antes do fim da temporada: troca os trechos "quarta e domingo" do anúncio. Só se ele ainda não foi enviado
    /// nem publicado (o que o admin já mandou fica como está).
    /// </summary>
    public partial class AnuncioLigaDeBaseTresPorSemana : Migration
    {
        private const string Id = "3c9d4e2a-7b1f-4a6c-8d2e-5f0a1b2c3d10";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "Anuncios"
                SET "Texto" = replace("Texto",
                        '- Duas rodadas por semana: *quarta e domingo* (estão no calendário da temporada).',
                        '- Três rodadas por semana: *segunda, quarta e sexta* (estão no calendário da temporada); a base termina antes do fim da temporada.'),
                    "Explicacao" = replace("Explicacao",
                        'quarta e domingo, a partir da primeira quarta depois da estreia da Série A (2011: de 02/12 a 31/01)',
                        'segunda, quarta e sexta, a partir da primeira quarta depois da estreia da Série A (2011: de 02/12 a 11/01)'),
                    "TextoSite" = replace("TextoSite",
                        '- Duas rodadas por semana, *quarta e domingo*, já marcadas no calendário da temporada.',
                        '- Três rodadas por semana, *segunda, quarta e sexta*, já marcadas no calendário da temporada. A base termina antes do fim da temporada.'),
                    "AtualizadoEm" = now() AT TIME ZONE 'UTC'
                WHERE "AnuncioId" = '{Id}' AND "EnviadoEm" IS NULL AND "PublicadoEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os dias antigos (quarta e domingo) não voltam.
        }
    }
}
