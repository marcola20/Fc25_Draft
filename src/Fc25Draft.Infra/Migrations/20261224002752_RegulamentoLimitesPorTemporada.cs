using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Regulamento de 2011 reescrito pelo que o site faz: limites por temporada (somando as duas janelas), o ADM
    /// pode liberar mais, as duas janelas, empréstimos, picks, Copa e suspensões. Os números saem da configuração
    /// gravada no banco. Só troca o texto que ainda fala "durante a janela": editado à mão depois, não mexe.
    /// </summary>
    public partial class RegulamentoLimitesPorTemporada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var conteudo = LerRecurso("Regulamentos.2011.html");

            migrationBuilder.Sql($"""
                UPDATE "Regulamentos"
                   SET "Conteudo" = replace(replace(replace(replace(replace($regulamento${conteudo}$regulamento$,
                         '[[MAX_TRANSFERENCIAS]]', COALESCE((SELECT "MaxTransfers" FROM "TransferConfigs" LIMIT 1), 5)::text),
                         '[[MAX_VENDAS_RAPIDAS]]', COALESCE((SELECT "MaxQuickSellPerWindow" FROM "TransferConfigs" LIMIT 1), 5)::text),
                         '[[MAX_EMPRESTIMOS]]', COALESCE((SELECT "MaxLoans" FROM "TransferConfigs" LIMIT 1), 3)::text),
                         '[[MIN_ELENCO]]', COALESCE((SELECT "MinRosterSize" FROM "TransferConfigs" LIMIT 1), 14)::text),
                         '[[MAX_ELENCO]]', COALESCE((SELECT "MaxRosterSize" FROM "TransferConfigs" LIMIT 1), 23)::text),
                       "AtualizadoEm" = now() at time zone 'utc'
                 WHERE "Temporada" = 2011
                   AND "Conteudo" LIKE '%durante a janela%';
                """);
        }

        private static string LerRecurso(string final)
        {
            var assembly = typeof(RegulamentoLimitesPorTemporada).Assembly;
            var nome = assembly.GetManifestResourceNames().First(n => n.EndsWith(final, StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(nome)!);
            return reader.ReadToEnd();
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O texto antigo não volta: o regulamento se edita em /admin/regulamento.
        }
    }
}
