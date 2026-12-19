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

/// <summary>Regras do CBFV Academy System (regulamento definitivo de 03/12/2026). Números só mudam com o usuário.</summary>
public static class AcademiasRegras
{
    public const int IdadeMinima = 15;
    public const int IdadeMaxima = 23;
    public const int IdadeMinimaComplemento = 24;
    public const int IdadeMaximaComplemento = 27;
    /// <summary>No sorteio dos complementos, os de 24–25 vêm antes; 26 e 27 só se faltar gente (pedido de 18/12/2026).</summary>
    public const int IdadePreferidaComplemento = 25;
    public const int MaxComplementos = 4;
    public const int ElencoMinimoBase = 12;
    /// <summary>
    /// A concessão não tem prazo: fica com os donos até alguém comprar (revenda) ou a CBFV tirar (encerrar).
    /// Gravada com esta temporada final para as consultas de "concessão ativa" continuarem iguais.
    /// </summary>
    public const int ConcessaoSemFim = 9999;

    /// <summary>Leilão aberto da concessão: um lance novo supera o maior em pelo menos isto (no teto, dá para igualar).</summary>
    public const decimal IncrementoLanceConcessao = 500_000m;

    /// <summary>Lance que passa à frente com até isto para fechar empurra o fechamento em <see cref="ProrrogacaoLeilao"/>.</summary>
    public static readonly TimeSpan JanelaProrrogacao = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ProrrogacaoLeilao = TimeSpan.FromMinutes(15);

    /// <summary>Lance mínimo para superar com dinheiro: o maior + o incremento (sem passar do teto); sem lances, o valor base.</summary>
    public static decimal LanceMinimo(decimal valorBase, decimal teto, decimal? maior) =>
        maior is decimal m ? Math.Min(m + IncrementoLanceConcessao, teto) : valorBase;

    /// <summary>
    /// Passa à frente de quem lidera: o mesmo valor com influência maior, ou pelo menos o incremento a mais
    /// (no teto, só o mesmo valor com influência maior).
    /// </summary>
    public static bool PassaAFrente(decimal valor, int influencia, decimal valorLider, int influenciaLider, decimal teto) =>
        (valor == valorLider && influencia > influenciaLider)
        || (valor > valorLider && valor >= Math.Min(valorLider + IncrementoLanceConcessao, teto));

    /// <summary>"desde 2011" (sem prazo) ou "2011–2013" (concessões antigas, com fim).</summary>
    public static string Periodo(int inicio, int fim) => fim >= ConcessaoSemFim ? $"desde {inicio}" : $"{inicio}–{fim}";

    /// <summary>"sem prazo" ou "até 2013".</summary>
    public static string Ate(int fim) => fim >= ConcessaoSemFim ? "sem prazo" : $"até {fim}";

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

    /// <summary>
    /// Desconto no pagamento da concessão pelos Pontos de Influência (tabela nova de 17/12/2026):
    /// 0–2 → 0% · 3–19 → 3% · 20–29 → 5% · 30–49 → 10% · 50–69 → 15% · 70–81 → 20% · 82–89 → 25% · 90+ → 30%.
    /// </summary>
    public static decimal Desconto(int influencia) => influencia switch
    {
        < 3 => 0m,
        < 20 => 0.03m,
        < 30 => 0.05m,
        < 50 => 0.10m,
        < 70 => 0.15m,
        < 82 => 0.20m,
        < 90 => 0.25m,
        _ => 0.30m
    };

    /// <summary>A tabela de <see cref="Desconto"/> em texto, para as telas.</summary>
    public const string TabelaDesconto = "0–2 → 0% · 3–19 → 3% · 20–29 → 5% · 30–49 → 10% · 50–69 → 15% · 70–81 → 20% · 82–89 → 25% · 90–100 → 30%";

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

    /// <summary>Sobe e desce: por sócio, até 2 jogadores do clube descem (até 23 anos e 84 de overall) e 1 atleta sobe.</summary>
    public const int DescidasPorSocio = 2;
    public const int SubidasPorSocio = 1;
    public const int IdadeMaximaDescida = 23;
    public const int OverallMaximoDescida = 84;

    /// <summary>Proteção no draft (19/12/2026): quantos atletas cada categoria protege por draft.</summary>
    public static int ProtecoesNoDraft(CategoriaAcademia categoria) => categoria switch
    {
        CategoriaAcademia.Elite => 4,
        CategoriaAcademia.Nacional => 2,
        _ => 1
    };

    /// <summary>Compra facilitada: até 2 por sócio a cada fim de temporada, pagando 50% do valor no site.</summary>
    public const int ComprasFacilitadasPorSocio = 2;
    public const decimal PercentualCompraFacilitada = 0.50m;

    /// <summary>Compra por proposta: no mínimo 80% do valor no site; metade para a academia, metade para os sócios.</summary>
    public const decimal PercentualMinimoProposta = 0.80m;
    public const decimal PercentualPropostaAcademia = 0.50m;

    /// <summary>
    /// Na compra facilitada da dupla, o que é pago (os 50% e a multa) vai metade ao caixa da academia e metade ao outro
    /// sócio; sozinho, tudo ao caixa da academia. Devolve (academia, outro sócio).
    /// </summary>
    public static (decimal Academia, decimal OutroSocio) DividirCompraFacilitada(decimal valor, bool temOutroSocio)
    {
        if (!temOutroSocio) return (valor, 0m);
        var outro = decimal.Round(valor / 2, 2, MidpointRounding.AwayFromZero);
        return (valor - outro, outro);
    }

    /// <summary>
    /// Compra por proposta: 50% ao caixa da academia e 50% aos sócios (metade para cada na dupla). Devolve (academia,
    /// administrador, parceiro).
    /// </summary>
    public static (decimal Academia, decimal Administrador, decimal Parceiro) DividirProposta(decimal valor, bool temParceiro)
    {
        var academia = decimal.Round(valor * PercentualPropostaAcademia, 2, MidpointRounding.AwayFromZero);
        var socios = valor - academia;
        if (!temParceiro) return (academia, socios, 0m);
        var parceiro = decimal.Round(socios / 2, 2, MidpointRounding.AwayFromZero);
        return (academia, socios - parceiro, parceiro);
    }

    /// <summary>Divisão dos custos de uma concessão nova com parceiro (pedido de 18/12/2026): metade para cada.</summary>
    public const int PercentualInicialDaDupla = 50;

    /// <summary>
    /// O que o caixa da academia não cobre, dividido entre os donos pela divisão da dupla; quem não tem a parte dele
    /// disponível, o outro sócio cobre o que faltar (se tiver). Devolve o que cada um paga e o que ninguém conseguiu pagar.
    /// </summary>
    public static (decimal Administrador, decimal Parceiro, decimal NaoPago) DividirComAjuda(decimal valor, int percentualAdministrador,
        bool temParceiro, decimal disponivelAdministrador, decimal disponivelParceiro)
    {
        var (a, p) = Dividir(valor, percentualAdministrador, temParceiro);
        var dispA = Math.Max(0m, disponivelAdministrador);
        var dispP = temParceiro ? Math.Max(0m, disponivelParceiro) : 0m;
        var pagaA = Math.Min(a, dispA);
        var pagaP = Math.Min(p, dispP);
        var cobreP = Math.Min(a - pagaA, dispP - pagaP);   // o parceiro cobre o que faltou ao administrador
        var cobreA = Math.Min(p - pagaP, dispA - pagaA);   // e vice-versa
        pagaA += cobreA;
        pagaP += cobreP;
        return (pagaA, pagaP, valor - pagaA - pagaP);
    }

    public sealed record InfluenciaEntrada(Guid TeamId, decimal Caixa, int Reputacao);
    public sealed record InfluenciaCalculada(Guid TeamId, double IndiceCaixa, double IndiceReputacao, int Influencia);

    /// <summary>
    /// Influência (0–100) = (Índice de Reputação + Índice de Caixa) ÷ 2 (Art. 13), normalizados entre os clubes:
    /// mais PR e menos caixa dão mais pontos; todos iguais num indicador → 50 nele. Arredonda para o inteiro mais próximo.
    /// </summary>
    public static IReadOnlyList<InfluenciaCalculada> Influencia(IReadOnlyList<InfluenciaEntrada> clubes)
    {
        if (clubes.Count == 0) return [];
        var maxCaixa = clubes.Max(c => c.Caixa);
        var minCaixa = clubes.Min(c => c.Caixa);
        var maxPr = clubes.Max(c => c.Reputacao);
        var minPr = clubes.Min(c => c.Reputacao);

        return clubes.Select(c =>
        {
            var indiceCaixa = maxCaixa == minCaixa ? 50.0 : (double)((maxCaixa - c.Caixa) / (maxCaixa - minCaixa)) * 100.0;
            var indiceReputacao = maxPr == minPr ? 50.0 : (c.Reputacao - minPr) * 100.0 / (maxPr - minPr);
            var influencia = (int)Math.Round((indiceCaixa + indiceReputacao) / 2, MidpointRounding.AwayFromZero);
            return new InfluenciaCalculada(c.TeamId, Math.Round(indiceCaixa, 1), Math.Round(indiceReputacao, 1), Math.Clamp(influencia, 0, 100));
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
