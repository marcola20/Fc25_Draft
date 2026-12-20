using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Metas da compra facilitada pelo potencial e pela posição (20/12/2026): grava a faixa do potencial e a posição na compra,
    /// e o treino da semana sai das metas. Escrita à mão (só estas colunas) porque outra mudança do modelo estava em andamento.
    /// As compras já feitas e não conferidas passam para as metas novas: faixa pelo potencial de hoje e posição do cadastro.
    /// </summary>
    [DbContext(typeof(DraftDbContext))]
    [Migration("20261220170000_CompraFacilitadaMetasPorPotencial")]
    public partial class CompraFacilitadaMetasPorPotencial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PodeTreinar",
                table: "AcademiaComprasFacilitadas");

            migrationBuilder.AddColumn<int>(
                name: "Faixa",
                table: "AcademiaComprasFacilitadas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PosicaoId",
                table: "AcademiaComprasFacilitadas",
                type: "integer",
                nullable: true);

            // Faixa: Baixa = 1 (até 84), Media = 2 (85–89), Alta = 3 (90+). Sem potencial cadastrado fica nula e o site calcula.
            migrationBuilder.Sql("""
                UPDATE "AcademiaComprasFacilitadas" c
                SET "Faixa" = CASE WHEN p."Potencial" >= 90 THEN 3 WHEN p."Potencial" >= 85 THEN 2 ELSE 1 END
                FROM "AcademiaPotenciais" p
                WHERE p."PlayerId" = c."PlayerId" AND c."ConferidaEm" IS NULL;

                UPDATE "AcademiaComprasFacilitadas" c
                SET "PosicaoId" = j."PositionId"
                FROM "Players" j
                WHERE j."PlayerId" = c."PlayerId" AND c."ConferidaEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Faixa",
                table: "AcademiaComprasFacilitadas");

            migrationBuilder.DropColumn(
                name: "PosicaoId",
                table: "AcademiaComprasFacilitadas");

            migrationBuilder.AddColumn<bool>(
                name: "PodeTreinar",
                table: "AcademiaComprasFacilitadas",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
