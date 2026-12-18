using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AcademiaConcessaoSemPrazo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A concessão passou a não ter prazo: as que estão valendo ficam até alguém comprar (revenda) ou a CBFV encerrar.
            migrationBuilder.Sql("""
                UPDATE "AcademiaConcessoes" SET "TemporadaFim" = 9999 WHERE "EncerradaEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
