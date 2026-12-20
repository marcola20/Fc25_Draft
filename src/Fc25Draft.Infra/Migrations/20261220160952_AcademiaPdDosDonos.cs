using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaPdDosDonos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DonosAtributoEspecial",
                table: "AcademiaPdAtletas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DonosConfirmadoEm",
                table: "AcademiaPdAtletas",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DonosLivres",
                table: "AcademiaPdAtletas",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DonosPropostoEm",
                table: "AcademiaPdAtletas",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DonosPropostoPorId",
                table: "AcademiaPdAtletas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "JuntadoEm",
                table: "AcademiaPdAtletas",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AcademiaPdPrazos",
                columns: table => new
                {
                    Temporada = table.Column<int>(type: "integer", nullable: false),
                    FechaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    MarcadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademiaPdPrazos", x => x.Temporada);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademiaPdPrazos");

            migrationBuilder.DropColumn(
                name: "DonosAtributoEspecial",
                table: "AcademiaPdAtletas");

            migrationBuilder.DropColumn(
                name: "DonosConfirmadoEm",
                table: "AcademiaPdAtletas");

            migrationBuilder.DropColumn(
                name: "DonosLivres",
                table: "AcademiaPdAtletas");

            migrationBuilder.DropColumn(
                name: "DonosPropostoEm",
                table: "AcademiaPdAtletas");

            migrationBuilder.DropColumn(
                name: "DonosPropostoPorId",
                table: "AcademiaPdAtletas");

            migrationBuilder.DropColumn(
                name: "JuntadoEm",
                table: "AcademiaPdAtletas");
        }
    }
}
