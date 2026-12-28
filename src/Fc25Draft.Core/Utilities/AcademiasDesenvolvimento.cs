using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Utilities;

/// <summary>Preço de um departamento (Nível III = custo total; do II para o III paga-se a diferença).</summary>
public sealed record DepartamentoRegras(DepartamentoAcademia Tipo, string Nome, decimal NivelII, decimal NivelIII, string Efeito);

/// <summary>
/// Regras da fase 2 do CBFV Academy System: PD, potencial dinâmico, departamentos e Pontos de Reputação
/// (regulamento definitivo de 03/12/2026 + decisões do usuário). Números só mudam com o usuário.
/// </summary>
public static class AcademiasDesenvolvimento
{
    public const int TetoPd = 8;
    public const int MaxPdPorAtributo = 4;
    public const int JogosMinimos = 5;
    public const double NotaDesempenho1 = 7.0;
    public const double NotaDesempenho2 = 8.0;

    /// <summary>Análise de Desempenho: régua mais baixa (decisão do usuário 03/12): média a partir de 6,5.</summary>
    public const double NotaAnalise = 6.5;

    public const int PotencialMinimo = 50;
    public const int PotencialMaximo = 99;

    public const string OrigemLivre = "ACADEMIA";
    public const string OrigemTecnico = "TECNICO";
    public const string OrigemFisico = "FISICO";

    // ── Departamentos ──────────────────────────────────────────────────────────

    public static readonly IReadOnlyList<DepartamentoRegras> Departamentos =
    [
        new(DepartamentoAcademia.CentroDeTreinamento, "Centro de Treinamento", 2_000_000m, 4_000_000m, "+1 PD estrutural"),
        new(DepartamentoAcademia.DesenvolvimentoTecnico, "Desenvolvimento Técnico", 1_500_000m, 3_000_000m, "+1 PD em Passe ou Finalização"),
        new(DepartamentoAcademia.PreparacaoFisica, "Preparação Física", 1_500_000m, 3_000_000m, "+1 PD no grupo Físico"),
        new(DepartamentoAcademia.AnaliseDeDesempenho, "Análise de Desempenho", 1_000_000m, 2_000_000m, "+1 PD com média ≥ 6,5"),
        new(DepartamentoAcademia.ObservacaoECaptacao, "Observação e Captação (Scout)", 1_500_000m, 3_000_000m,
            "relatórios de potencial: II = 1 por temporada (faixa); III = 2 (número exato)"),
    ];

    public static DepartamentoRegras Departamento(DepartamentoAcademia d) => Departamentos.First(x => x.Tipo == d);

    /// <summary>Custo total do nível (2 ou 3).</summary>
    public static decimal CustoTotal(DepartamentoAcademia d, int nivel) =>
        nivel >= 3 ? Departamento(d).NivelIII : Departamento(d).NivelII;

    /// <summary>Quanto falta pagar para chegar ao nível, já descontado o que foi pago.</summary>
    public static decimal CustoPara(DepartamentoAcademia d, int nivel, decimal jaPago) =>
        Math.Max(0m, CustoTotal(d, nivel) - jaPago);

    /// <summary>
    /// Nível II só vale para quem jogou 5+ partidas da Liga de Base; Nível III vale para todos (decisão do usuário 03/12).
    /// </summary>
    public static bool DepartamentoValePara(int nivel, int jogos) => nivel >= 3 || (nivel == 2 && jogos >= JogosMinimos);

    /// <summary>
    /// Nível que a academia SEM dono recebe de graça da CBFV num departamento: a média das academias com dono
    /// (sem = 0, II = 1, III = 2), arredondada para baixo (decisão do usuário 28/12). O Scout fica de fora: sem dono ninguém usa.
    /// </summary>
    public static int NivelPelaMedia(DepartamentoAcademia d, IReadOnlyCollection<int> niveisComDono)
    {
        if (d == DepartamentoAcademia.ObservacaoECaptacao || niveisComDono.Count == 0) return 0;
        var media = niveisComDono.Sum(n => n >= 3 ? 2 : n == 2 ? 1 : 0) / niveisComDono.Count;
        return media == 0 ? 0 : media + 1;
    }

    // ── Grupos de atributos (Art. 45: Técnico = Passe ou Finalização; Físico = grupo Físico) ─────

    private static readonly string[] NomesPasse =
        ["Passe Rasteiro", "Passe Alto", "Controle de Bola", "Drible", "Condução Firme", "Curva", "Bola Parada"];
    private static readonly string[] NomesFinalizacao = ["Finalização", "Força do Chute", "Cabeceio", "Talento Ofensivo"];
    private static readonly string[] NomesFisico = ["Velocidade", "Aceleração", "Impulsão", "Contato Físico", "Equilíbrio", "Resistência"];

    private static int[] Indices(IEnumerable<string> nomes) =>
        nomes.Select(n => AtributosPes.Todos.Select((a, i) => (a, i)).First(x => x.a.Nome == n).i).ToArray();

    public static readonly IReadOnlyList<int> AtributosTecnico = Indices(NomesPasse.Concat(NomesFinalizacao));
    public static readonly IReadOnlyList<int> AtributosFisico = Indices(NomesFisico);

    public static IReadOnlyList<int> AtributosDoEspecial(DepartamentoAcademia d) =>
        d == DepartamentoAcademia.PreparacaoFisica ? AtributosFisico : AtributosTecnico;

    public static string OrigemDoEspecial(DepartamentoAcademia d) =>
        d == DepartamentoAcademia.PreparacaoFisica ? OrigemFisico : OrigemTecnico;

    // ── PD por temporada ───────────────────────────────────────────────────────

    /// <summary>Art. 32: 15–17 = +2; 18–19 = +1; 20–23 = 0 (idade no início da temporada).</summary>
    public static int PdIdade(int idade) => idade <= 17 ? 2 : idade <= 19 ? 1 : 0;

    /// <summary>Art. 33: 90+ = +2; 80–89 = +1; 65–79 = 0; até 64 = −1.</summary>
    public static int PdPotencial(int potencial) => potencial >= 90 ? 2 : potencial >= 80 ? 1 : potencial >= 65 ? 0 : -1;

    /// <summary>Art. 34: com 5+ jogos, média ≥ 7,0 = +1; ≥ 8,0 = +2.</summary>
    public static int PdDesempenho(int jogos, double? media) =>
        jogos < JogosMinimos || media is not double m ? 0 : m >= NotaDesempenho2 ? 2 : m >= NotaDesempenho1 ? 1 : 0;

    /// <summary>
    /// Análise de Desempenho: média ≥ 6,5. Nível II exige 5+ jogos; Nível III vale com qualquer número de jogos (mas precisa
    /// ter jogado para ter média).
    /// </summary>
    public static int PdAnalise(int nivel, int jogos, double? media) =>
        nivel <= 1 || media is not double m || m < NotaAnalise || jogos == 0 ? 0
        : DepartamentoValePara(nivel, jogos) ? 1 : 0;

    public sealed record PdConta(int Base, int Idade, int Potencial, int Desempenho, int Centro, int Especial, int Analise, int Total)
    {
        public int Soma => Base + Idade + Potencial + Desempenho + Centro + Especial + Analise;

        /// <summary>PD especial que cabe no total (limitado pelo teto e pelos negativos).</summary>
        public int EspecialEfetivo => Math.Min(Especial, Total);
        public int Livres => Total - EspecialEfetivo;

        // ── Parte dos donos (decisão do Marcola 20/12/2026): o PD do potencial fica à parte, escondido, e vai pela
        // sugestão; os donos distribuem o resto. ──

        /// <summary>Total sem o PD do potencial (o que os donos distribuem), limitado a 0–8.</summary>
        public int TotalDosDonos => Math.Clamp(Soma - Potencial, 0, TetoPd);
        public int EspecialDosDonos => Math.Min(Especial, TotalDosDonos);
        public int LivresDosDonos => TotalDosDonos - EspecialDosDonos;
    }

    /// <param name="nivelEspecial">Maior nível entre Técnico e Físico (o atleta recebe um dos dois, não os dois).</param>
    public static PdConta Calcular(int pdBase, int idade, int potencial, int jogos, double? media,
        int nivelCentro, int nivelEspecial, int nivelAnalise)
    {
        var centro = nivelCentro >= 2 && DepartamentoValePara(nivelCentro, jogos) ? 1 : 0;
        var especial = nivelEspecial >= 2 && DepartamentoValePara(nivelEspecial, jogos) ? 1 : 0;
        var conta = new PdConta(pdBase, PdIdade(idade), PdPotencial(potencial), PdDesempenho(jogos, media), centro, especial,
            PdAnalise(nivelAnalise, jogos, media), 0);
        return conta with { Total = Math.Clamp(conta.Soma, 0, TetoPd) };
    }

    /// <summary>
    /// Sugestão de distribuição: o PD especial no atributo do grupo que mais pesa no overall da posição;
    /// os livres em rodízio pelos 4 atributos que mais pesam. Respeita 4 por atributo e o máximo 99.
    /// </summary>
    public static (int[] Livres, int? Especial) Sugerir(IReadOnlyList<int> valores, int pos, int? peUso, int? pePrecisao,
        int livres, DepartamentoAcademia? especial, int pdEspecial)
    {
        var pesos = OverallPes.Pesos(pos, valores, peUso, pePrecisao);
        int? escolhido = null;
        if (especial is DepartamentoAcademia d && pdEspecial > 0)
        {
            escolhido = AtributosDoEspecial(d)
                .Where(i => valores[i] < AtributosPes.Maximo)
                .OrderByDescending(i => pesos[i]).Cast<int?>().FirstOrDefault();
        }
        var dist = new int[OverallPes.NumAtributos];
        Acrescentar(dist, valores, pesos, escolhido, livres);
        return (dist, escolhido);
    }

    /// <summary>
    /// Junta a escolha dos donos com o PD do potencial (escondido deles): acrescenta pela sugestão o que falta para
    /// chegar a <paramref name="livresFinais"/> ou, se o potencial tira PD (até 64), tira dos atributos que menos pesam.
    /// </summary>
    public static int[] JuntarComPotencial(IReadOnlyList<int> valores, int pos, int? peUso, int? pePrecisao,
        IReadOnlyList<int> livresDosDonos, int? atributoEspecial, int livresFinais)
    {
        var pesos = OverallPes.Pesos(pos, valores, peUso, pePrecisao);
        var dist = livresDosDonos.ToArray();
        var falta = livresFinais - dist.Sum();
        if (falta > 0) Acrescentar(dist, valores, pesos, atributoEspecial, falta);
        foreach (var i in Enumerable.Range(0, dist.Length).OrderBy(i => pesos[i]).ToList())
        {
            while (falta < 0 && dist[i] > 0) { dist[i]--; falta++; }
        }
        return dist;
    }

    /// <summary>Põe <paramref name="quantos"/> PD em rodízio pelos 4 atributos que mais pesam e ainda cabem.</summary>
    private static void Acrescentar(int[] dist, IReadOnlyList<int> valores, IReadOnlyList<double> pesos, int? especial, int quantos)
    {
        bool Cabe(int i) => dist[i] + (especial == i ? 1 : 0) < MaxPdPorAtributo
                            && valores[i] + dist[i] + (especial == i ? 1 : 0) < AtributosPes.Maximo;

        var ordem = Enumerable.Range(0, dist.Length).OrderByDescending(i => pesos[i]).ToList();
        var restantes = quantos;
        while (restantes > 0)
        {
            var topo = ordem.Where(Cabe).Take(4).ToList();
            if (topo.Count == 0) break;
            foreach (var i in topo)
            {
                if (restantes == 0) break;
                if (!Cabe(i)) continue;
                dist[i]++;
                restantes--;
            }
        }
    }

    /// <summary>Confere uma distribuição. Devolve o problema ou nulo.</summary>
    public static string? Validar(IReadOnlyList<int> valores, IReadOnlyList<int> livres, int totalLivres, DepartamentoAcademia? especial,
        int pdEspecial, int? atributoEspecial)
    {
        if (livres.Count != OverallPes.NumAtributos) return "Distribuição inválida.";
        if (livres.Any(x => x < 0)) return "Quantidade negativa.";
        if (livres.Sum() != totalLivres) return $"Distribua exatamente {totalLivres} PD livre(s) (estão {livres.Sum()}).";
        if (pdEspecial > 0)
        {
            if (atributoEspecial is not int e || especial is not DepartamentoAcademia d) return "Escolha o atributo do PD do departamento.";
            if (!AtributosDoEspecial(d).Contains(e))
                return d == DepartamentoAcademia.PreparacaoFisica
                    ? "O PD da Preparação Física vai num atributo do grupo Físico."
                    : "O PD do Desenvolvimento Técnico vai num atributo de Passe ou Finalização.";
        }
        for (var i = 0; i < livres.Count; i++)
        {
            var n = livres[i] + (pdEspecial > 0 && atributoEspecial == i ? 1 : 0);
            if (n > MaxPdPorAtributo) return $"No máximo {MaxPdPorAtributo} PD em {AtributosPes.Todos[i].Nome}.";
            if (n > 0 && valores[i] + n > AtributosPes.Maximo) return $"{AtributosPes.Todos[i].Nome} passaria de {AtributosPes.Maximo}.";
        }
        return null;
    }

    public static int[] LerLivres(string? texto) =>
        string.IsNullOrWhiteSpace(texto)
            ? new int[OverallPes.NumAtributos]
            : texto.Split(',').Select(int.Parse).ToArray();

    public static string EscreverLivres(IReadOnlyList<int> livres) => string.Join(',', livres);

    // ── Potencial dinâmico ─────────────────────────────────────────────────────

    /// <summary>Art. 38: overall + bônus de idade (15–16 +15; 17–18 +12; 19–20 +9; 21–23 +6), entre 50 e 99.</summary>
    public static int PotencialInicial(int overall, int idade)
    {
        var bonus = idade <= 16 ? 15 : idade <= 18 ? 12 : idade <= 20 ? 9 : 6;
        return Math.Clamp(overall + bonus, PotencialMinimo, PotencialMaximo);
    }

    public sealed record PotencialMudanca(int Novo, int TemporadasSemPd, int PerdaARecuperar, string Motivo);

    /// <summary>
    /// Arts. 40–44, nesta ordem: abandono (0 jogos e 0 PD: −5); estagnação (0 PD: −2, e −4 a partir da 2ª seguida);
    /// com 5+ jogos e PD: +1 ou, se perdeu pontos antes, recuperação +2 (no lugar do +1). Fica entre 50 e 99.
    /// </summary>
    public static PotencialMudanca EvoluirPotencial(int potencial, int jogos, int pdRecebido, int semPdAntes, int perdaAntes)
    {
        if (pdRecebido <= 0)
        {
            var abandono = jogos == 0;
            var queda = abandono ? 5 : semPdAntes == 0 ? 2 : 4;
            var novo = Math.Max(PotencialMinimo, potencial - queda);
            var motivo = abandono
                ? "Abandono: nenhum jogo e nenhum PD (−5)"
                : semPdAntes == 0 ? "Estagnação: temporada sem PD (−2)" : "Estagnação: outra temporada sem PD (−4)";
            return new PotencialMudanca(novo, semPdAntes + 1, perdaAntes + (potencial - novo), motivo);
        }

        if (jogos < JogosMinimos)
            return new PotencialMudanca(potencial, 0, perdaAntes, $"Recebeu PD mas jogou menos de {JogosMinimos}: sem mudança");

        if (perdaAntes > 0)
        {
            var novo = Math.Min(PotencialMaximo, potencial + 2);
            return new PotencialMudanca(novo, 0, Math.Max(0, perdaAntes - 2), "Recuperação (+2)");
        }
        return new PotencialMudanca(Math.Min(PotencialMaximo, potencial + 1), 0, 0, "Evolução (+1)");
    }

    /// <summary>Faixa do potencial (scout Nível II).</summary>
    public static string Faixa(int potencial) => potencial >= 90 ? "90–99" : $"{potencial / 10 * 10}–{potencial / 10 * 10 + 9}";

    // ── Scout, premiação e captação (fase 3) ─────────────────────────────────────

    public const string ScoutDepartamento = "DEPARTAMENTO";
    public const string ScoutCampea = "CAMPEA";

    /// <summary>Relatórios por temporada do departamento de Observação e Captação (Art. 48). Sem departamento, nenhum.</summary>
    public static int RelatoriosDeScout(int nivel) => nivel >= 3 ? 2 : nivel == 2 ? 1 : 0;

    /// <summary>Nível III revela o número exato; Nível II (e a oportunidade da campeã sem o III) revela a faixa.</summary>
    public static bool ScoutExato(int nivel) => nivel >= 3;

    /// <summary>Prêmio da campeã da Liga de Base (Art. 52), no caixa da academia.</summary>
    public const decimal PremioCampea = 2_000_000m;

    /// <summary>Oportunidade extra de scout da campeã, na temporada seguinte (Art. 52).</summary>
    public const int RelatoriosExtrasDaCampea = 1;

    /// <summary>Indicações pendentes por academia ao mesmo tempo (decisão própria, para não encher a fila da CBFV).</summary>
    public const int MaxIndicacoesPendentes = 3;

    public const string IndicacaoPendente = "PENDENTE";
    public const string IndicacaoAprovada = "APROVADA";
    public const string IndicacaoRecusada = "RECUSADA";
    public const string IndicacaoCancelada = "CANCELADA";

    // ── Pontos de Reputação (Art. 16) ──────────────────────────────────────────

    public const string ReputacaoSerieA = "SERIE_A";
    public const string ReputacaoSerieB = "SERIE_B";
    public const string ReputacaoSelecao = "SELECAO";
    public const string ReputacaoOverall80 = "OVERALL_80";
    public const string ReputacaoOverall85 = "OVERALL_85";
    public const string ReputacaoNegociado = "NEGOCIADO";
    public const string ReputacaoCampea = "CAMPEA";
    public const string ReputacaoVice = "VICE";
    public const string ReputacaoAjuste = "AJUSTE";

    /// <summary>Negociado por valor superior a este dá PR.</summary>
    public const decimal ValorNegociacaoReputacao = 30_000_000m; // era 8 mi; 30 mi a pedido do Marcola em 20/12/2026

    public sealed record ReputacaoRegra(string Tipo, string Nome, int Pontos, bool PorAtleta);

    public static readonly IReadOnlyList<ReputacaoRegra> Reputacao =
    [
        new(ReputacaoSerieA, "Atleta promovido à Série A", 10, true),
        new(ReputacaoSerieB, "Atleta promovido à Série B", 6, true),
        new(ReputacaoSelecao, "Atleta na seleção da temporada da Liga de Base", 5, true),
        new(ReputacaoOverall80, "Atleta atinge overall 80 pela 1ª vez", 5, true),
        new(ReputacaoOverall85, "Atleta atinge overall 85 pela 1ª vez", 10, true),
        new(ReputacaoNegociado, "Atleta negociado por mais de 30 mi", 5, true),
        new(ReputacaoCampea, "Academia campeã da Liga de Base", 10, false),
        new(ReputacaoVice, "Academia vice-campeã da Liga de Base", 5, false),
        new(ReputacaoAjuste, "Ajuste da CBFV", 0, false),
    ];

    public static ReputacaoRegra RegraReputacao(string tipo) => Reputacao.First(r => r.Tipo == tipo);

    /// <summary>
    /// A seleção da temporada é "o mesmo fato" só dentro da temporada (Art. 16): o atleta pode entrar de novo no ano seguinte.
    /// Os outros marcos de atleta valem uma vez na vida.
    /// </summary>
    public static bool ReputacaoPorTemporada(string tipo) => tipo == ReputacaoSelecao;
}
