using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiasSelecaoDaBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
                table: "AcademiaReputacoes");

            migrationBuilder.DropIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId_Temporada",
                table: "AcademiaReputacoes");

            migrationBuilder.CreateIndex(
                name: "IX_AcademiaReputacoes_Tipo_PlayerId",
                table: "AcademiaReputacoes",
                columns: new[] { "Tipo", "PlayerId" },
                unique: true,
                filter: "\"PlayerId\" IS NOT NULL");
        }
    }
}
