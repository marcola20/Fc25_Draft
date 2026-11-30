using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class MedicoesNavegador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MedicoesNavegador",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Quando = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Pagina = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Metrica = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Valor = table.Column<double>(type: "double precision", nullable: false),
                    Aparelho = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Rede = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicoesNavegador", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicoesNavegador_Quando",
                table: "MedicoesNavegador",
                column: "Quando");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MedicoesNavegador");
        }
    }
}
