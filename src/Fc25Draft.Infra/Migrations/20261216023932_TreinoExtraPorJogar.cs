using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class TreinoExtraPorJogar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AtributoDoJogo",
                table: "TreinosSemanais",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "JogoConferidoEm",
                table: "TreinosSemanais",
                type: "timestamp without time zone",
                nullable: true);

            // As semanas que já treinaram foram da regra antiga: nada a conferir (senão ganhariam o +1 de quem jogou).
            migrationBuilder.Sql("""
                UPDATE "TreinosSemanais" SET "JogoConferidoEm" = "AplicadoEm" WHERE "AplicadoEm" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AtributoDoJogo",
                table: "TreinosSemanais");

            migrationBuilder.DropColumn(
                name: "JogoConferidoEm",
                table: "TreinosSemanais");
        }
    }
}
