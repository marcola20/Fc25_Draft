using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class LigaDeBaseSegundaEdicao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ligas_Temporada_Divisao",
                table: "Ligas");

            migrationBuilder.CreateIndex(
                name: "IX_Ligas_Temporada_Divisao",
                table: "Ligas",
                columns: new[] { "Temporada", "Divisao" },
                unique: true,
                filter: "\"Temporada\" IS NOT NULL AND \"Divisao\" IS NOT NULL AND \"Divisao\" <> 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ligas_Temporada_Divisao",
                table: "Ligas");

            migrationBuilder.CreateIndex(
                name: "IX_Ligas_Temporada_Divisao",
                table: "Ligas",
                columns: new[] { "Temporada", "Divisao" },
                unique: true,
                filter: "\"Temporada\" IS NOT NULL AND \"Divisao\" IS NOT NULL");
        }
    }
}
