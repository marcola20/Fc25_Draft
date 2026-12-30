using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <summary>
    /// Anúncio da entrevista coletiva. Entra como rascunho: nem enviado no grupo nem publicado no site;
    /// quem decide é o admin em /admin/anuncios.
    /// </summary>
    public partial class AnuncioEntrevistaColetiva : Migration
    {
        private const string Id = "7c3d9e2a-5b1f-4a6c-8d0e-2f3a4b5c6d14";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var criadoEm = new DateTime(2026, 12, 30, 15, 0, 0);

            migrationBuilder.InsertData(
                table: "Anuncios",
                columns: new[]
                {
                    "AnuncioId", "Grupo", "Titulo", "Texto", "Explicacao", "Resumo", "TextoSite",
                    "Ordem", "EnviadoEm", "PublicadoEm", "CriadoEm", "AtualizadoEm"
                },
                values: new object[]
                {
                    Guid.Parse(Id), "Novidades já valendo", "Entrevista coletiva",
                    Normalizar(Texto), Normalizar(Explicacao), Resumo, Normalizar(TextoSite),
                    14, null, null, criadoEm, criadoEm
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
            *Novidade: entrevista coletiva* 🎙️

            Acabou o jogo, a imprensa quer falar com você. O site faz *até 3 perguntas* sobre o que aconteceu: a virada, o hat-trick, o reforço caro que foi mal, a briga pelo título, o clássico que vem aí…

            *Como funciona*
            - A coletiva abre poucos minutos depois do jogo, para os dois clubes.
            - Responde o técnico *ou* o auxiliar, em até *48 horas*.
            - Dá para escolher uma resposta pronta ou escrever a sua.

            *O que você ganha*
            - *+5 de confiança da diretoria* por coletiva respondida.
            - Sua frase sai no Plantão e na página do jogo.
            - Todo mundo vota na *frase da rodada*, e quem falou a mais votada leva *1 pacote do álbum*. Não vale votar no próprio clube.

            Quem não responder não perde nada. Só vai sair no Plantão que não quis falar com a imprensa 🤐

            Vale provocar o rival, mas na esportiva. Resposta que passar do ponto sai do ar.

            É no menu *Clubes e Jogadores > Entrevista Coletiva*, e na Minha Área quando tiver uma esperando você.
            """;

        private const string Resumo =
            "Depois do jogo, a imprensa quer falar com você: responda, ganhe +5 de confiança da diretoria e concorra à frase da rodada.";

        private const string TextoSite =
            """
            Acabou o jogo, a imprensa quer falar com você. O site faz *até 3 perguntas* sobre o que aconteceu em campo, com os seus jogadores e na temporada.

            ## Como funciona
            1. A coletiva abre poucos minutos depois do fim do jogo, para os dois clubes. O aviso chega no sino e na Minha Área.
            2. O técnico *ou* o auxiliar responde, em até *48 horas*. É uma coletiva por clube em cada jogo.
            3. Em cada pergunta, escolha uma resposta pronta ou escreva a sua, com até 200 letras.
            4. Depois de enviar, não dá para mudar.

            > Exemplo: você é o 3º, está a 2 pontos do líder e faltam 3 rodadas. A imprensa vai querer saber se dá para buscar o título. No começo do campeonato, essa pergunta não aparece.

            ## O que você ganha
            - *+5 de confiança da diretoria* por coletiva respondida, até o máximo de 100. Isso não conta para cumprir ultimato: ultimato se cumpre em campo.
            - Sua frase sai no Plantão e na janela do jogo.
            - A frase mais votada da rodada dá *1 pacote do álbum* a quem falou.

            ## Frase da rodada
            - Votam os técnicos e os auxiliares, um voto por pessoa em cada rodada. Dá para trocar o voto até fechar.
            - Não vale votar em frase do próprio clube.
            - A votação fecha 24 horas depois da última coletiva da rodada. Se empatar, ganha quem falou primeiro.

            ## E quem não responde?
            Não perde nada. Só sai no Plantão que não quis falar com a imprensa.

            Provocar o rival faz parte, na esportiva. Resposta que passar do ponto sai do ar.

            Para responder e votar: menu *Clubes e Jogadores > Entrevista Coletiva*.
            """;

        private const string Explicacao =
            """
            Entrevista coletiva em /coletiva desde 30/12/2026. Vale para jogos encerrados depois que a novidade entrou no ar, em todas as competições menos a Liga de Base; W.O. não tem coletiva.

            Perguntas: até 3 por jogo, montadas pelo site (sem IA) com o placar, os gols, as notas, a tabela, a Copa, a meta da diretoria e o próximo jogo. Pergunta de título ou de acesso só a partir da metade do campeonato; a de título também exige pelo menos 15% de chance na conta da Reta final. O banco de perguntas é editado em /admin/coletiva.

            Resposta: técnico ou auxiliar, uma coletiva por clube em cada jogo, prazo de 48 horas, resposta pronta ou própria (até 200 letras), sem edição depois. Se o placar for corrigido antes da resposta, as perguntas são refeitas.

            Ganho: +5 de confiança da diretoria por coletiva respondida (teto de 100). Não conta para cumprir nem encerra ultimato. Quem não responde não perde confiança. O valor e o prazo são ajustáveis pelo admin.

            Frase da rodada: um voto por pessoa em cada rodada, só técnicos e auxiliares com clube, nunca em frase do próprio clube; o voto pode ser trocado até fechar. Fecha 24 horas depois da última coletiva da rodada (respondida ou vencida), esperando os jogos que faltam por até 7 dias. Empate: quem respondeu primeiro. Prêmio: 1 pacote do álbum. Sem votos, ninguém ganha.

            O admin pode tirar uma resposta do ar; a confiança de quem respondeu não muda.
            """;
    }
}
