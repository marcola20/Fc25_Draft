using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Prêmios da Copa em fase de liga (2011 em diante): quem cai no playoff ganha 6 Mi e quem cai nas quartas, 8 Mi.
    /// O item do playoff entra se a premiação ainda não tiver. As temporadas antigas ficam como estão, e o que já
    /// foi pago não muda (o pagamento guarda o próprio valor).
    /// </summary>
    public partial class PremiosDaCopaPlayoffEQuartas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipo 1 = Copa. Fase 4 = Quartas, 6 = Playoff.
            migrationBuilder.Sql("""
                UPDATE "PremiacaoItens" AS i
                   SET "Valor" = CASE i."Fase" WHEN 4 THEN 8000000 ELSE 6000000 END
                  FROM "Premiacoes" AS p
                 WHERE p."PremiacaoId" = i."PremiacaoId"
                   AND p."Temporada" >= 2011
                   AND i."Tipo" = 1
                   AND i."Fase" IN (4, 6);

                INSERT INTO "PremiacaoItens" ("PremiacaoItemId", "PremiacaoId", "Tipo", "Fase", "Valor")
                SELECT gen_random_uuid(), p."PremiacaoId", 1, 6, 6000000
                  FROM "Premiacoes" AS p
                 WHERE p."Temporada" >= 2011
                   AND EXISTS (SELECT 1 FROM "PremiacaoItens" i
                                WHERE i."PremiacaoId" = p."PremiacaoId" AND i."Tipo" = 1 AND i."Fase" IS NOT NULL)
                   AND NOT EXISTS (SELECT 1 FROM "PremiacaoItens" i
                                    WHERE i."PremiacaoId" = p."PremiacaoId" AND i."Tipo" = 1 AND i."Fase" = 6);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Correção de dado: não volta atrás.
        }
    }
}
