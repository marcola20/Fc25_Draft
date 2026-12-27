using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Os 10 jogos do mata-mata de 2008 (play-in até a final) têm placar e vencedor, mas a partida ficou "em
    /// andamento" e não contava no perfil dos times, no confronto dos treinadores, nos recordes etc. Aqui eles são
    /// encerrados, com a data em que começaram (sem ela, a do último jogo encerrado da competição).
    /// </summary>
    public partial class EncerrarMataMataDe2008 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Status 1 = Em andamento, 2 = Encerrada.
            migrationBuilder.Sql("""
                UPDATE "LigaPartidas" AS p
                   SET "Status" = 2,
                       "EncerradaEm" = COALESCE(p."EncerradaEm", p."IniciadaEm",
                           (SELECT MAX(o."EncerradaEm")
                              FROM "LigaPartidas" o
                              JOIN "LigaRodadas" r ON r."RodadaId" = o."RodadaId"
                             WHERE r."LigaId" = k."LigaId"))
                  FROM "LigaKnockoutJogos" AS k
                 WHERE k."PartidaId" = p."PartidaId"
                   AND k."LigaId" = '97b3ec28-2c4d-4186-9610-0c1173207768'
                   AND k."VencedorId" IS NOT NULL
                   AND p."Status" = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Correção de dado: não volta atrás.
        }
    }
}
