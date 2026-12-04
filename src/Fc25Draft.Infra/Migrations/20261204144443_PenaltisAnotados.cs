using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class PenaltisAnotados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PenaltisDefendidos",
                table: "LigaEstatisticasJogadores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PenaltisPerdidos",
                table: "LigaEstatisticasJogadores",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PenaltisDefendidos",
                table: "LigaEstatisticasJogadores");

            migrationBuilder.DropColumn(
                name: "PenaltisPerdidos",
                table: "LigaEstatisticasJogadores");
        }
    }
}
