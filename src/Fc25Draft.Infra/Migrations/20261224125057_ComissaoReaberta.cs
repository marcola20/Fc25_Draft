using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class ComissaoReaberta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ComissaoReabertaAte",
                table: "AberturasTemporada",
                type: "timestamp without time zone",
                nullable: true);

            // 2011: a contratação da comissão técnica reabre para todos os times até o fim da janela do meio (27/12).
            migrationBuilder.Sql("""
                UPDATE "AberturasTemporada" SET "ComissaoReabertaAte" = "JanelaDoMeioFecha"
                WHERE "Temporada" = 2011;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ComissaoReabertaAte",
                table: "AberturasTemporada");
        }
    }
}
