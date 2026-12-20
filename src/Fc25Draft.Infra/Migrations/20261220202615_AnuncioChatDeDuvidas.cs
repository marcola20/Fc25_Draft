using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Anúncio do chat de dúvidas, avisando que está em teste. Entra como rascunho: nem enviado no grupo
    /// nem publicado no site; quem decide é o admin em /admin/anuncios.
    /// </summary>
    public partial class AnuncioChatDeDuvidas : Migration
    {
        private const string Id = "7c3d9e2a-5b1f-4a6c-8d0e-2f3a4b5c6d13";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var criadoEm = new DateTime(2026, 12, 20, 20, 30, 0);

            migrationBuilder.InsertData(
                table: "Anuncios",
                columns: new[]
                {
                    "AnuncioId", "Grupo", "Titulo", "Texto", "Explicacao", "Resumo", "TextoSite",
                    "Ordem", "EnviadoEm", "PublicadoEm", "CriadoEm", "AtualizadoEm"
                },
                values: new object[]
                {
                    Guid.Parse(Id), "Novidades já valendo", "Chat de dúvidas (em teste)",
                    Normalizar(Texto), Normalizar(Explicacao), Resumo, Normalizar(TextoSite),
                    13, null, null, criadoEm, criadoEm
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
            *Novidade: chat de dúvidas da CBFV* 💬 _(em teste)_

            Agora o site tem um *balão no canto da tela* para tirar dúvidas sobre a liga. Ele aparece em todas as páginas para quem entrou com o token.

            *O que dá para perguntar*
            - Regras: regulamento, mercado, draft, academias, bolão, Copa…
            - Dados de agora: calendário, seu próximo jogo, valor de um jogador, tabela e o caixa do *seu* clube.

            *Como ele responde*
            - Pergunta que já foi feita sai na hora.
            - Pergunta nova, a IA responde lendo o regulamento, o Manual do Técnico e os anúncios, e mostra de onde tirou.
            - Se os textos não têm a resposta, a pergunta vai para a CBFV e a resposta aparece depois no próprio chat.
            - Cada técnico tem até 20 perguntas novas por dia.

            ⚠️ *Está em fase de testes*
            Ele pode dar resposta errada, sem sentido ou até apresentar algum bug. Quando isso acontecer:
            1. Clique no 👎 embaixo da resposta. Ela sai de uso e vai para a CBFV refazer.
            2. Me avise aqui no grupo, com um print se puder.

            Na dúvida, vale sempre o que está escrito no regulamento e nos anúncios.
            """;

        private const string Resumo =
            "Um balão no canto do site tira dúvidas sobre as regras da liga. Está em teste: pode errar, e quando errar, avise.";

        private const string TextoSite =
            """
            O site tem um *balão no canto da tela* para tirar dúvidas sobre a liga. Ele aparece em todas as páginas para quem entrou com o token.

            ## O que dá para perguntar
            - *Regras*: regulamento, mercado, draft, academias, bolão, Copa…
            - *Dados de agora*: calendário, seu próximo jogo, valor de um jogador, tabela e o caixa do *seu* clube. O caixa de outro clube o chat não mostra.

            ## Como ele responde
            - Pergunta que já foi feita sai na hora.
            - Pergunta nova, a IA responde lendo o regulamento, o Manual do Técnico e os anúncios, e mostra de onde tirou.
            - Se os textos não têm a resposta, a pergunta vai para a CBFV e a resposta aparece depois no próprio chat, com um aviso no balão.
            - Cada técnico tem até *20 perguntas novas por dia*. Pergunta que já tem resposta guardada não conta.

            ## Está em fase de testes
            O chat pode dar resposta errada, sem sentido ou até apresentar algum bug. Quando isso acontecer:
            1. Clique no 👎 embaixo da resposta. Ela sai de uso e vai para a CBFV refazer.
            2. Avise o Marcola no grupo, com um print se puder.

            > Na dúvida, vale sempre o que está escrito no regulamento e nos anúncios, não o que o chat disse.
            """;

        private const string Explicacao =
            """
            Chat de dúvidas em fase de testes desde 20/12/2026. Pode dar resposta errada, sem sentido ou apresentar bug; quem achar um erro deve clicar no 👎 da resposta (ela sai de uso e vai para a fila da CBFV) e avisar o Marcola no grupo, de preferência com print. Vale sempre o regulamento e os anúncios, nunca o que o chat disse.

            Funcionamento: só para quem entrou com token; balão em todas as páginas. Pergunta repetida ou de sentido parecido sai da memória, sem IA. Pergunta nova é respondida pela IA (Gemini) lendo os trechos do regulamento da temporada, do Manual do Técnico e dos anúncios publicados ou enviados; quando dois textos se contradizem, vale o mais novo. Se os textos não respondem, ou a IA está fora do ar ou no limite, a pergunta vai para a fila e a CBFV responde depois; a resposta aparece no chat com um aviso no balão. Limite: 20 perguntas novas (que usam a IA) por técnico por dia; respostas da memória não contam.

            Dados de agora: calendário, meu próximo jogo, valor de jogador, tabela (Série A, Série B, Copa, Liga de Base) e meu caixa. O caixa é só o do clube de quem pergunta; o de outro clube o chat não mostra. Respostas com dado de agora não ficam guardadas.

            Quando um anúncio ou o regulamento muda, as respostas que usavam aquele texto saem de uso e voltam para a fila.
            """;
    }
}
