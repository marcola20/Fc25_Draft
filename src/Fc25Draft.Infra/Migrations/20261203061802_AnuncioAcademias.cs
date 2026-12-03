using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Anúncio do CBFV Academy System. Entra como rascunho: nem enviado no grupo nem publicado no site;
    /// quem decide é o admin em /admin/anuncios.
    /// </summary>
    public partial class AnuncioAcademias : Migration
    {
        private const string Id = "6a1e2f3b-4c5d-4e7f-9a0b-1c2d3e4f5a12";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var criadoEm = new DateTime(2026, 12, 3, 6, 20, 0);

            migrationBuilder.InsertData(
                table: "Anuncios",
                columns: new[]
                {
                    "AnuncioId", "Grupo", "Titulo", "Texto", "Explicacao", "Resumo", "TextoSite",
                    "Ordem", "EnviadoEm", "PublicadoEm", "CriadoEm", "AtualizadoEm"
                },
                values: new object[]
                {
                    Guid.Parse(Id), "Novidades já valendo", "Academias da CBFV",
                    Normalizar(Texto), Normalizar(Explicacao), Resumo, Normalizar(TextoSite),
                    12, null, null, criadoEm, criadoEm
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(table: "Anuncios", keyColumn: "AnuncioId", keyValue: Guid.Parse(Id));
        }

        private static string Normalizar(string texto) => texto.Replace("\r\n", "\n");

        private const string Texto =
            """
            *Novidade: Academias da CBFV* 🎓

            Os 10 times da Liga de Base vão virar *academias*. Cada uma vai ter um clube administrando, com caixa próprio, e ganha dinheiro quando revela jogador.

            *Calendário*
            - Agora: a 1ª Liga de Base segue normal até o fim das 9 rodadas.
            - Meio da temporada: *leilão das concessões*, para decidir quem administra cada academia.
            - Começo da temporada que vem: *draft*, como sempre.

            *As academias*
            - Elite (18 vagas): Goiás e Bahia. Lance de 35 a 45 mi, manutenção de 2 mi por temporada.
            - Nacional (16 vagas): Criciúma, Vila Nova e CRB. Lance de 22 a 32 mi, manutenção de 1,5 mi.
            - Regional (14 vagas): Atlético PR, Atlético MG, Fortaleza, Ceará e Brasiliense. Lance de 12 a 22 mi, manutenção de 1 mi.

            *O leilão da concessão*
            - Lance fechado; vence o maior. A concessão vale *3 temporadas*.
            - Dá para entrar com um *parceiro investidor* (outro clube), dividindo o custo pela porcentagem combinada.
            - A *influência* do clube (caixa + reputação) dá de 5% a 25% de desconto no pagamento. No empate, ganha quem tem mais influência.
            - É preciso ter no caixa o valor com desconto + a 1ª manutenção.
            - Cada clube administra uma academia só e é parceiro de, no máximo, outra.

            *Como a academia ganha dinheiro* (vai para o caixa dela, não dos donos)
            - Draft: a liga paga *15%* do valor do atleta escolhido. O clube que escolhe não paga nada.
            - Leilão de atleta: *50%* do valor para a academia e 50% para os clubes donos.
            - *10%* da 1ª transferência entre clubes de quem saiu dela.
            - Campeã da Liga de Base: *2 mi*.
            O caixa paga a manutenção e os departamentos; o que faltar, os donos completam. Saldo parado na virada paga imposto (Elite 20%, Nacional 15%, Regional 10%).

            *O que o administrador faz*
            - Compra *departamentos* (Centro de Treinamento, Desenvolvimento Técnico, Preparação Física, Análise de Desempenho e Scout), que dão evolução aos atletas na virada.
            - Usa o *scout* para ver o potencial dos atletas e *indica* jovens sem clube para a CBFV aprovar.
            - Ganha *reputação* quando a academia revela jogador (Série A ou B, overall 80/85, seleção da Liga de Base, título da base). Ela soma na influência do leilão seguinte.

            *O que não muda*
            - Os atletas continuam sem clube e vão ao draft de graça.

            Tudo na página *Academias* (Clubes e Jogadores).
            """;

        private const string Explicacao =
            """
            Calendário combinado em 03/12/2026: termina a 1ª Liga de Base (9 rodadas, turno único); no meio da temporada, leilão das concessões; no começo da temporada seguinte, o draft (atleta de academia escolhido rende 15% do valor no site ao caixa da academia, pago pela liga).

            Montagem (Admin → Academias): "Criar as academias" (as 10, uma por time da base, com a categoria padrão; dá para mudar categoria e vagas e salvar); em cada uma, "Lotar jogadores sem clube" → marcar → "Lotar como atletas" (15–23) ou "Marcar como complementos" (24–25, até 4); "Calcular influência" da temporada (congela no 1º lance); "Abrir leilão" em cada academia; os clubes dão lance em /academias (parceiro confirma); "encerrar" cada leilão quando quiser.

            Leilão: a concessão começa na temporada do leilão e vai 3 temporadas (leilão no meio de 2011 → 2011–2013); a 1ª manutenção é cobrada quando o leilão fecha. Influência = (índice de reputação + índice de caixa) ÷ 2; a reputação é a da temporada anterior (no 1º leilão ninguém tem, então pesa o caixa). Desconto: até 20 → 5%, 21–40 → 10%, 41–60 → 15%, 61–80 → 20%, 81+ → 25%. Empate no lance → mais influência → rodada final (os empatados mudam o lance) → sorteio.

            Dinheiro: draft 15% do valor no site (liga paga); leilão de atleta 50% academia / 50% donos (solo: tudo ao administrador; dupla: metade para cada); 10% da 1ª transferência entre clubes (venda: o vendedor paga sobre o valor; troca: quem recebe paga sobre o valor no site); campeã da Liga de Base 2 mi. Manutenção sai do caixa da academia; o que faltar, os donos pela porcentagem; o que nem eles cobrirem vira dívida (aviso; dívida bloqueia departamentos e renovação; admin quita ou perdoa). Imposto na virada sobre o saldo parado: Elite 20%, Nacional 15%, Regional 10% (sai da economia).

            Departamentos (Nível II / III): Centro de Treinamento 2/4 mi, Desenvolvimento Técnico 1,5/3 mi, Preparação Física 1,5/3 mi, Análise de Desempenho 1/2 mi, Observação e Captação (scout) 1,5/3 mi. PD é distribuído pelo admin em Admin → Academias → PD, uma vez por temporada, na virada, e vai para o Editor PES como evolução.

            Reputação (PR, para o administrador): atleta para a Série A +10, Série B +6, seleção da temporada da Liga de Base +5 (automática), overall 80 +5, 85 +10, negociado por mais de 8 mi +5, academia campeã +10, vice +5.

            PENDENTE (decidido deixar para depois da 1ª Liga de Base): o elenco dos times da base no jogo ainda vem do sorteio do Editor PES e não acompanha os atletas das academias do site.
            """;

        private const string Resumo =
            "Os 10 times da Liga de Base viram academias com dono, caixa próprio e leilão de concessão no meio da temporada.";

        private const string TextoSite =
            """
            Os 10 times da Liga de Base vão virar *academias*. Cada uma terá um clube administrando, com *caixa próprio*, e ganha dinheiro quando revela jogador.

            ## Calendário
            1. Agora: a 1ª Liga de Base segue normal até o fim das 9 rodadas.
            2. Meio da temporada: *leilão das concessões*, para decidir quem administra cada academia.
            3. Começo da temporada que vem: *draft*, como sempre.

            ## As academias
            - *Elite* (18 vagas): Goiás e Bahia. Lance de 35 a 45 mi, manutenção de 2 mi por temporada.
            - *Nacional* (16 vagas): Criciúma, Vila Nova e CRB. Lance de 22 a 32 mi, manutenção de 1,5 mi.
            - *Regional* (14 vagas): Atlético PR, Atlético MG, Fortaleza, Ceará e Brasiliense. Lance de 12 a 22 mi, manutenção de 1 mi.

            ## O leilão da concessão
            - Lance fechado; vence o maior. A concessão vale *3 temporadas*.
            - Dá para entrar com um *parceiro investidor* (outro clube), dividindo o custo pela porcentagem combinada.
            - A *influência* do clube (caixa + reputação) dá de 5% a 25% de desconto no pagamento. No empate, ganha quem tem mais influência.
            - É preciso ter no caixa o valor com desconto + a 1ª manutenção.
            - Cada clube administra uma academia só e é parceiro de, no máximo, outra.

            > Exemplo: lance de 30 mi numa academia Nacional com 15% de desconto. O clube paga 25,5 mi e precisa ter 27 mi no caixa (25,5 + 1,5 da 1ª manutenção).

            ## Como a academia ganha dinheiro
            - *Draft*: a liga paga 15% do valor do atleta escolhido. O clube que escolhe não paga nada.
            - *Leilão de atleta*: 50% do valor para a academia e 50% para os clubes donos.
            - *Transferência*: 10% da 1ª transferência entre clubes de quem saiu dela.
            - *Campeã da Liga de Base*: 2 mi.

            O dinheiro vai para o caixa da academia, não dos donos. Ele paga a manutenção e os departamentos; o que faltar, os donos completam. O saldo parado na virada paga imposto (Elite 20%, Nacional 15%, Regional 10%).

            ## O que o administrador faz
            - Compra *departamentos* (Centro de Treinamento, Desenvolvimento Técnico, Preparação Física, Análise de Desempenho e Scout), que dão evolução aos atletas na virada.
            - Usa o *scout* para ver o potencial dos atletas e *indica* jovens sem clube para a CBFV aprovar.
            - Ganha *reputação* quando a academia revela jogador: Série A ou B, overall 80/85, seleção da Liga de Base, título da base. A reputação soma na influência do leilão seguinte.

            ## O que não muda
            - Os atletas continuam *sem clube* e vão ao draft de graça.
            - Tudo fica na página *Academias*, em Clubes e Jogadores.
            """;
    }
}
