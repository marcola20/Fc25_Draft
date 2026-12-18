using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaDivisaoDaDupla : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PercentualProposto",
                table: "AcademiaConcessoes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PropostoEm",
                table: "AcademiaConcessoes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PropostoPorId",
                table: "AcademiaConcessoes",
                type: "uuid",
                nullable: true);

            // Divisão inicial da dupla nos custos: 50/50 (a do lance valeu só para o pagamento da concessão).
            migrationBuilder.Sql("""
                UPDATE "AcademiaConcessoes" SET "PercentualAdministrador" = 50
                WHERE "ParceiroId" IS NOT NULL AND "EncerradaEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PercentualProposto",
                table: "AcademiaConcessoes");

            migrationBuilder.DropColumn(
                name: "PropostoEm",
                table: "AcademiaConcessoes");

            migrationBuilder.DropColumn(
                name: "PropostoPorId",
                table: "AcademiaConcessoes");
        }
    }
}
