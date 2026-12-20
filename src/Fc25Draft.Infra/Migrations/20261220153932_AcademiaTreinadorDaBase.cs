using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaTreinadorDaBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TreinadorBaseId",
                table: "Academias",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Academias_TreinadorBaseId",
                table: "Academias",
                column: "TreinadorBaseId");

            migrationBuilder.AddForeignKey(
                name: "FK_Academias_Treinadores_TreinadorBaseId",
                table: "Academias",
                column: "TreinadorBaseId",
                principalTable: "Treinadores",
                principalColumn: "TreinadorId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Academias_Treinadores_TreinadorBaseId",
                table: "Academias");

            migrationBuilder.DropIndex(
                name: "IX_Academias_TreinadorBaseId",
                table: "Academias");

            migrationBuilder.DropColumn(
                name: "TreinadorBaseId",
                table: "Academias");
        }
    }
}
