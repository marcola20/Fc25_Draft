using System.Globalization;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Pesos da nota da liga. A nota é calculada na hora a partir dos números guardados em
/// <see cref="LigaEstatisticaJogador"/>, com os pesos da versão gravada na importação da partida
/// (<see cref="LigaPartidaImportacao.VersaoDaNota"/>): recalibrar = nova versão em <see cref="NotaDaLiga"/>,
/// e os jogos que já saíram ficam com a deles. Os valores pensam em CPU x CPU, que tem números baixos
/// (zagueiro com uns 11 passes em 90 min). Os padrões daqui são os da versão atual.
/// </summary>
public sealed record PesosDaNotaDaLiga
{
    public int Versao { get; init; } = NotaDaLiga.VersaoAtual;

    public decimal Base { get; init; } = 6.0m;
    public decimal Minima { get; init; } = 3.0m;
    public decimal Maxima { get; init; } = 10.0m;

    // Gol vale mais para quem não vive de fazer gol.
    public decimal GolAtacante { get; init; } = 1.0m;
    public decimal GolMeia { get; init; } = 1.2m;
    public decimal GolDefensorOuGoleiro { get; init; } = 1.5m;

    /// <summary>Assistência pela sigla da posição do PES: vale mais quanto mais atrás o jogador.</summary>
    public IReadOnlyDictionary<string, decimal> AssistenciaPorPosicao { get; init; } = new Dictionary<string, decimal>
    {
        ["CA"] = 1.0m, ["SA"] = 1.0m, ["PTE"] = 1.0m, ["PTD"] = 1.0m, ["PE"] = 1.0m, ["PD"] = 1.0m,
        ["MLE"] = 1.0m, ["MLD"] = 1.0m, ["MAT"] = 1.0m,
        ["MLG"] = 1.2m,
        ["VOL"] = 1.25m,
        ["LE"] = 1.5m, ["LD"] = 1.5m,
        ["ZC"] = 1.5m, ["GO"] = 1.5m,
    };

    /// <summary>Posição sem peso próprio (ou sem posição): vale o do grupo. A decomposição avisa.</summary>
    public IReadOnlyDictionary<string, decimal> AssistenciaPorGrupo { get; init; } = new Dictionary<string, decimal>
    {
        [NotaDaLiga.Ataque] = 1.0m, [NotaDaLiga.Meio] = 1.0m, [NotaDaLiga.Defesa] = 1.5m, [NotaDaLiga.Goleiro] = 1.5m,
    };

    /// <summary>Nem posição nem grupo conhecidos.</summary>
    public decimal AssistenciaSemPosicao { get; init; } = 1.0m;

    public decimal ChuteAGol { get; init; } = 0.20m;
    public decimal ChuteParaFora { get; init; } = -0.05m;
    public decimal PasseCerto { get; init; } = 0.05m;
    public decimal PasseErrado { get; init; } = -0.08m;
    public decimal DesarmeCerto { get; init; } = 0.25m;
    public decimal DesarmeErrado { get; init; } = -0.05m;
    public decimal Interceptacao { get; init; } = 0.20m;

    /// <summary>Só defensor.</summary>
    public decimal Afastamento { get; init; } = 0.15m;

    /// <summary>Só goleiro.</summary>
    public decimal DefesaDoGoleiro { get; init; } = 0.35m;

    // Gols do adversário enquanto o jogador estava em campo (pelos minutos dos eventos). Meio = VOL, MLG, MLE, MLD;
    // ataque = MAT, PTE, PTD, SA, CA (ver NotaDaLiga.SetorDoPlacar).
    public decimal GolSofridoGoleiro { get; init; } = -0.40m;
    public decimal GolSofridoDefensor { get; init; } = -0.20m;
    public decimal GolSofridoMeio { get; init; } = -0.10m;
    public decimal GolSofridoAtaque { get; init; } = -0.05m;

    /// <summary>Sem sofrer gol com ele em campo, tendo jogado pelo menos <see cref="MinutosParaSemSofrerGol"/> minutos.</summary>
    public decimal SemSofrerGolGoleiro { get; init; } = 0.5m;
    public decimal SemSofrerGolDefensor { get; init; } = 0.35m;
    public decimal SemSofrerGolMeio { get; init; } = 0.2m;
    public decimal SemSofrerGolAtaque { get; init; } = 0.1m;
    public int MinutosParaSemSofrerGol { get; init; } = 60;

    /// <summary>Pênalti no tempo de jogo (anotado à mão): quem perdeu e o goleiro que defendeu.</summary>
    public decimal PenaltiPerdido { get; init; } = -1.0m;
    public decimal PenaltiDefendido { get; init; } = 1.0m;

    public decimal Falta { get; init; } = -0.10m;
    public decimal Impedimento { get; init; } = -0.10m;

    // Dos eventos da partida.
    /// <summary>Autor do gol contra, em qualquer posição (além do gol sofrido, que vale para todos em campo).</summary>
    public decimal GolContra { get; init; } = -0.5m;
    public decimal CartaoAmarelo { get; init; } = -0.3m;
    public decimal CartaoVermelho { get; init; } = -2.0m;

    // Pelo placar final.
    public decimal Vitoria { get; init; } = 0.2m;
    public decimal Derrota { get; init; } = -0.2m;

    // Guardados, mas sem peso por enquanto.
    public decimal DistanciaDeDriblePorMetro { get; init; } = 0m;
    public decimal VelocidadeMediaPorKmH { get; init; } = 0m;
}

/// <summary>Um evento da partida, só com o que a nota usa.</summary>
/// <param name="TimeId">Time do evento; no gol contra, o time que ganha o gol (como no cadastro de eventos).</param>
public sealed record EventoParaNota(TipoEvento Tipo, Guid TimeId, int JogadorId, int? JogadorSaiuId, int? Minuto);

/// <summary>
/// Nota própria da liga: base + parcelas tiradas dos números do PES, dos eventos e do placar. Todo jogador
/// tem nota, inclusive quem entrou no fim. A decomposição (<see cref="ResultadoNotaDaLiga.Parcelas"/>) diz
/// de onde veio cada décimo.
/// </summary>
public static class NotaDaLiga
{
    /// <summary>Versão dos pesos que vale para os jogos que saírem a partir de agora (e para os pendentes).</summary>
    public const int VersaoAtual = 3;

    /// <summary>Os pesos da versão atual.</summary>
    public static PesosDaNotaDaLiga Pesos { get; } = new();

    /// <summary>
    /// Versão 1 (25/11 a 03/12/2026): assistência 0,7 (ataque, MLE, MLD, MAT) a 1,3 (ZC, GO), passe certo +0,03, desarme +0,20, interceptação +0,15, afastamento +0,10,
    /// defesa +0,30; gol sofrido −0,10 para meio e ataque; sem sofrer gol só goleiro (+0,5) e defensor (+0,3).
    /// </summary>
    public static PesosDaNotaDaLiga PesosV1 { get; } = new()
    {
        Versao = 1,
        AssistenciaPorPosicao = new Dictionary<string, decimal>
        {
            ["CA"] = 0.7m, ["SA"] = 0.7m, ["PTE"] = 0.7m, ["PTD"] = 0.7m, ["PE"] = 0.7m, ["PD"] = 0.7m,
            ["MLE"] = 0.7m, ["MLD"] = 0.7m, ["MAT"] = 0.7m,
            ["MLG"] = 0.9m,
            ["VOL"] = 1.0m,
            ["LE"] = 1.1m, ["LD"] = 1.1m,
            ["ZC"] = 1.3m, ["GO"] = 1.3m,
        },
        AssistenciaPorGrupo = new Dictionary<string, decimal>
        {
            [Ataque] = 0.7m, [Meio] = 0.7m, [Defesa] = 1.1m, [Goleiro] = 1.3m,
        },
        AssistenciaSemPosicao = 0.7m,
        PasseCerto = 0.03m,
        DesarmeCerto = 0.20m,
        Interceptacao = 0.15m,
        Afastamento = 0.10m,
        DefesaDoGoleiro = 0.30m,
        GolSofridoMeio = -0.10m,
        GolSofridoAtaque = -0.10m,
        SemSofrerGolDefensor = 0.3m,
        SemSofrerGolMeio = 0m,
        SemSofrerGolAtaque = 0m,
        PenaltiPerdido = 0m,
        PenaltiDefendido = 0m,
        GolContra = 0m,
    };

    /// <summary>Versão 2 (03/12 a 11/12/2026): igual à atual, mas o autor do gol contra não perdia nada além do gol sofrido.</summary>
    public static PesosDaNotaDaLiga PesosV2 { get; } = new()
    {
        Versao = 2,
        GolContra = 0m,
    };

    /// <summary>Os pesos de uma versão gravada; sem versão (ou desconhecida), os atuais.</summary>
    public static PesosDaNotaDaLiga PesosDaVersao(int? versao) => versao switch
    {
        1 => PesosV1,
        2 => PesosV2,
        _ => Pesos
    };

    // Siglas do PES para o gol sofrido e o "sem sofrer gol": o MAT conta com o ataque.
    private static readonly HashSet<string> SiglasDoMeio = ["VOL", "MLG", "MLE", "MLD", "MC", "ME", "MD"];
    private static readonly HashSet<string> SiglasDoAtaque = ["MAT", "PTE", "PTD", "PE", "PD", "SA", "CA"];

    /// <summary>
    /// Setor para o gol sofrido e o "sem sofrer gol": pela sigla da posição (MAT é ataque, diferente do grupo
    /// do PES); sem sigla conhecida, o grupo.
    /// </summary>
    public static string? SetorDoPlacar(string? posicao, string? grupo)
    {
        var sigla = posicao?.Trim().ToUpperInvariant();
        if (sigla is not null && SiglasDoAtaque.Contains(sigla)) return Ataque;
        if (sigla is not null && SiglasDoMeio.Contains(sigla)) return Meio;
        return GrupoDe(grupo, posicao);
    }

    public const string Goleiro = "goleiro";
    public const string Defesa = "defesa";
    public const string Meio = "meio";
    public const string Ataque = "ataque";

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// O que a nota precisa além dos números do jogador. <paramref name="GolsSofridosEmCampo"/>: gols do
    /// adversário com ele em campo; nulo = não deu para saber pelos eventos, vale o placar final e
    /// <paramref name="PorQueOPlacar"/> diz o motivo (aparece na decomposição).
    /// </summary>
    public sealed record Contexto(
        int GolsPro, int GolsSofridos, int Amarelos = 0, int Vermelhos = 0,
        int? GolsSofridosEmCampo = null, string? PorQueOPlacar = null, int GolsContra = 0);

    /// <summary>
    /// Monta o contexto do jogador pelos eventos da partida: cartões dele e os gols sofridos enquanto ele
    /// estava em campo (entrada e saída pelas substituições; o vermelho também tira de campo).
    /// Gol no mesmo minuto da troca conta para quem saiu, não para quem entrou.
    /// </summary>
    public static Contexto ContextoDaPartida(
        LigaEstatisticaJogador j, int golsPro, int golsSofridos, IReadOnlyCollection<EventoParaNota> eventos)
    {
        var id = j.JogadorId;
        var meus = id is not null ? eventos.Where(e => e.TimeId == j.TimeId) : Enumerable.Empty<EventoParaNota>();
        var amarelos = meus.Count(e => e.Tipo == TipoEvento.CartaoAmarelo && e.JogadorId == id);
        var vermelhos = meus.Count(e => e.Tipo == TipoEvento.CartaoVermelho && e.JogadorId == id);
        // O gol contra fica no time que ganhou o gol; o autor é do outro lado.
        var golsContraDele = id is null ? 0 : eventos.Count(e =>
            e.Tipo == TipoEvento.GolContra && e.JogadorId == id && e.TimeId != j.TimeId);

        Contexto PeloPlacar(string motivo) => new(golsPro, golsSofridos, amarelos, vermelhos, null, motivo, golsContraDele);

        if (id is null) return PeloPlacar("jogador sem ligação no cadastro");

        // Gols do adversário: gol dele ou gol contra a favor dele. Gol sem autor identificado não vira evento.
        var golsContra = eventos
            .Where(e => e.TimeId != j.TimeId && e.Tipo is TipoEvento.Gol or TipoEvento.GolContra)
            .ToList();
        if (golsContra.Count != golsSofridos) return PeloPlacar("gol sofrido sem registro nos eventos");
        if (golsContra.Any(e => e.Minuto is null)) return PeloPlacar("gol sofrido sem minuto");

        var entrada = meus.FirstOrDefault(e => e.Tipo == TipoEvento.Substituicao && e.JogadorId == id);
        var saida = meus.FirstOrDefault(e => e.Tipo == TipoEvento.Substituicao && e.JogadorSaiuId == id);
        var expulsao = meus.FirstOrDefault(e => e.Tipo == TipoEvento.CartaoVermelho && e.JogadorId == id);

        if (entrada is { Minuto: null }) return PeloPlacar("substituição sem minuto");
        if (saida is { Minuto: null }) return PeloPlacar("substituição sem minuto");
        if (expulsao is { Minuto: null }) return PeloPlacar("expulsão sem minuto");
        // Jogou menos que o jogo todo sem troca nem expulsão nos eventos: não dá para saber quando.
        if (entrada is null && saida is null && expulsao is null && j.Minutos is int min && min < 90)
            return PeloPlacar("entrada ou saída fora dos eventos");

        var inicio = entrada?.Minuto ?? 0;
        var fim = new[] { saida?.Minuto, expulsao?.Minuto }.Where(m => m is not null).Select(m => m!.Value)
            .DefaultIfEmpty(int.MaxValue).Min();
        var emCampo = golsContra.Count(g => g.Minuto > inicio && g.Minuto <= fim);
        return new Contexto(golsPro, golsSofridos, amarelos, vermelhos, emCampo, GolsContra: golsContraDele);
    }

    public static ResultadoNotaDaLiga Calcular(LigaEstatisticaJogador j, Contexto c, PesosDaNotaDaLiga? pesos = null)
    {
        var p = pesos ?? Pesos;
        var grupo = GrupoDe(j.Grupo, j.Posicao);

        var parcelas = new List<ParcelaNotaDaLiga>();
        void Somar(int? quantidade, decimal peso, string singular, string plural, string? obs = null)
        {
            if (quantidade is not int q || q <= 0 || peso == 0) return;
            var texto = $"{q} {(q == 1 ? singular : plural)}";
            parcelas.Add(new ParcelaNotaDaLiga(obs is null ? texto : $"{texto} ({obs})", q * peso));
        }
        static int? Diferenca(int? total, int? certos) =>
            total is int t && certos is int ce ? Math.Max(0, t - ce) : null;

        var pesoGol = grupo switch
        {
            Ataque => p.GolAtacante,
            Meio => p.GolMeia,
            Defesa or Goleiro => p.GolDefensorOuGoleiro,
            _ => p.GolAtacante
        };
        Somar(j.Gols, pesoGol, "gol", "gols");

        var (pesoAssistencia, obsAssistencia) = PesoDaAssistencia(j.Posicao, grupo, p);
        Somar(j.Assistencias, pesoAssistencia, "assistência", "assistências", obsAssistencia);

        Somar(j.ChutesAGol, p.ChuteAGol, "chute a gol", "chutes a gol");
        Somar(Diferenca(j.Chutes, j.ChutesAGol), p.ChuteParaFora, "chute para fora", "chutes para fora");
        Somar(j.PassesCertos, p.PasseCerto, "passe certo", "passes certos");
        Somar(Diferenca(j.Passes, j.PassesCertos), p.PasseErrado, "passe errado", "passes errados");
        Somar(j.DesarmesCertos, p.DesarmeCerto, "desarme certo", "desarmes certos");
        Somar(Diferenca(j.Desarmes, j.DesarmesCertos), p.DesarmeErrado, "desarme errado", "desarmes errados");
        Somar(j.Interceptacoes, p.Interceptacao, "interceptação", "interceptações");
        if (grupo == Defesa)
            Somar(j.Afastamentos, p.Afastamento, "afastamento", "afastamentos");
        if (grupo == Goleiro)
            Somar(j.Defesas, p.DefesaDoGoleiro, "defesa", "defesas");

        // Gols sofridos com ele em campo; sem os minutos, o placar final (e a decomposição diz por quê).
        var sofridos = c.GolsSofridosEmCampo ?? c.GolsSofridos;
        var obsSofridos = c.GolsSofridosEmCampo is null && c.PorQueOPlacar is not null
            ? $"pelo placar final: {c.PorQueOPlacar}"
            : null;
        // A versão 1 ia só pelo grupo (o MAT do grupo meio contava como meio): mantida igual para os jogos dela.
        var setor = p.Versao == 1 ? grupo : SetorDoPlacar(j.Posicao, grupo);
        var pesoSofrido = setor switch
        {
            Goleiro => p.GolSofridoGoleiro,
            Defesa => p.GolSofridoDefensor,
            Meio => p.GolSofridoMeio,
            _ => p.GolSofridoAtaque
        };
        Somar(sofridos, pesoSofrido, "gol sofrido em campo", "gols sofridos em campo", obsSofridos);
        if (sofridos == 0 && j.Minutos is int jogou && jogou >= p.MinutosParaSemSofrerGol)
        {
            var bonus = setor switch
            {
                Goleiro => p.SemSofrerGolGoleiro,
                Defesa => p.SemSofrerGolDefensor,
                Meio => p.SemSofrerGolMeio,
                Ataque => p.SemSofrerGolAtaque,
                _ => 0m
            };
            if (bonus != 0)
                parcelas.Add(new ParcelaNotaDaLiga(obsSofridos is null ? "sem sofrer gol" : $"sem sofrer gol ({obsSofridos})", bonus));
        }

        Somar(j.PenaltisPerdidos, p.PenaltiPerdido, "pênalti perdido", "pênaltis perdidos");
        Somar(j.PenaltisDefendidos, p.PenaltiDefendido, "pênalti defendido", "pênaltis defendidos");
        Somar(j.Faltas, p.Falta, "falta", "faltas");
        Somar(j.Impedimentos, p.Impedimento, "impedimento", "impedimentos");
        Somar(c.GolsContra, p.GolContra, "gol contra", "gols contra");
        Somar(c.Amarelos, p.CartaoAmarelo,"cartão amarelo", "cartões amarelos");
        Somar(c.Vermelhos, p.CartaoVermelho, "cartão vermelho", "cartões vermelhos");

        if (j.DistanciaDeDrible is decimal drible && drible > 0 && p.DistanciaDeDriblePorMetro != 0)
            parcelas.Add(new ParcelaNotaDaLiga($"{drible.ToString("0.#", Br)} m de drible", drible * p.DistanciaDeDriblePorMetro));
        if (j.VelocidadeMedia is decimal vel && vel > 0 && p.VelocidadeMediaPorKmH != 0)
            parcelas.Add(new ParcelaNotaDaLiga($"{vel.ToString("0.#", Br)} km/h de média", vel * p.VelocidadeMediaPorKmH));

        if (c.GolsPro > c.GolsSofridos && p.Vitoria != 0) parcelas.Add(new ParcelaNotaDaLiga("vitória", p.Vitoria));
        else if (c.GolsPro < c.GolsSofridos && p.Derrota != 0) parcelas.Add(new ParcelaNotaDaLiga("derrota", p.Derrota));

        var bruta = p.Base + parcelas.Sum(x => x.Valor);
        var nota = Math.Round(Math.Clamp(bruta, p.Minima, p.Maxima), 1, MidpointRounding.AwayFromZero);
        return new ResultadoNotaDaLiga(nota, parcelas);
    }

    /// <summary>Peso da assistência pela posição; sem peso próprio, o do grupo, com a observação para a decomposição.</summary>
    private static (decimal Peso, string? Obs) PesoDaAssistencia(string? posicao, string? grupo, PesosDaNotaDaLiga p)
    {
        var sigla = posicao?.Trim().ToUpperInvariant();
        if (sigla is not null && p.AssistenciaPorPosicao.TryGetValue(sigla, out var peso)) return (peso, null);

        var qual = string.IsNullOrEmpty(sigla) ? "sem posição" : $"posição {sigla} sem peso próprio";
        return grupo is not null && p.AssistenciaPorGrupo.TryGetValue(grupo, out var doGrupo)
            ? (doGrupo, $"{qual}: valor do grupo {grupo}")
            : (p.AssistenciaSemPosicao, $"{qual}: valor padrão");
    }

    /// <summary>Grupo do JSON; sem ele, deduzido da sigla da posição do PES.</summary>
    public static string? GrupoDe(string? grupo, string? posicao)
    {
        var g = grupo?.Trim().ToLowerInvariant();
        if (g is Goleiro or Defesa or Meio or Ataque) return g;
        return posicao?.Trim().ToUpperInvariant() switch
        {
            "GO" => Goleiro,
            "ZC" or "ZAG" or "LE" or "LD" => Defesa,
            "VOL" or "MLG" or "MLE" or "MLD" or "MAT" or "MC" or "ME" or "MD" => Meio,
            "SA" or "CA" or "PE" or "PD" or "PTE" or "PTD" => Ataque,
            _ => null
        };
    }

    /// <summary>"+1,0" / "−0,25": o sinal sempre aparece, com duas casas só quando precisa.</summary>
    public static string TextoParcela(decimal valor)
    {
        var abs = Math.Abs(valor).ToString(Math.Round(valor, 1) == valor ? "0.0" : "0.00", Br);
        return (valor < 0 ? "−" : "+") + abs;
    }
}

public sealed record ParcelaNotaDaLiga(string Descricao, decimal Valor);

public sealed record ResultadoNotaDaLiga(decimal Nota, IReadOnlyList<ParcelaNotaDaLiga> Parcelas);
