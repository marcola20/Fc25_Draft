using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Desconto da influência com tabela nova (17/12/2026: de 0% a 30%, oito faixas): troca os trechos do anúncio
    /// "Academias da CBFV". Só se ele ainda não foi enviado nem publicado (o que o admin já mandou fica como está).
    /// </summary>
    public partial class AnuncioAcademiasDescontoNovo : Migration
    {
        private const string Id = "6a1e2f3b-4c5d-4e7f-9a0b-1c2d3e4f5a12";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "Anuncios"
                SET "Texto" = replace("Texto",
                        'dá de 5% a 25% de desconto no pagamento',
                        'dá de 0% a 30% de desconto no pagamento'),
                    "TextoSite" = replace("TextoSite",
                        'dá de 5% a 25% de desconto no pagamento',
                        'dá de 0% a 30% de desconto no pagamento'),
                    "Explicacao" = replace("Explicacao",
                        'Desconto: até 20 → 5%, 21–40 → 10%, 41–60 → 15%, 61–80 → 20%, 81+ → 25%.',
                        'Desconto: 0–2 → 0%, 3–19 → 3%, 20–29 → 5%, 30–49 → 10%, 50–69 → 15%, 70–81 → 20%, 82–89 → 25%, 90+ → 30%.'),
                    "AtualizadoEm" = now() AT TIME ZONE 'UTC'
                WHERE "AnuncioId" = '{Id}' AND "EnviadoEm" IS NULL AND "PublicadoEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A tabela antiga não volta.
        }
    }
}
