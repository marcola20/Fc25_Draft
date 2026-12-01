using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// A Liga de Base passou a turno e returno (18 rodadas, quarta e domingo; decisão de 01/12/2026): o anúncio
    /// (AnuncioLigaDeBase) falava em turno único. Só troca os textos se ele ainda não foi enviado nem publicado.
    /// </summary>
    public partial class AnuncioLigaDeBaseReturno : Migration
    {
        private const string Id = "3c9d4e2a-7b1f-4a6c-8d2e-5f0a1b2c3d10";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "Anuncios"
                SET "Texto" = {Literal(Texto)}, "Explicacao" = {Literal(Explicacao)}, "Resumo" = {Literal(Resumo)},
                    "TextoSite" = {Literal(TextoSite)}, "AtualizadoEm" = now() AT TIME ZONE 'UTC'
                WHERE "AnuncioId" = '{Id}' AND "EnviadoEm" IS NULL AND "PublicadoEm" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os textos antigos (turno único) não voltam: a liga é de turno e returno.
        }

        private static string Literal(string texto) => "'" + texto.Replace("\r\n", "\n").Replace("'", "''") + "'";

        private const string Texto =
            """
            *Novidade: Liga de Base* 🌱

            Os jovens sem clube agora jogam uma liga própria, para todo mundo ver quem é quem antes do draft.

            São 10 times da Série B do PES: Atlético MG, Atlético Paranaense, Bahia, Brasiliense, Ceará, CRB, Criciúma, Fortaleza, Goiás e Vila Nova. Os elencos foram montados com *todos os sem clube de até 23 anos* (mais zagueiros e laterais de até 25), de 14 a 15 por time, equilibrados: a média dos titulares ficou igual em todos.

            *Como funciona*
            - Turno e returno: 18 rodadas, todos contra todos duas vezes, ao longo da temporada.
            - Duas rodadas por semana: *quarta e domingo* (estão no calendário da temporada).
            - Formações de 4 atrás (4-4-2, 4-3-3 ou 4-1-2-1-2); titular é o de maior overall.
            - Os jogos vão para o YouTube como *não listados*, na playlist da Liga de Base.

            *Para que serve*
            O draft é no começo da temporada que vem: a base desta temporada é a vitrine dele. Na página de cada jogador tem a aba *Liga de Base*, com jogos, gols, assistências, nota e o vídeo de cada jogo. No pré-draft e no draft, o resumo aparece embaixo do nome.

            *O que não muda*
            - Os jogadores continuam *sem clube* e vão ao draft normalmente.
            - Quem for contratado sai da base (os jogos dele continuam contando lá).
            - A Liga de Base não vale dinheiro, bolão, pacote do álbum, prêmio, ídolo nem Hall da Fama.

            Tabela e elencos: em *Liga* (escolha Liga de Base) e em *Clubes e Jogadores › Elencos*.
            """;

        private const string Explicacao =
            """
            Quem joga: os jogadores SEM CLUBE do site (não aposentados) até a idade do draft (23) e zagueiros/laterais até 25. Em 30/11/2026 eram 143 (134 sub-23 + 9 defensores de 24-25), em 7 times de 14 e 3 de 15.

            Montagem (Editor PES, botão "Liga de base…"): os 10 PRIMEIROS times da Série B do jogo (ordem da tela de seleção) viram a base. Formação escolhida pelo que o elenco tem de pontas e atacantes; titulares por papel, do mais escasso ao mais comum (primeiro quem é da posição, depois improviso); cada jogador vai para o time com menor soma; depois troca titulares do mesmo papel entre times até as médias ficarem iguais. Reservas: um goleiro por time e o resto para quem tem menos gente. A formação é copiada de um time do jogo que já usa ela. Quem estava nesses times sai: sem clube do site vai para os outros 10 da Série B (veteranos, ficam com 36 e sobra vaga para dispensas); jogador que só existe no jogo vai para Colômbia/Chile. Ao gravar, o editor manda o sorteio ao site (PUT /api/admin/pes/liga-base), que cria os times da base (sem dono, sem caixa, sem elenco no site), a "Liga de Base {temporada}" e o elenco de cada time.

            Calendário: TURNO E RETURNO (18 rodadas), quarta e domingo, a partir da primeira quarta depois da estreia da Série A (2011: de 02/12 a 31/01). Liga de base nova já nasce com as 18 rodadas ("Gerar Automático"); a que só tem o turno ganha o returno no botão "Gerar returno" (Admin › Liga › Rodadas), com o mando invertido. "Aplicar datas do calendário" marca as datas. As datas da base aparecem no /formato com cor própria.

            No site: Liga com divisão "Liga de Base". Não tem acesso/rebaixamento nem jogo extra: o campeão é o 1º pela ordem completa da tabela. A base fica fora de bolão, pacotes, premiação, prêmios de estatística, diretoria, ídolos, Hall da Fama, evolução da virada, prêmios da temporada, ranking de clubes, recordes, Plantão, destaques, carreira do jogador, sorteio da Copa, draft/picks e listas de times (filtro .SemBase()). Arte (seleção/resultados da rodada, hat-trick) também não sai para a base.

            Jogos: o Auto_PES21 grava na Série B do jogo; resultado vai com a série BASE (turno e returno não se confundem: o mando é diferente); YouTube sobe NÃO LISTADO, sem data, na playlist "Liga de Base | Tª Temporada | Eª Edição" (precisa existir no canal). A importação acha os jogadores pelo elenco da base.

            Jogador que assina com um clube do site: o Editor PES ("Conferir transferências") leva ele para o clube; o time da base fica com 13-14 (mínimo do jogo 12). Os números dele na base continuam (aba Liga de Base, riscado na aba Elencos).
            """;

        private const string Resumo =
            "Os jovens sem clube jogam uma liga própria de 10 times, em turno e returno, para todo mundo analisar antes do draft.";

        private const string TextoSite =
            """
            Os jovens *sem clube* agora jogam uma liga própria, a *Liga de Base*: uma vitrine para todo mundo ver quem é quem antes do draft.

            ## Quem joga
            - Todos os sem clube de até *23 anos* (a idade do draft), mais zagueiros e laterais de até 25 para fechar as defesas.
            - 10 times da Série B do PES: Atlético MG, Atlético Paranaense, Bahia, Brasiliense, Ceará, CRB, Criciúma, Fortaleza, Goiás e Vila Nova.
            - 14 ou 15 jogadores por time, montados para ficarem equilibrados: a média dos titulares é igual em todos.

            ## Como funciona
            - *Turno e returno*: 18 rodadas, todos contra todos duas vezes, ao longo da temporada.
            - Duas rodadas por semana, *quarta e domingo*, já marcadas no calendário da temporada.
            - Formações de 4 atrás (4-4-2, 4-3-3 ou 4-1-2-1-2), com o titular sendo o de maior overall em cada posição.
            - Os jogos vão para o YouTube como *não listados*, na playlist da Liga de Base.
            - O campeão é o 1º da tabela, sem jogo extra.

            ## Onde ver
            - *Liga*: escolha "Liga de Base" para ver tabela, rodadas, estatísticas e a aba *Elencos*.
            - *Clubes e Jogadores › Elencos*: os times da base aparecem separados dos clubes.
            - *Página do jogador*: a aba *Liga de Base* mostra jogos, gols, assistências, nota e o vídeo de cada jogo.
            - *Pré-draft e draft*: o resumo da base aparece embaixo do nome do jogador.

            > Exemplo: no pré-draft, embaixo do nome aparece "Base · Bahia · 5J 3G 1A · nota 7,10 · ▶ 4". Um toque leva aos jogos e aos vídeos dele.

            ## O que não muda
            - Os jogadores continuam *sem clube* e vão ao draft normalmente (o draft é no começo da temporada que vem).
            - Quem for contratado sai da base, mas os jogos dele lá continuam contando.
            - A Liga de Base *não vale* dinheiro, bolão, pacote do álbum, prêmio, ídolo nem Hall da Fama.
            """;
    }
}
