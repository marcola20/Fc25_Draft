using System.Globalization;
using System.Text.RegularExpressions;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// O que aconteceu para a imprensa perguntar. O número é gravado no banco: não reaproveitar.
/// </summary>
public enum SituacaoColetiva
{
    // O jogo (1 a 99)
    Venceu = 1,
    Empatou = 2,
    Perdeu = 3,
    Goleou = 4,
    FoiGoleado = 5,
    Virou = 6,
    SofreuVirada = 7,
    VenceuNoFim = 8,
    VenceuMaisForte = 9,
    PerdeuParaMaisFraco = 10,
    SemGols = 11,
    VenceuClassico = 12,
    PerdeuClassico = 13,

    // Os jogadores (100 a 199)
    HatTrick = 100,
    Expulsao = 101,
    ReforcoBem = 102,
    ReforcoMal = 103,
    JovemBem = 104,
    CraqueDoJogo = 105,
    JogadorMal = 106,

    // A temporada (200 a 299)
    TituloGarantido = 200,
    LiderNaRetaFinal = 201,
    BrigaPeloTitulo = 202,
    LiderNoComeco = 203,
    AcessoGarantido = 204,
    BrigaPeloAcesso = 205,
    ZonaDePerigo = 206,
    RebaixamentoConfirmado = 207,
    AbaixoDaMeta = 208,
    AcimaDaMeta = 209,
    CargoEmRisco = 210,
    SequenciaDeVitorias = 211,
    SequenciaDeDerrotas = 212,
    SemVencer = 213,
    Invicto = 214,
    CopaCampeao = 215,
    CopaVice = 216,
    CopaAvancou = 217,
    CopaEliminado = 218,
    CopaEntreOsQuatro = 219,
    CopaForaDosDoze = 220,
    VemClassico = 221,
    VemLider = 222
}

public enum GrupoColetiva
{
    Jogo = 0,
    Jogador = 1,
    Temporada = 2
}

/// <summary>Uma situação que aconteceu, com o que a pergunta precisa além do básico do jogo.</summary>
public record OcorrenciaColetiva(SituacaoColetiva Situacao, IReadOnlyDictionary<string, string> Variaveis);

/// <summary>Um jogador do time no jogo.</summary>
/// <param name="ValorPago">Reforço comprado nesta temporada: quanto custou; nulo se não é reforço.</param>
public record ColetivaJogadorInput(
    int JogadorId, string Nome, int? Idade, double? Nota, int Gols, bool Expulso, bool MelhorEmCampo, decimal? ValorPago);

/// <summary>Gol na ordem do jogo, para achar viradas.</summary>
public record ColetivaGolInput(int? Minuto, bool Pro, string Autor);

/// <summary>Como o time está na liga de pontos corridos. Só vem em rodada que vale pontos.</summary>
/// <param name="Titulo">A conta da reta final para o título.</param>
/// <param name="Queda">Para escapar da queda direta (Série A); nulo se a liga não rebaixa direto.</param>
public record ColetivaTabelaInput(
    Divisao? Divisao, int Posicao, int Pontos, int Jogos, int JogosRestantes,
    string Lider, int PontosDoLider, ZonaClassificacao Zona,
    RetaFinalMeta? Titulo, RetaFinalMeta? AcessoDireto, RetaFinalMeta? Queda,
    int? MetaPosicao);

/// <summary>Como o time está na Copa.</summary>
/// <param name="Fase">Nulo na fase de liga.</param>
/// <param name="Avancou">Mata-mata: passou (contando os pênaltis); nulo na fase de liga ou sem vencedor.</param>
public record ColetivaCopaInput(FaseKnockout? Fase, bool? Avancou, int? Posicao, int Jogos);

/// <param name="Sequencia">Resultados do time na temporada, do mais recente (este jogo) para o mais antigo: 3, 1 ou 0 pontos.</param>
/// <param name="DiferencaDeForca">Posições que separam os dois na régua única (positivo = o rival está acima).</param>
public record ColetivaJogoInput(
    string Time, string Rival, string? TecnicoRival, string Competicao, string Etapa,
    int GolsPro, int GolsContra, bool Mandante, bool Classico,
    IReadOnlyList<ColetivaGolInput> Gols,
    IReadOnlyList<ColetivaJogadorInput> Jogadores,
    IReadOnlyList<int> Sequencia,
    double? DiferencaDeForca,
    ColetivaTabelaInput? Tabela,
    ColetivaCopaInput? Copa,
    double? Confianca, bool Ultimato,
    string? ProximoRival, string? ProximoTecnico, bool ProximoClassico, bool ProximoLider);

/// <summary>A pergunta escolhida, já preenchida.</summary>
public record PerguntaMontada(Guid PerguntaId, SituacaoColetiva Situacao, string Texto, IReadOnlyList<string> Respostas);

/// <summary>
/// Entrevista coletiva: o que aconteceu no jogo e na temporada vira pergunta. Ninguém escreve nada a cada rodada:
/// o banco de perguntas é ligado às situações e o site preenche os dados.
/// </summary>
public static class Coletivas
{
    public const int MoralPadrao = 5;
    public const int HorasPadrao = 48;
    public const int PerguntasPorColetiva = 3;

    /// <summary>Depois da última coletiva da rodada (respondida ou vencida), quanto tempo a votação ainda fica aberta.</summary>
    public const int HorasDeVotacao = 24;

    /// <summary>Rodada com jogo que não acontece: a votação não espera mais do que isto.</summary>
    public const int DiasEsperandoARodada = 7;

    /// <summary>Tempo entre o fim do jogo e as perguntas: dá para as notas e os lances chegarem.</summary>
    public const int MinutosDepoisDoJogo = 2;

    public const int TamanhoDaPergunta = 300;
    public const int TamanhoDaResposta = 200;

    // Título e acesso: só com pelo menos esta parte do campeonato jogada…
    public const double ParteParaFalarDeTitulo = 0.5;
    // …e com chance de verdade (a mesma conta da página Reta final).
    public const double ChanceParaBrigar = 0.15;
    public const double ParteParaFalarDeQueda = 0.4;
    public const int JogosParaLiderNoComeco = 2;
    public const int JogosParaFalarDaMeta = 4;

    public const int GolsDaGoleada = 3;
    public const int MinutoDoFim = 85;
    public const int SequenciaMinima = 3;
    public const int SemVencerMinimo = 4;
    public const int InvictoMinimo = 5;
    public const double DiferencaDeZebra = 6;

    public const double NotaBoa = 7.5;
    public const double NotaRuim = 5.5;
    public const int IdadeDeJovem = 21;
    public const decimal ValorDeReforco = 10_000_000m;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Regex Variavel = new(@"\{([a-z_]+)\}", RegexOptions.Compiled);

    // ── Catálogo ───────────────────────────────────────────────────────────

    public sealed record InfoSituacao(SituacaoColetiva Situacao, string Nome, string Quando, int Peso, params string[] Extras);

    /// <summary>Variáveis que toda pergunta pode usar.</summary>
    public static readonly IReadOnlyDictionary<string, string> VariaveisBasicas = new Dictionary<string, string>
    {
        ["time"] = "o clube de quem responde",
        ["rival"] = "o adversário do jogo",
        ["placar"] = "o placar, com o maior número primeiro (3 x 1)",
        ["competicao"] = "Série A, Série B, Copa…",
        ["etapa"] = "7ª rodada, quartas de final…"
    };

    public static readonly IReadOnlyDictionary<string, string> VariaveisExtras = new Dictionary<string, string>
    {
        ["tecnico_rival"] = "o técnico do outro lado",
        ["jogador"] = "o jogador da pergunta",
        ["gols"] = "quantos gols ele fez",
        ["nota"] = "a nota dele no jogo",
        ["valor"] = "quanto custou",
        ["idade"] = "a idade dele",
        ["posicao"] = "a posição na tabela (3º)",
        ["pontos"] = "os pontos na tabela",
        ["lider"] = "quem lidera",
        ["distancia"] = "\"a 3 pontos do líder\"",
        ["faltam"] = "\"faltam 3 rodadas\"",
        ["meta"] = "a posição que a diretoria pediu (5º)",
        ["jogos"] = "o tamanho da sequência",
        ["proximo"] = "o próximo adversário",
        ["proximo_tecnico"] = "o técnico do próximo adversário"
    };

    private static readonly string[] DaTabela = ["posicao", "pontos", "lider", "distancia", "faltam"];

    /// <summary>Peso: entre as que aconteceram, a imprensa pergunta primeiro a de maior peso de cada grupo.</summary>
    public static readonly IReadOnlyList<InfoSituacao> Catalogo =
    [
        new(SituacaoColetiva.Venceu, "Venceu", "Vitória sem nada de especial", 10),
        new(SituacaoColetiva.Empatou, "Empatou", "Empate com gols", 10),
        new(SituacaoColetiva.Perdeu, "Perdeu", "Derrota sem nada de especial", 10),
        new(SituacaoColetiva.SemGols, "0 x 0", "Jogo sem gols", 40),
        new(SituacaoColetiva.Goleou, "Goleou", "Venceu por 3 ou mais gols de diferença", 85),
        new(SituacaoColetiva.FoiGoleado, "Foi goleado", "Perdeu por 3 ou mais gols de diferença", 88),
        new(SituacaoColetiva.Virou, "Virou o jogo", "Saiu perdendo e venceu", 87),
        new(SituacaoColetiva.SofreuVirada, "Levou a virada", "Saiu ganhando e perdeu", 89),
        new(SituacaoColetiva.VenceuNoFim, "Venceu no fim", "Gol da vitória aos 85 minutos ou depois", 80, "jogador"),
        new(SituacaoColetiva.VenceuMaisForte, "Zebra a favor", "Venceu quem está bem acima (divisão, meta e tabela)", 82),
        new(SituacaoColetiva.PerdeuParaMaisFraco, "Zebra contra", "Perdeu para quem está bem abaixo", 84),
        new(SituacaoColetiva.VenceuClassico, "Venceu o clássico", "Vitória sobre o treinador rival", 95, "tecnico_rival"),
        new(SituacaoColetiva.PerdeuClassico, "Perdeu o clássico", "Derrota para o treinador rival", 95, "tecnico_rival"),

        new(SituacaoColetiva.HatTrick, "Três gols ou mais", "Um jogador marcou 3 vezes ou mais", 90, "jogador", "gols"),
        new(SituacaoColetiva.ReforcoBem, "Reforço caro foi bem", "Comprado na temporada por 10 mi ou mais, nota 7,5 ou mais", 82, "jogador", "nota", "valor"),
        new(SituacaoColetiva.ReforcoMal, "Reforço caro foi mal", "Comprado na temporada por 10 mi ou mais, nota 5,5 ou menos", 78, "jogador", "nota", "valor"),
        new(SituacaoColetiva.Expulsao, "Expulsão", "Teve jogador expulso", 76, "jogador"),
        new(SituacaoColetiva.JovemBem, "Jovem se destacou", "Até 21 anos, nota 7,5 ou mais", 70, "jogador", "nota", "idade"),
        new(SituacaoColetiva.CraqueDoJogo, "Melhor em campo", "O melhor do jogo é do time", 60, "jogador", "nota"),
        new(SituacaoColetiva.JogadorMal, "Jogador foi mal", "O pior do time, nota 5,5 ou menos", 55, "jogador", "nota"),

        new(SituacaoColetiva.TituloGarantido, "Título garantido", "Ninguém mais alcança na tabela", 100, DaTabela),
        new(SituacaoColetiva.CopaCampeao, "Campeão da Copa", "Venceu a final", 100),
        new(SituacaoColetiva.RebaixamentoConfirmado, "Rebaixamento confirmado", "Não escapa mais da queda direta", 98, DaTabela),
        new(SituacaoColetiva.AcessoGarantido, "Acesso garantido", "Série B: vaga direta garantida", 97, DaTabela),
        new(SituacaoColetiva.CopaVice, "Vice da Copa", "Perdeu a final", 96),
        new(SituacaoColetiva.CopaEliminado, "Eliminado da Copa", "Caiu no mata-mata", 94),
        new(SituacaoColetiva.CopaAvancou, "Avançou na Copa", "Passou de fase no mata-mata", 93),
        new(SituacaoColetiva.CargoEmRisco, "Cargo em risco", "Ultimato valendo ou diretoria sem paciência", 92),
        new(SituacaoColetiva.LiderNaRetaFinal, "Líder na reta final", "1º com metade do campeonato jogada e chance real", 90, DaTabela),
        new(SituacaoColetiva.ZonaDePerigo, "Zona de perigo", "Série A: na zona de queda ou playoff com 40% jogado", 88, DaTabela),
        new(SituacaoColetiva.BrigaPeloTitulo, "Briga pelo título", "Atrás do líder, metade jogada e 15% de chance ou mais", 86, DaTabela),
        new(SituacaoColetiva.BrigaPeloAcesso, "Briga pelo acesso", "Série B: na zona de acesso ou playoff, metade jogada", 85, DaTabela),
        new(SituacaoColetiva.SequenciaDeDerrotas, "Sequência de derrotas", "3 derrotas seguidas ou mais", 83, "jogos"),
        new(SituacaoColetiva.CopaForaDosDoze, "Copa: fora da vaga", "Fase de liga, abaixo do 12º depois de 2 jogos", 79, "posicao"),
        new(SituacaoColetiva.CopaEntreOsQuatro, "Copa: direto nas quartas", "Fase de liga, entre os 4 depois de 2 jogos", 78, "posicao"),
        new(SituacaoColetiva.SequenciaDeVitorias, "Sequência de vitórias", "3 vitórias seguidas ou mais", 75, "jogos"),
        new(SituacaoColetiva.SemVencer, "Sem vencer", "4 jogos ou mais sem vitória", 72, "jogos"),
        new(SituacaoColetiva.AbaixoDaMeta, "Abaixo da meta", "Posição pior que a pedida pela diretoria", 71, [.. DaTabela, "meta"]),
        new(SituacaoColetiva.VemClassico, "Vem clássico aí", "O próximo jogo é contra o treinador rival", 68, "proximo", "proximo_tecnico"),
        new(SituacaoColetiva.Invicto, "Invicto", "5 jogos ou mais sem perder", 65, "jogos"),
        new(SituacaoColetiva.LiderNoComeco, "Líder no começo", "1º antes da metade: título ainda é cedo", 63, DaTabela),
        new(SituacaoColetiva.AcimaDaMeta, "Acima da meta", "Duas posições ou mais acima da pedida", 62, [.. DaTabela, "meta"]),
        new(SituacaoColetiva.VemLider, "Vem o líder", "O próximo jogo é contra o líder", 58, "proximo", "proximo_tecnico")
    ];

    private static readonly Dictionary<SituacaoColetiva, InfoSituacao> PorSituacao = Catalogo.ToDictionary(c => c.Situacao);

    public static InfoSituacao Info(SituacaoColetiva s) => PorSituacao[s];

    public static GrupoColetiva Grupo(SituacaoColetiva s) => (int)s switch
    {
        < 100 => GrupoColetiva.Jogo,
        < 200 => GrupoColetiva.Jogador,
        _ => GrupoColetiva.Temporada
    };

    public static string NomeDoGrupo(GrupoColetiva g) => g switch
    {
        GrupoColetiva.Jogo => "O jogo",
        GrupoColetiva.Jogador => "Os jogadores",
        _ => "A temporada"
    };

    /// <summary>O que está errado na pergunta, em palavras; nulo se está tudo certo.</summary>
    public static string? Validar(SituacaoColetiva situacao, string? texto, IReadOnlyList<string> respostas)
    {
        if (!PorSituacao.TryGetValue(situacao, out var info)) return "Escolha a situação.";
        if (string.IsNullOrWhiteSpace(texto)) return "Escreva a pergunta.";
        if (texto.Trim().Length > TamanhoDaPergunta) return $"A pergunta tem no máximo {TamanhoDaPergunta} letras.";
        if (respostas.Count is < 2 or > 4) return "Ponha de 2 a 4 respostas prontas.";
        if (respostas.Any(r => r.Length > TamanhoDaResposta)) return $"Cada resposta tem no máximo {TamanhoDaResposta} letras.";
        if (respostas.Distinct(StringComparer.OrdinalIgnoreCase).Count() != respostas.Count) return "Tem resposta repetida.";

        var desconhecida = respostas.Prepend(texto)
            .SelectMany(t => Variavel.Matches(t).Select(m => m.Groups[1].Value))
            .FirstOrDefault(v => !VariaveisBasicas.ContainsKey(v) && !info.Extras.Contains(v));
        return desconhecida is null ? null : $"{{{desconhecida}}} não existe na situação \"{info.Nome}\".";
    }

    // ── O que aconteceu ────────────────────────────────────────────────────

    public static IReadOnlyList<OcorrenciaColetiva> Detectar(ColetivaJogoInput j)
    {
        var lista = new List<OcorrenciaColetiva>();
        void Add(SituacaoColetiva s, params (string Nome, string? Valor)[] extras) =>
            lista.Add(new OcorrenciaColetiva(s, extras.Where(e => !string.IsNullOrWhiteSpace(e.Valor)).ToDictionary(e => e.Nome, e => e.Valor!)));

        DoJogo(j, Add);
        DosJogadores(j, Add);
        DaTemporada(j, Add);
        return lista;
    }

    private delegate void Adicionar(SituacaoColetiva s, params (string Nome, string? Valor)[] extras);

    private static void DoJogo(ColetivaJogoInput j, Adicionar add)
    {
        var saldo = j.GolsPro - j.GolsContra;

        if (saldo == 0) add(j.GolsPro == 0 ? SituacaoColetiva.SemGols : SituacaoColetiva.Empatou);
        else add(saldo > 0 ? SituacaoColetiva.Venceu : SituacaoColetiva.Perdeu);
        if (j.GolsPro == 0 && saldo == 0) add(SituacaoColetiva.Empatou);

        if (saldo >= GolsDaGoleada) add(SituacaoColetiva.Goleou);
        if (saldo <= -GolsDaGoleada) add(SituacaoColetiva.FoiGoleado);

        if (j.Classico && saldo != 0)
            add(saldo > 0 ? SituacaoColetiva.VenceuClassico : SituacaoColetiva.PerdeuClassico, ("tecnico_rival", j.TecnicoRival));

        if (j.DiferencaDeForca is double d)
        {
            if (saldo > 0 && d >= DiferencaDeZebra) add(SituacaoColetiva.VenceuMaisForte);
            if (saldo < 0 && d <= -DiferencaDeZebra) add(SituacaoColetiva.PerdeuParaMaisFraco);
        }

        // Virada e gol no fim só com todos os gols anotados com minuto; senão a ordem seria chute.
        var completos = j.Gols.Count == j.GolsPro + j.GolsContra && j.Gols.All(g => g.Minuto is not null)
                        && j.Gols.Count(g => g.Pro) == j.GolsPro;
        if (!completos || saldo == 0) return;

        var ordem = j.Gols.OrderBy(g => g.Minuto).ToList();
        // Dois gols no mesmo minuto, um de cada lado: não dá para saber quem saiu na frente.
        var primeiroClaro = ordem.Count(g => g.Minuto == ordem[0].Minuto && g.Pro != ordem[0].Pro) == 0;
        int atual = 0, pior = 0, melhor = 0;
        foreach (var g in ordem)
        {
            atual += g.Pro ? 1 : -1;
            pior = Math.Min(pior, atual);
            melhor = Math.Max(melhor, atual);
        }
        if (primeiroClaro && saldo > 0 && pior < 0) add(SituacaoColetiva.Virou);
        if (primeiroClaro && saldo < 0 && melhor > 0) add(SituacaoColetiva.SofreuVirada);

        if (saldo == 1 && ordem[^1] is { Pro: true } ultimo && ultimo.Minuto >= MinutoDoFim)
            add(SituacaoColetiva.VenceuNoFim, ("jogador", ultimo.Autor));
    }

    private static void DosJogadores(ColetivaJogoInput j, Adicionar add)
    {
        static string? Nota(ColetivaJogadorInput x) => x.Nota?.ToString("0.0", Br);

        if (j.Jogadores.Where(x => x.Gols >= 3).MaxBy(x => x.Gols) is { } artilheiro)
            add(SituacaoColetiva.HatTrick, ("jogador", artilheiro.Nome), ("gols", artilheiro.Gols.ToString(Br)));

        if (j.Jogadores.FirstOrDefault(x => x.Expulso) is { } expulso)
            add(SituacaoColetiva.Expulsao, ("jogador", expulso.Nome));

        var reforcos = j.Jogadores.Where(x => x.ValorPago >= ValorDeReforco && x.Nota is not null).ToList();
        if (reforcos.Where(x => x.Nota >= NotaBoa).MaxBy(x => x.Nota) is { } bom)
            add(SituacaoColetiva.ReforcoBem, ("jogador", bom.Nome), ("nota", Nota(bom)), ("valor", Mi(bom.ValorPago!.Value)));
        if (reforcos.Where(x => x.Nota <= NotaRuim).MaxBy(x => x.ValorPago) is { } caro)
            add(SituacaoColetiva.ReforcoMal, ("jogador", caro.Nome), ("nota", Nota(caro)), ("valor", Mi(caro.ValorPago!.Value)));

        if (j.Jogadores.Where(x => x.Idade <= IdadeDeJovem && x.Nota >= NotaBoa).MaxBy(x => x.Nota) is { } jovem)
            add(SituacaoColetiva.JovemBem, ("jogador", jovem.Nome), ("nota", Nota(jovem)), ("idade", jovem.Idade!.Value.ToString(Br)));

        if (j.Jogadores.FirstOrDefault(x => x.MelhorEmCampo) is { Nota: not null } craque)
            add(SituacaoColetiva.CraqueDoJogo, ("jogador", craque.Nome), ("nota", Nota(craque)));

        if (j.Jogadores.Where(x => x.Nota <= NotaRuim).MinBy(x => x.Nota) is { } pior)
            add(SituacaoColetiva.JogadorMal, ("jogador", pior.Nome), ("nota", Nota(pior)));
    }

    private static void DaTemporada(ColetivaJogoInput j, Adicionar add)
    {
        if (j.Tabela is { } t) DaTabelaDaLiga(t, add);
        if (j.Copa is { } c) DaCopa(c, add);

        if (j.Ultimato || j.Confianca < DiretoriaCriterios.LimiteSobObservacao) add(SituacaoColetiva.CargoEmRisco);

        int Seguidos(Func<int, bool> f) => j.Sequencia.TakeWhile(f).Count();
        var vitorias = Seguidos(p => p == 3);
        var derrotas = Seguidos(p => p == 0);
        var semVencer = Seguidos(p => p != 3);
        var invicto = Seguidos(p => p != 0);
        if (vitorias >= SequenciaMinima) add(SituacaoColetiva.SequenciaDeVitorias, ("jogos", vitorias.ToString(Br)));
        if (derrotas >= SequenciaMinima) add(SituacaoColetiva.SequenciaDeDerrotas, ("jogos", derrotas.ToString(Br)));
        else if (semVencer >= SemVencerMinimo) add(SituacaoColetiva.SemVencer, ("jogos", semVencer.ToString(Br)));
        if (invicto >= InvictoMinimo && vitorias < SequenciaMinima) add(SituacaoColetiva.Invicto, ("jogos", invicto.ToString(Br)));

        if (j.ProximoClassico) add(SituacaoColetiva.VemClassico, ("proximo", j.ProximoRival), ("proximo_tecnico", j.ProximoTecnico));
        else if (j.ProximoLider) add(SituacaoColetiva.VemLider, ("proximo", j.ProximoRival), ("proximo_tecnico", j.ProximoTecnico));
    }

    /// <summary>
    /// Título, acesso e queda dependem de três coisas: quanto do campeonato já foi, a posição e a chance de
    /// verdade na conta da reta final. Goleada na 2ª rodada não vira pergunta de título.
    /// </summary>
    private static void DaTabelaDaLiga(ColetivaTabelaInput t, Adicionar add)
    {
        var total = t.Jogos + t.JogosRestantes;
        if (total == 0 || t.Jogos == 0) return;
        var parte = (double)t.Jogos / total;
        var atras = t.PontosDoLider - t.Pontos;

        (string, string?)[] extras =
        [
            ("posicao", $"{t.Posicao}º"),
            ("pontos", t.Pontos.ToString(Br)),
            ("lider", t.Lider),
            ("distancia", atras <= 0 ? "com os mesmos pontos do líder" : atras == 1 ? "a 1 ponto do líder" : $"a {atras} pontos do líder"),
            ("faltam", t.JogosRestantes switch { 0 => null, 1 => "falta 1 rodada", var n => $"faltam {n} rodadas" })
        ];

        var garantiuTitulo = t.Titulo?.Situacao == SituacaoObjetivo.Garantido;
        if (garantiuTitulo) add(SituacaoColetiva.TituloGarantido, extras);
        else if (t.Posicao == 1 && parte < ParteParaFalarDeTitulo && t.Jogos >= JogosParaLiderNoComeco)
            add(SituacaoColetiva.LiderNoComeco, extras);
        else if (parte >= ParteParaFalarDeTitulo && t.JogosRestantes > 0
                 && t.Titulo is { Situacao: not SituacaoObjetivo.Impossivel } titulo && titulo.Chance >= ChanceParaBrigar)
            add(t.Posicao == 1 ? SituacaoColetiva.LiderNaRetaFinal : SituacaoColetiva.BrigaPeloTitulo, extras);

        if (t.Divisao == Divisao.SerieB && !garantiuTitulo)
        {
            if (t.AcessoDireto?.Situacao == SituacaoObjetivo.Garantido) add(SituacaoColetiva.AcessoGarantido, extras);
            else if (parte >= ParteParaFalarDeTitulo && t.JogosRestantes > 0
                     && t.Zona is ZonaClassificacao.AcessoDireto or ZonaClassificacao.CampeaoComAcesso or ZonaClassificacao.PlayoffAcesso)
                add(SituacaoColetiva.BrigaPeloAcesso, extras);
        }

        if (t.Divisao == Divisao.SerieA)
        {
            if (t.Queda?.Situacao == SituacaoObjetivo.Impossivel) add(SituacaoColetiva.RebaixamentoConfirmado, extras);
            else if (parte >= ParteParaFalarDeQueda && t.JogosRestantes > 0
                     && t.Zona is ZonaClassificacao.Rebaixamento or ZonaClassificacao.PlayoffRebaixamento)
                add(SituacaoColetiva.ZonaDePerigo, extras);
        }

        if (t.MetaPosicao is int meta && t.Jogos >= JogosParaFalarDaMeta && t.JogosRestantes > 0)
        {
            (string, string?)[] comMeta = [.. extras, ("meta", $"{meta}º")];
            if (t.Posicao > meta) add(SituacaoColetiva.AbaixoDaMeta, comMeta);
            else if (t.Posicao <= meta - DiretoriaCriterios.PosicoesParaSuperar) add(SituacaoColetiva.AcimaDaMeta, comMeta);
        }
    }

    private static void DaCopa(ColetivaCopaInput c, Adicionar add)
    {
        if (c.Fase is FaseKnockout fase)
        {
            if (c.Avancou is not bool passou) return;
            if (fase == FaseKnockout.Final) add(passou ? SituacaoColetiva.CopaCampeao : SituacaoColetiva.CopaVice);
            else add(passou ? SituacaoColetiva.CopaAvancou : SituacaoColetiva.CopaEliminado);
            return;
        }

        if (c.Posicao is not int posicao || c.Jogos < 2) return;
        if (posicao <= 4) add(SituacaoColetiva.CopaEntreOsQuatro, ("posicao", $"{posicao}º"));
        else if (posicao > 12) add(SituacaoColetiva.CopaForaDosDoze, ("posicao", $"{posicao}º"));
    }

    // ── Escolha ────────────────────────────────────────────────────────────

    /// <summary>
    /// Três perguntas: a situação mais forte do jogo, a dos jogadores e a da temporada. Faltando algum grupo,
    /// completa com as próximas mais fortes. Dentro da situação, a pergunta usada há mais tempo por aquele clube.
    /// </summary>
    /// <param name="usadas">Perguntas que o clube já respondeu, da mais recente para a mais antiga.</param>
    /// <param name="semente">Desempate entre perguntas nunca usadas (os dois lados do jogo não recebem sempre a mesma).</param>
    public static IReadOnlyList<PerguntaMontada> Montar(
        ColetivaJogoInput jogo, IEnumerable<ColetivaPergunta> banco, IReadOnlyList<Guid> usadas, int semente)
    {
        var basicas = new Dictionary<string, string>
        {
            ["time"] = jogo.Time,
            ["rival"] = jogo.Rival,
            // Como se fala: "derrota por 3 x 1".
            ["placar"] = $"{Math.Max(jogo.GolsPro, jogo.GolsContra)} x {Math.Min(jogo.GolsPro, jogo.GolsContra)}",
            ["competicao"] = jogo.Competicao,
            ["etapa"] = jogo.Etapa
        };

        var porSituacao = banco.Where(p => p.Ativa).ToLookup(p => p.Situacao);
        var ultimaVez = new Dictionary<Guid, int>();
        for (var i = 0; i < usadas.Count; i++) ultimaVez.TryAdd(usadas[i], i);
        var sorteio = new Random(semente);

        PerguntaMontada? Pergunta(OcorrenciaColetiva o)
        {
            string? Preencher(string texto)
            {
                var falta = false;
                var pronto = Variavel.Replace(texto, m =>
                {
                    if (o.Variaveis.TryGetValue(m.Groups[1].Value, out var v) || basicas.TryGetValue(m.Groups[1].Value, out v)) return v;
                    falta = true;
                    return "";
                });
                // "faltam 3 rodadas" pode abrir a frase: a primeira letra é sempre maiúscula.
                return falta ? null : char.ToUpper(pronto[0], Br) + pronto[1..];
            }

            return porSituacao[o.Situacao]
                .OrderByDescending(p => ultimaVez.GetValueOrDefault(p.PerguntaId, int.MaxValue))
                .ThenBy(_ => sorteio.Next())
                .Select(p =>
                {
                    var respostas = p.Respostas.Select(Preencher).OfType<string>().ToList();
                    return Preencher(p.Texto) is { } texto && respostas.Count >= 2
                        ? new PerguntaMontada(p.PerguntaId, p.Situacao, texto, respostas)
                        : null;
                })
                .FirstOrDefault(p => p is not null);
        }

        var fila = Detectar(jogo)
            .OrderByDescending(o => Info(o.Situacao).Peso)
            .Select(o => (Grupo: Grupo(o.Situacao), Pergunta: Pergunta(o)))
            .Where(x => x.Pergunta is not null)
            .Select(x => (x.Grupo, Pergunta: x.Pergunta!))
            .ToList();

        var escolhidas = fila.GroupBy(x => x.Grupo).Select(g => g.First()).ToList();
        foreach (var x in fila)
        {
            if (escolhidas.Count >= PerguntasPorColetiva) break;
            // "Venceu" depois de "Goleou" seria a mesma conversa duas vezes.
            if (Info(x.Pergunta.Situacao).Peso <= 10 && escolhidas.Count >= 2) continue;
            if (!escolhidas.Contains(x)) escolhidas.Add(x);
        }

        return escolhidas.OrderBy(x => x.Grupo).Select(x => x.Pergunta).ToList();
    }

    /// <summary>Tempo de votação: até 24 h depois da última coletiva da rodada, respondida ou vencida.</summary>
    public static DateTime FimDaVotacao(IEnumerable<(DateTime? RespondidaEm, DateTime FechaEm)> coletivas) =>
        coletivas.Max(c => c.RespondidaEm ?? c.FechaEm).AddHours(HorasDeVotacao);

    /// <summary>A mais votada; no empate, a de quem falou com a imprensa primeiro.</summary>
    public static (Guid ItemId, int Votos)? Vencedora(IEnumerable<(Guid ItemId, int Votos, DateTime RespondidaEm)> frases)
    {
        var melhor = frases.Where(f => f.Votos > 0)
            .OrderByDescending(f => f.Votos).ThenBy(f => f.RespondidaEm)
            .Select(f => ((Guid, int)?)(f.ItemId, f.Votos))
            .FirstOrDefault();
        return melhor;
    }

    /// <summary>A resposta que vira manchete: a primeira que o treinador escreveu; sem nenhuma, a da pergunta mais forte.</summary>
    public static T? Manchete<T>(IEnumerable<T> itens, Func<T, bool> propria, Func<T, SituacaoColetiva> situacao) where T : class =>
        itens.OrderByDescending(propria).ThenByDescending(i => Info(situacao(i)).Peso).FirstOrDefault();

    private static string Mi(decimal valor) => $"{(valor / 1_000_000m).ToString("0.#", Br)} mi";
}
