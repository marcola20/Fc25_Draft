namespace Fc25Draft.Core.Utilities;

/// <summary>Em que o jogador treina na semana.</summary>
public enum FocoDoTreino : short
{
    Finalizacao = 1,
    Passe = 2,
    Defesa = 3,
    Fisico = 4,
    Goleiro = 5,
    Tecnica = 6
}

/// <summary>
/// Treino da semana: o time escolhe até 3 jovens do elenco e o foco de cada um; quando a semana fecha (sábado à
/// meia-noite, Brasília), cada um ganha +1 em um atributo do foco, que vai para o Editor PES como a venda rápida.
/// </summary>
public static class TreinoCriterios
{
    public const int JogadoresPorSemana = 3;

    /// <summary>Treina quem tem até essa idade...</summary>
    public const int IdadeMaxima = 25;

    /// <summary>... e até esse overall. Passou disso, se formou: sai do treino.</summary>
    public const int OverallMaximo = 85;

    /// <summary>Quanto o atributo sobe por semana de treino.</summary>
    public const int GanhoPorSemana = 1;

    /// <summary>A mais para quem entrou em campo pelo clube na semana (titular ou do banco, fora a liga de base).</summary>
    public const int ExtraPorJogar = 1;

    /// <summary>
    /// Jogo do time na semana ainda sem resultado quando o treino acontece: o +1 de quem jogou espera o resultado até
    /// esses dias depois que a semana fechou; passou disso, vale o que já tem resultado.
    /// </summary>
    public const int DiasEsperandoJogo = 7;

    /// <summary>A partir desse dia da semana (sexta ao meio-dia), quem não montou o treino recebe o lembrete.</summary>
    public const DayOfWeek DiaDoLembrete = DayOfWeek.Friday;
    public const int HoraDoLembrete = 12;

    /// <summary>Os atributos de cada foco, pelos nomes de <see cref="AtributosPes.Todos"/>.</summary>
    public static readonly IReadOnlyDictionary<FocoDoTreino, IReadOnlyList<string>> Atributos =
        new Dictionary<FocoDoTreino, IReadOnlyList<string>>
        {
            [FocoDoTreino.Finalizacao] = ["Finalização", "Força do Chute", "Cabeceio", "Talento Ofensivo"],
            [FocoDoTreino.Passe] = ["Passe Rasteiro", "Passe Alto", "Curva", "Bola Parada"],
            [FocoDoTreino.Tecnica] = ["Controle de Bola", "Drible", "Condução Firme"],
            [FocoDoTreino.Defesa] = ["Talento Defensivo", "Desarme", "Agressividade"],
            [FocoDoTreino.Fisico] = ["Velocidade", "Aceleração", "Impulsão", "Contato Físico", "Equilíbrio", "Resistência"],
            [FocoDoTreino.Goleiro] = ["Talento de Goleiro", "Firmeza", "Afastamento", "Reflexos", "Alcance"],
        };
}

/// <summary>
/// Padrinho: um veterano do elenco adota um jovem da mesma posição (um par por time por temporada). O afilhado rende
/// mais no treino da semana; o padrinho, que se sente útil, cai menos na evolução da virada.
/// </summary>
public static class PadrinhoCriterios
{
    /// <summary>Padrinho tem pelo menos essa idade.</summary>
    public const int IdadeMinima = 30;

    /// <summary>Quanto o afilhado ganha a mais em cada semana que treina (além do +1 do treino).</summary>
    public const int ExtraNoTreino = 1;

    /// <summary>Semanas de treino do afilhado (com o padrinho) para o padrinho ganhar o bônus da virada.</summary>
    public const int TreinosParaOBonus = 4;

    /// <summary>Pontos a mais na evolução da virada para o padrinho (dentro dos limites de sempre).</summary>
    public const int BonusNaVirada = 1;
}

public static class TreinoDaSemana
{
    public static string Emoji(FocoDoTreino foco) => foco switch
    {
        FocoDoTreino.Finalizacao => "⚽",
        FocoDoTreino.Passe => "🎯",
        FocoDoTreino.Tecnica => "🪄",
        FocoDoTreino.Defesa => "🛡️",
        FocoDoTreino.Fisico => "💨",
        _ => "🧤"
    };

    public static string Nome(FocoDoTreino foco) => foco switch
    {
        FocoDoTreino.Finalizacao => "Finalização",
        FocoDoTreino.Passe => "Passe",
        FocoDoTreino.Tecnica => "Técnica",
        FocoDoTreino.Defesa => "Defesa",
        FocoDoTreino.Fisico => "Físico",
        _ => "Goleiro"
    };

    /// <summary>Os focos que o jogador pode treinar: goleiro treina goleiro e físico; os outros, o resto.</summary>
    public static IReadOnlyList<FocoDoTreino> Focos(bool goleiro) => goleiro
        ? [FocoDoTreino.Goleiro, FocoDoTreino.Fisico]
        : [FocoDoTreino.Finalizacao, FocoDoTreino.Passe, FocoDoTreino.Tecnica, FocoDoTreino.Defesa, FocoDoTreino.Fisico];

    /// <summary>Por que ele não pode treinar (nulo = pode).</summary>
    /// <param name="idadeMaxima">Com treinador da base, maior que <see cref="TreinoCriterios.IdadeMaxima"/>.</param>
    public static string? PorQueNaoTreina(int? idade, int overall, bool temAtributosDoJogo, bool emprestado,
        int idadeMaxima = TreinoCriterios.IdadeMaxima)
    {
        if (emprestado) return "emprestado: quem treina é o dono";
        if (!temAtributosDoJogo) return "sem atributos do jogo no site";
        if (idade is not int i || i > idadeMaxima) return $"mais de {idadeMaxima} anos";
        if (overall > TreinoCriterios.OverallMaximo) return $"overall acima de {TreinoCriterios.OverallMaximo}";
        return null;
    }

    /// <summary>
    /// Primeira semana de domingo a sábado (decisão de 28/12/2026: jogo de terça às vezes é feito no domingo, e o
    /// treino precisa já ter acontecido). Antes ia de segunda a domingo; a de 28/12 foi a da troca, com 6 dias.
    /// </summary>
    private static readonly DateTime PrimeiroDomingo = new(2027, 1, 3);

    /// <summary>
    /// Primeiro dia (Brasília) da semana de <paramref name="agoraBrasilia"/>: domingo, ou segunda nas semanas de antes
    /// de <see cref="PrimeiroDomingo"/>.
    /// </summary>
    public static DateTime Semana(DateTime agoraBrasilia)
    {
        var dia = agoraBrasilia.Date;
        var desdeOInicio = dia >= PrimeiroDomingo ? (int)dia.DayOfWeek : ((int)dia.DayOfWeek + 6) % 7;
        return dia.AddDays(-desdeOInicio);
    }

    /// <summary>Quando a semana fecha e o treino acontece: domingo seguinte, 0h de Brasília.</summary>
    public static DateTime FechaEm(DateTime semana)
    {
        var fim = semana.AddDays(7);
        return semana < PrimeiroDomingo && fim > PrimeiroDomingo ? PrimeiroDomingo : fim;
    }

    /// <summary>A semana antes de <paramref name="semana"/> (não é sempre 7 dias: a da troca teve 6).</summary>
    public static DateTime Anterior(DateTime semana) => Semana(semana.AddDays(-1));

    /// <summary>
    /// Qual atributo do foco sobe (índice em <see cref="AtributosPes.Todos"/>), em rodízio entre os que ainda não estão
    /// no máximo: primeiro os que nunca subiram no treino, do que mais pesa no overall da posição dele (a fórmula do
    /// PES) para o que menos; depois, o que está há mais tempo sem subir. Empate é sorteado por jogador e semana. Nulo
    /// se estão todos no máximo.
    /// </summary>
    /// <param name="jaSubiram">Atributos que já subiram no treino dele, do mais antigo para o mais novo (repete).</param>
    public static int? AtributoQueSobe(FocoDoTreino foco, IReadOnlyList<int> valores, int posicaoPes, int? peUso,
        int? pePrecisao, int playerId, DateTime semana, IReadOnlyList<string> jaSubiram)
    {
        var nomes = TreinoCriterios.Atributos[foco];
        var candidatos = AtributosPes.Todos
            .Select((a, i) => (a.Nome, Indice: i))
            .Where(a => nomes.Contains(a.Nome) && valores[a.Indice] < AtributosPes.Maximo)
            .Select(a => a.Indice)
            .ToList();
        if (candidatos.Count == 0) return null;

        // -1 = nunca subiu; senão, quanto menor, há mais tempo.
        var ultimaVez = candidatos.ToDictionary(i => i, i => jaSubiram.ToList().LastIndexOf(AtributosPes.Todos[i].Nome));
        var vez = ultimaVez.Values.Min();
        candidatos = candidatos.Where(i => ultimaVez[i] == vez).ToList();

        double Com(int indice)
        {
            var v = valores.ToArray();
            v[indice]++;
            return OverallPes.Calcular(v, posicaoPes, peUso, pePrecisao);
        }

        var ganhos = candidatos.Select(i => (Indice: i, Overall: Com(i))).ToList();
        var melhor = ganhos.Max(g => g.Overall);
        var empatados = ganhos.Where(g => melhor - g.Overall < 1e-9).Select(g => g.Indice).ToList();
        var sorteio = new Random(unchecked(semana.DayNumber() * 7_919 + playerId * 15_485_863));
        return empatados[sorteio.Next(empatados.Count)];
    }

    private static int DayNumber(this DateTime d) => DateOnly.FromDateTime(d).DayNumber;
}
