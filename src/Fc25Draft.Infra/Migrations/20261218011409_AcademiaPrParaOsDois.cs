using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaPrParaOsDois : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
                table: "AcademiaReputacoes");

            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_Temporada",
                table: "AcademiaReputacoes");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_TeamId",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId", "TeamId" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL AND \"Tipo\" <> 'SELECAO'");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_Temporada_TeamId",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId", "Temporada", "TeamId" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL AND \"Tipo\" = 'SELECAO'");

            // Lances em dupla nos leilões abertos passam a valer a maior influência dos dois clubes.
            migrationBuilder.Sql("""
                UPDATE "AcademiaLances" l
                SET "Influencia" = p."Influencia"
                FROM "AcademiaLeiloes" le, "AcademiaInfluencias" p
                WHERE le."LeilaoId" = l."LeilaoId" AND le."Status" = 1
                  AND l."ParceiroId" IS NOT NULL
                  AND p."TeamId" = l."ParceiroId" AND p."Temporada" = le."Temporada"
                  AND p."Influencia" > l."Influencia";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_TeamId",
                table: "AcademiaReputacoes");

            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_Temporada_TeamId",
                table: "AcademiaReputacoes");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL AND \"Tipo\" <> 'SELECAO'");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_Temporada",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId", "Temporada" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL AND \"Tipo\" = 'SELECAO'");
        }
    }
}
