using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaLeilaoComRelogio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaEm",
                table: "AcademiaLeiloes",
                type: "timestamp without time zone",
                nullable: true);

            // Os leilões de concessão que já estão abertos fecham em 18/12/2026 às 16:00 de Brasília (19:00 UTC).
            migrationBuilder.Sql("""
                UPDATE "AcademiaLeiloes" SET "FechaEm" = TIMESTAMP '2026-12-18 19:00:00' WHERE "Status" = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FechaEm",
                table: "AcademiaLeiloes");
        }
    }
}
