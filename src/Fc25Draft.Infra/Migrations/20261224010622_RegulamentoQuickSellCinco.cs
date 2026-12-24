using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// A regra é 5 vendas rápidas por temporada. A migration anterior copiou o limite da configuração, que estava
    /// em 7 porque o ADM liberou 2 a mais em 2011: a liberação não muda a regra escrita.
    /// </summary>
    public partial class RegulamentoQuickSellCinco : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Regulamentos"
                   SET "Conteudo" = replace("Conteudo",
                         'Vendas rápidas (quick sell): até 7 por time',
                         'Vendas rápidas (quick sell): até 5 por time'),
                       "AtualizadoEm" = now() at time zone 'utc'
                 WHERE "Temporada" = 2011
                   AND "Conteudo" LIKE '%Vendas rápidas (quick sell): até 7 por time%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
