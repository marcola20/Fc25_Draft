using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaAuxiliarDaBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AuxiliarBaseId",
                table: "Academias",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Academias_AuxiliarBaseId",
                table: "Academias",
                column: "AuxiliarBaseId");

            migrationBuilder.AddForeignKey(
                name: "FK_Academias_Treinadores_AuxiliarBaseId",
                table: "Academias",
                column: "AuxiliarBaseId",
                principalTable: "Treinadores",
                principalColumn: "TreinadorId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Academias_Treinadores_AuxiliarBaseId",
                table: "Academias");

            migrationBuilder.DropIndex(
                name: "IX_Academias_AuxiliarBaseId",
                table: "Academias");

            migrationBuilder.DropColumn(
                name: "AuxiliarBaseId",
                table: "Academias");
        }
    }
}
