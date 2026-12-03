using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Utilities;

/// <summary>Números da categoria (fechados com o usuário em 03/12/2026).</summary>
public sealed record CategoriaAcademiaRegras(
    CategoriaAcademia Categoria,
    int Vagas,
    int PdBase,
    decimal ValorBase,
    decimal Manutencao,
    decimal TetoLance,
    decimal Imposto);

/// <summary>Regras do CBFV Academy System (fase 1). Números só mudam com o usuário.</summary>
public static class AcademiasRegras
{
    public const int IdadeMinima = 15;
    public const int IdadeMaxima = 23;
    public const int IdadeMinimaComplemento = 24;
    public const int IdadeMaximaComplemento = 25;
    public const int MaxComplementos = 4;
    public const int ElencoMinimoBase = 12;
    public const int TemporadasDaConcessao = 3;

    /// <summary>Draft: a liga paga ao caixa da academia este percentual do valor do jogador no site.</summary>
    public const decimal PercentualDraft = 0.15m;

    /// <summary>Leilão de atleta: parte do caixa da academia; o resto vai para os clubes donos.</summary>
    public const decimal PercentualLeilaoAcademia = 0.50m;

    /// <summary>1ª transferência entre clubes depois da saída da academia.</summary>
    public const decimal PercentualPrimeiraTransferencia = 0.10m;

    public static readonly IReadOnlyList<CategoriaAcademiaRegras> Categorias =
    [
        new(CategoriaAcademia.Elite, 18, 3, 35_000_000m, 2_000_000m, 45_000_000m, 0.20m),
        new(CategoriaAcademia.Nacional, 16, 2, 22_000_000m, 1_500_000m, 32_000_000m, 0.15m),
        new(CategoriaAcademia.Regional, 14, 1, 12_000_000m, 1_000_000m, 22_000_000m, 0.10m),
    ];

    public static CategoriaAcademiaRegras Da(CategoriaAcademia c) => Categorias.First(x => x.Categoria == c);

    public static string Nome(CategoriaAcademia c) => c switch
    {
        CategoriaAcademia.Elite => "Elite",
        CategoriaAcademia.Nacional => "Nacional",
        _ => "Regional"
    };

    /// <summary>As 10 academias = os 10 times da Liga de Base. Nomes alternativos casam o nome do time no site.</summary>
    public static readonly IReadOnlyList<(string Nome, CategoriaAcademia Categoria, string[] NomesDoTime)> Padrao =
    [
        ("Goiás", CategoriaAcademia.Elite, ["Goias"]),
        ("Bahia", CategoriaAcademia.Elite, ["Bahia"]),
        ("Criciúma", CategoriaAcademia.Nacional, ["Criciuma"]),
        ("Vila Nova", CategoriaAcademia.Nacional, ["Vila Nova"]),
        ("CRB", CategoriaAcademia.Nacional, ["CRB"]),
        ("Atlético PR", CategoriaAcademia.Regional, ["Atletico Paranaense", "Atletico PR", "Athletico Paranaense"]),
        ("Atlético MG", CategoriaAcademia.Regional, ["Atletico MG", "Atletico Mineiro"]),
        ("Fortaleza", CategoriaAcademia.Regional, ["Fortaleza EC", "Fortaleza"]),
        ("Ceará", CategoriaAcademia.Regional, ["Ceara"]),
        ("Brasiliense", CategoriaAcademia.Regional, ["Brasiliense FC", "Brasiliense"]),
    ];

    /// <summary>Desconto no pagamento da concessão pelos Pontos de Influência.</summary>
    public static decimal Desconto(int influencia) => influencia switch
    {
        <= 20 => 0.05m,
        <= 40 => 0.10m,
        <= 60 => 0.15m,
        <= 80 => 0.20m,
        _ => 0.25m
    };

    public static decimal ValorComDesconto(decimal lance, int influencia) =>
        decimal.Round(lance * (1 - Desconto(influencia)), 2, MidpointRounding.AwayFromZero);

    /// <summary>Quanto os clubes precisam ter no caixa para o lance: valor com desconto + 1ª manutenção.</summary>
    public static decimal SaldoExigido(CategoriaAcademia c, decimal lance, int influencia) =>
        ValorComDesconto(lance, influencia) + Da(c).Manutencao;

    /// <summary>Divide <paramref name="valor"/> entre administrador e parceiro pela contribuição (o administrador leva o arredondamento).</summary>
    public static (decimal Administrador, decimal Parceiro) Dividir(decimal valor, int percentualAdministrador, bool temParceiro)
    {
        if (!temParceiro) return (valor, 0m);
        var parceiro = decimal.Round(valor * (100 - percentualAdministrador) / 100m, 2, MidpointRounding.AwayFromZero);
        return (valor - parceiro, parceiro);
    }

    public sealed record InfluenciaEntrada(Guid TeamId, decimal Caixa, double? NotaPowerRanking);
    public sealed record InfluenciaCalculada(Guid TeamId, double IndiceCaixa, double IndiceEsportivo, int Influencia);

    /// <summary>
    /// Influência (0–100) = Índice de Caixa × 0,60 + Índice Esportivo × 0,40, normalizados entre os clubes:
    /// menos caixa e pior Power Ranking dão mais pontos; todos iguais → 50. Sem nota no PR, o clube conta como o pior.
    /// </summary>
    public static IReadOnlyList<InfluenciaCalculada> Influencia(IReadOnlyList<InfluenciaEntrada> clubes)
    {
        if (clubes.Count == 0) return [];
        var maxCaixa = clubes.Max(c => c.Caixa);
        var minCaixa = clubes.Min(c => c.Caixa);
        var notas = clubes.Where(c => c.NotaPowerRanking is not null).Select(c => c.NotaPowerRanking!.Value).ToList();
        var maxNota = notas.Count > 0 ? notas.Max() : 0;
        var minNota = notas.Count > 0 ? notas.Min() : 0;

        return clubes.Select(c =>
        {
            var indiceCaixa = maxCaixa == minCaixa ? 50.0 : (double)((maxCaixa - c.Caixa) / (maxCaixa - minCaixa)) * 100.0;
            var nota = c.NotaPowerRanking ?? minNota;
            var indiceEsportivo = maxNota == minNota ? 50.0 : (maxNota - nota) / (maxNota - minNota) * 100.0;
            var influencia = (int)Math.Round(indiceCaixa * 0.60 + indiceEsportivo * 0.40, MidpointRounding.AwayFromZero);
            return new InfluenciaCalculada(c.TeamId, Math.Round(indiceCaixa, 1), Math.Round(indiceEsportivo, 1), Math.Clamp(influencia, 0, 100));
        }).ToList();
    }

    public sealed record Passagem(Guid AcademiaId, DateTime Entrada, DateTime? Saida);

    /// <summary>
    /// Divide <paramref name="valor"/> entre as academias pelo tempo de formação (dias em cada uma; mínimo 1 dia).
    /// A última academia leva o arredondamento.
    /// </summary>
    public static IReadOnlyList<(Guid AcademiaId, decimal Valor)> DividirPelaFormacao(decimal valor, IReadOnlyList<Passagem> passagens, DateTime agora)
    {
        var dias = passagens
            .GroupBy(p => p.AcademiaId)
            .Select(g => (AcademiaId: g.Key, Dias: g.Sum(p => Math.Max(1.0, ((p.Saida ?? agora) - p.Entrada).TotalDays)),
                          Ultima: g.Max(p => p.Entrada)))
            .OrderBy(x => x.Ultima)
            .ToList();
        if (dias.Count == 0) return [];
        var total = dias.Sum(d => d.Dias);
        var partes = new List<(Guid, decimal)>();
        var distribuido = 0m;
        for (var i = 0; i < dias.Count; i++)
        {
            var parte = i == dias.Count - 1
                ? valor - distribuido
                : decimal.Round(valor * (decimal)(dias[i].Dias / total), 2, MidpointRounding.AwayFromZero);
            distribuido += parte;
            partes.Add((dias[i].AcademiaId, parte));
        }
        return partes;
    }
}
