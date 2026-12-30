using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Pesos e limites da Diretoria. Ficam aqui para a página mostrar exatamente os mesmos
/// critérios usados no cálculo.
/// </summary>
public static class DiretoriaCriterios
{
    // Expectativa de cada time na liga (nota de 0 a 100). Somam 100.
    public const int PesoHistorico = 70;
    public const int PesoElenco = 30;

    /// <summary>Quantas temporadas anteriores entram no histórico.</summary>
    public const int TemporadasNoHistorico = 3;

    /// <summary>A temporada anterior vale este tanto; as outras valem 1.</summary>
    public const int PesoTemporadaAnterior = 2;

    /// <summary>Força do elenco = média de overall dos 11 melhores.</summary>
    public const int JogadoresNoXI = 11;

    // Série A, pela posição esperada: favoritos brigam pelo título, os seguintes pela parte de cima
    // e o resto precisa escapar do playoff (o limite sai das zonas da liga).
    public const int FavoritosAte = 3;
    public const int MetaFavoritos = 3;
    public const int ParteDeCimaAte = 6;
    public const int MetaParteDeCima = 5;

    /// <summary>Série A: terminar este tanto acima do limite da meta (ou ser campeão) é superar.</summary>
    public const int PosicoesParaSuperar = 2;

    // Copa, pelo pote do sorteio. Potes seguintes ficam sem meta: passar de fase é lucro.
    public const FasePremiacao MetaPote1 = FasePremiacao.Semifinal;
    public const FasePremiacao MetaPote2 = FasePremiacao.Quartas;

    // Confiança da diretoria (0 a 100).
    /// <summary>Clube com técnico novo (ou sem temporada anterior com diretoria) começa daqui.</summary>
    public const double ConfiancaInicial = 65;
    public const double K = 12;

    /// <summary>
    /// A partir desta temporada valem as regras novas: a confiança passa de uma temporada para a outra
    /// (zera só com técnico novo) e a chance de cada jogo leva em conta a divisão, a posição esperada e a
    /// tabela, além do Elo; clássico pesa mais. As temporadas antes dela ficam como foram.
    /// </summary>
    public const int RegrasNovasDesde = 2011;

    /// <summary>Peso do Elo na chance de vitória; o resto vem da posição (divisão, meta e tabela). Em %.</summary>
    public const int PesoEloNaChance = 50;

    /// <summary>
    /// Diferença de posições (na régua única A + B) que leva a chance a 10 contra 1 (≈ 91%).
    /// Maior = chances mais equilibradas.
    /// </summary>
    public const double EscalaPosicoes = 15;

    /// <summary>Na régua única, o 1º da Série B fica este tanto de posições abaixo do último da A.</summary>
    public const int DistanciaEntreSeries = 2;

    /// <summary>
    /// A tabela vai ganhando peso sobre a posição esperada: com J jogos ela vale J / (J + este número).
    /// Com 6 jogos, metade; no fim de uma liga de 9 rodadas, 60%.
    /// </summary>
    public const double JogosParaTabelaValerMetade = 6;

    /// <summary>Clássico (treinadores rivais): a variação do jogo é multiplicada por isto…</summary>
    public const double MultiplicadorClassico = 1.5;
    /// <summary>…e quem vence ganha (quem perde perde) mais este tanto.</summary>
    public const double BonusClassico = 2;

    public const double LimitePrestigiado = 80;
    public const double LimiteEstavel = 50;
    public const double LimiteSobObservacao = 35;
    public const double LimitePressionado = 20;

    // Ultimato: ao cair para "cadeira balançando", a diretoria exige pontos num prazo de jogos.
    public const int UltimatoPontos = 4;
    public const int UltimatoJogos = 3;

    /// <summary>Recusado o pedido de demissão, a confiança vai para este valor (voto de confiança).</summary>
    public const double ConfiancaVotoDeConfianca = 35;

    /// <summary>Depois do voto de confiança, quantos jogos sem ultimato novo.</summary>
    public const int JogosDeCarencia = 3;
}

public enum FaixaConfianca
{
    CadeiraBalancando = 0,
    Pressionado = 1,
    SobObservacao = 2,
    Estavel = 3,
    Prestigiado = 4
}

public enum SituacaoMeta
{
    EmAndamento = 0,
    Cumprida,
    Superada,
    Fracassada,
    /// <summary>Copa, potes de baixo: não havia meta e o time não passou de fase.</summary>
    SemMeta
}

/// <summary>Posição final de um time numa liga de uma temporada anterior.</summary>
/// <param name="TimesNaSerieA">Tamanho da Série A naquela temporada: na conta, o 1º da B vem logo depois do último da A.</param>
public record DiretoriaHistoricoInput(Guid TimeId, int Temporada, Divisao Divisao, int Posicao, int TimesNaSerieA);

/// <summary>Meta calculada para um time numa liga.</summary>
/// <param name="MediaHistorico">Posição média no histórico (contando a B depois da A); nulo sem histórico.</param>
public record MetaLigaCalculada(
    Guid TimeId, int PosicaoEsperada, double Nota, int MetaPosicao, double? MediaHistorico, double ForcaXI);

/// <summary>
/// Jogo encerrado da temporada, com a chance de vitória do mandante pelo Elo de antes do jogo.
/// Pênaltis contam como empate (vale o placar do tempo normal), igual ao resto do site.
/// </summary>
/// <param name="TabelaLigaId">Jogo de pontos corridos de uma liga (entra na tabela dela); nulo na Copa, playoff e mata-mata.</param>
/// <param name="Classico">Jogo entre treinadores rivais (ver <see cref="Classicos"/>).</param>
/// <param name="WO">W.O.: só entra na tabela, não mexe na confiança.</param>
public record DiretoriaJogoInput(
    Guid PartidaId, string Competicao, DateTime Data,
    Guid CasaId, Guid ForaId, int GolsCasa, int GolsFora, double EsperadoCasa,
    Guid? TabelaLigaId = null, bool Classico = false, bool WO = false);

/// <summary>Onde a diretoria espera ver o time na temporada: a liga dele e a posição esperada da meta.</summary>
public record DiretoriaReferencia(Guid LigaId, Divisao Divisao, int PosicaoEsperada);

/// <summary>
/// O que a confiança de uma temporada precisa além dos jogos.
/// </summary>
/// <param name="Iniciais">Confiança de cada time no começo (herdada da temporada anterior); sem valor, <see cref="DiretoriaCriterios.ConfiancaInicial"/>.</param>
/// <param name="Referencias">Liga e posição esperada de cada time; time sem referência fica só com o Elo.</param>
/// <param name="TimesNaSerieA">Tamanho da Série A: na régua única o 1º da B vem depois do último da A.</param>
/// <param name="RegrasNovas">Falso nas temporadas antes de <see cref="DiretoriaCriterios.RegrasNovasDesde"/>: só Elo, sem clássico.</param>
public record DiretoriaContexto(
    IReadOnlyDictionary<Guid, double>? Iniciais = null,
    IReadOnlyDictionary<Guid, DiretoriaReferencia>? Referencias = null,
    int TimesNaSerieA = 0,
    bool RegrasNovas = true)
{
    public double Inicial(Guid timeId) =>
        Iniciais is not null && Iniciais.TryGetValue(timeId, out var v) ? v : DiretoriaCriterios.ConfiancaInicial;
}

/// <summary>Como a confiança de um time ficou depois de um jogo (ou de um <see cref="Evento"/> da diretoria).</summary>
/// <param name="Evento">Nulo num jogo; num ajuste da diretoria, o que aconteceu (sem partida nem adversário).</param>
/// <param name="Chance">Num jogo: a chance do time (0 a 1, empate vale meio) que a diretoria esperava.</param>
/// <param name="Classico">Num jogo: foi clássico.</param>
public record PontoConfianca(
    Guid PartidaId, string Competicao, DateTime Data, Guid AdversarioId,
    int GolsPro, int GolsContra, double Variacao, double Valor, EventoDiretoria? Evento = null,
    double? Chance = null, bool Classico = false);

public enum EventoDiretoria
{
    /// <summary>Pedido de demissão recusado: a confiança vai para o voto de confiança.</summary>
    VotoDeConfianca = 1,
    /// <summary>Pedido aceito: o técnico novo começa com a confiança inicial.</summary>
    NovoTecnico = 2,
    /// <summary>O clube vendeu ou trocou um ídolo: a confiança cai <see cref="IdolosCriterios.SaidaNaConfianca"/>.</summary>
    SaidaDeIdolo = 3,
    /// <summary>O treinador falou com a imprensa: a confiança sobe o que a coletiva valia (<see cref="DiretoriaAjusteInput.Valor"/>).</summary>
    Coletiva = 4
}

/// <summary>
/// Ajuste da confiança de um time num momento (decisão sobre um pedido de demissão, saída de um ídolo).
/// <paramref name="Detalhe"/>: o nome do ídolo, na saída de ídolo. <paramref name="Valor"/>: quanto a coletiva rendeu.
/// </summary>
public record DiretoriaAjusteInput(Guid TimeId, DateTime Data, EventoDiretoria Evento, string? Detalhe = null, double Valor = 0);

public enum SituacaoUltimato
{
    EmAndamento = 0,
    Cumprido,
    Fracassado
}

/// <summary>Ultimato da diretoria: começa no jogo que levou à cadeira balançando e vale para os jogos seguintes.</summary>
/// <param name="PartidaFinalId">Jogo que cumpriu ou fez fracassar o ultimato; nulo em andamento.</param>
public record UltimatoCalculado(
    Guid TimeId, Guid PartidaOrigemId, DateTime Inicio, int Pontos, int Jogos,
    SituacaoUltimato Situacao, Guid? PartidaFinalId, DateTime? Fim)
{
    public int JogosRestantes => DiretoriaCriterios.UltimatoJogos - Jogos;
}

public static class Diretoria
{
    // ── Metas ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Metas de uma liga: cada time ganha uma nota (histórico + elenco), a nota vira posição esperada
    /// e a posição esperada vira meta. Na Série B todo mundo tem a mesma meta: subir.
    /// </summary>
    public static IReadOnlyList<MetaLigaCalculada> MetasDaLiga(
        int temporada,
        Divisao divisao,
        LigaRegraZonas regra,
        IReadOnlyDictionary<Guid, double> forcaXIPorTime,
        IEnumerable<DiretoriaHistoricoInput> historico)
    {
        var times = forcaXIPorTime.Keys.ToList();
        if (times.Count == 0) return Array.Empty<MetaLigaCalculada>();

        var medias = MediasHistorico(temporada, times, historico);

        // Sem histórico nenhum o time conta como o pior do grupo nessa parte da nota.
        var comHistorico = medias.Where(m => m.Value is not null).ToDictionary(m => m.Key, m => m.Value!.Value);
        var notaHistorico = Escala(comHistorico, menorEhMelhor: true);
        var notaElenco = Escala(forcaXIPorTime, menorEhMelhor: false);

        var ordenados = times
            .Select(id => (
                TimeId: id,
                Nota: (notaHistorico.GetValueOrDefault(id, 0) * DiretoriaCriterios.PesoHistorico
                       + notaElenco[id] * DiretoriaCriterios.PesoElenco) / 100.0))
            .OrderByDescending(x => x.Nota)
            .ThenByDescending(x => forcaXIPorTime[x.TimeId])
            .ToList();

        var total = times.Count;
        return ordenados
            .Select((x, i) => new MetaLigaCalculada(
                x.TimeId, i + 1, Math.Round(x.Nota, 1),
                MetaPelaPosicaoEsperada(divisao, regra, i + 1, total),
                medias[x.TimeId] is double m ? Math.Round(m, 2) : null,
                Math.Round(forcaXIPorTime[x.TimeId], 2)))
            .ToArray();
    }

    /// <summary>Série B: subir (zona de acesso, direto ou playoff). Série A: faixa pela posição esperada.</summary>
    public static int MetaPelaPosicaoEsperada(Divisao divisao, LigaRegraZonas regra, int posicaoEsperada, int totalTimes)
    {
        if (divisao == Divisao.SerieB)
            return Math.Max(1, regra.VagasDiretas + regra.VagasPlayoff);

        var limite = LimiteSerieA(regra, totalTimes);
        if (posicaoEsperada <= DiretoriaCriterios.FavoritosAte) return Math.Min(DiretoriaCriterios.MetaFavoritos, limite);
        if (posicaoEsperada <= DiretoriaCriterios.ParteDeCimaAte) return Math.Min(DiretoriaCriterios.MetaParteDeCima, limite);
        return limite;
    }

    /// <summary>Série A: última posição fora do playoff e da queda.</summary>
    public static int LimiteSerieA(LigaRegraZonas regra, int totalTimes)
    {
        var limite = totalTimes - regra.VagasDiretas - regra.VagasPlayoff;
        return limite >= 1 ? limite : totalTimes;
    }

    /// <summary>
    /// Meta na Copa. Com grupos, pelo pote (pote 1 semifinal, pote 2 quartas). Na fase de liga os potes
    /// são só dois, então vale o ranking do sorteio: 1º ao 4º semifinal, 5º ao 8º quartas, como antes.
    /// </summary>
    public static FasePremiacao? MetaDaCopa(int pote, int? rankingNaFaseDeLiga = null) => rankingNaFaseDeLiga switch
    {
        int r when r <= 4 => DiretoriaCriterios.MetaPote1,
        int r when r <= 8 => DiretoriaCriterios.MetaPote2,
        int => null,
        null => pote switch
        {
            1 => DiretoriaCriterios.MetaPote1,
            2 => DiretoriaCriterios.MetaPote2,
            _ => null
        }
    };

    /// <summary>
    /// Posição média nas últimas temporadas antes de <paramref name="temporada"/>, a anterior com peso maior.
    /// A Série B entra depois da A (1º da B = último da A + 1).
    /// </summary>
    private static Dictionary<Guid, double?> MediasHistorico(int temporada, IReadOnlyList<Guid> times, IEnumerable<DiretoriaHistoricoInput> historico)
    {
        var anteriores = historico.Where(h => h.Temporada < temporada).ToList();
        var temporadas = anteriores.Select(h => h.Temporada).Distinct()
            .OrderByDescending(t => t)
            .Take(DiretoriaCriterios.TemporadasNoHistorico)
            .ToList();
        var maisRecente = temporadas.Count > 0 ? temporadas[0] : (int?)null;

        var medias = new Dictionary<Guid, double?>();
        foreach (var id in times)
        {
            double soma = 0, pesos = 0;
            foreach (var h in anteriores.Where(h => h.TimeId == id && temporadas.Contains(h.Temporada)))
            {
                var peso = h.Temporada == maisRecente ? DiretoriaCriterios.PesoTemporadaAnterior : 1;
                var geral = h.Divisao == Divisao.SerieB ? h.TimesNaSerieA + h.Posicao : h.Posicao;
                soma += geral * peso;
                pesos += peso;
            }
            medias[id] = pesos > 0 ? soma / pesos : null;
        }

        return medias;
    }

    /// <summary>O melhor do grupo fica com 100 e o pior com 0; todos iguais ficam com 50.</summary>
    private static Dictionary<Guid, double> Escala(IReadOnlyDictionary<Guid, double> valores, bool menorEhMelhor)
    {
        if (valores.Count == 0) return new Dictionary<Guid, double>();

        var min = valores.Values.Min();
        var max = valores.Values.Max();
        if (max - min < 1e-9) return valores.ToDictionary(v => v.Key, _ => 50.0);

        return valores.ToDictionary(
            v => v.Key,
            v => (menorEhMelhor ? max - v.Value : v.Value - min) * 100 / (max - min));
    }

    // ── Avaliação ──────────────────────────────────────────────────────────

    /// <summary>
    /// Série A: dentro da meta cumpre; <see cref="DiretoriaCriterios.PosicoesParaSuperar"/> acima dela, ou campeão, supera.
    /// Série B: subir (direto ou no playoff) supera; ir ao playoff e perder cumpre.
    /// </summary>
    /// <param name="subiuNoPlayoff">Série B, time na zona de playoff: resultado do playoff de acesso (nulo = ainda não jogado).</param>
    public static SituacaoMeta AvaliarLiga(
        Divisao divisao, LigaRegraZonas regra, int metaPosicao, int posicao, bool encerrada, bool? subiuNoPlayoff)
    {
        if (!encerrada) return SituacaoMeta.EmAndamento;

        if (divisao == Divisao.SerieB)
        {
            if (posicao <= regra.VagasDiretas || posicao == 1) return SituacaoMeta.Superada;
            if (posicao > metaPosicao) return SituacaoMeta.Fracassada;
            return subiuNoPlayoff switch
            {
                true => SituacaoMeta.Superada,
                false => SituacaoMeta.Cumprida,
                null => SituacaoMeta.EmAndamento
            };
        }

        if (posicao == 1 || posicao <= metaPosicao - DiretoriaCriterios.PosicoesParaSuperar) return SituacaoMeta.Superada;
        return posicao <= metaPosicao ? SituacaoMeta.Cumprida : SituacaoMeta.Fracassada;
    }

    /// <summary>
    /// Copa: chegar à fase da meta cumpre (já garantido, mesmo com o time vivo); ir além supera.
    /// Sem meta, chegar às quartas supera.
    /// </summary>
    /// <param name="alcancada">Fase mais longe a que o time chegou (quem ainda vai jogar uma fase já chegou nela).</param>
    public static SituacaoMeta AvaliarCopa(FasePremiacao? meta, FasePremiacao alcancada, bool aindaVivo)
    {
        var alvo = meta ?? FasePremiacao.Quartas;
        var superar = meta is null ? alvo : (FasePremiacao)((int)alvo - 1);

        if (alcancada <= superar) return SituacaoMeta.Superada;
        if (meta is not null && alcancada <= alvo) return SituacaoMeta.Cumprida;
        if (aindaVivo) return SituacaoMeta.EmAndamento;
        return meta is null ? SituacaoMeta.SemMeta : SituacaoMeta.Fracassada;
    }

    // ── Confiança ──────────────────────────────────────────────────────────

    /// <summary>
    /// Confiança de cada time depois de cada jogo: começa no valor herdado da temporada anterior
    /// (ou em <see cref="DiretoriaCriterios.ConfiancaInicial"/>) e anda K × (resultado − chance esperada)
    /// × peso da goleada, entre 0 e 100. Nas regras novas a chance mistura o Elo com a posição
    /// (<see cref="ChancePelaPosicao"/>) e o clássico pesa mais. Os jogos precisam vir na ordem em que foram disputados.
    /// </summary>
    public static Dictionary<Guid, List<PontoConfianca>> Confianca(
        IEnumerable<DiretoriaJogoInput> jogosEmOrdem, IEnumerable<DiretoriaAjusteInput>? ajustes = null,
        DiretoriaContexto? contexto = null)
    {
        var ctx = contexto ?? new DiretoriaContexto(RegrasNovas: false);
        var pontos = new Dictionary<Guid, List<PontoConfianca>>();
        double Atual(Guid id) =>
            pontos.TryGetValue(id, out var lista) && lista.Count > 0 ? lista[^1].Valor : ctx.Inicial(id);

        var tabelas = new TabelasDaTemporada(ctx);

        void Registrar(DiretoriaJogoInput j, Guid timeId, Guid adversario, int pro, int contra, double variacao, double chance)
        {
            var antes = Atual(timeId);
            var depois = Math.Clamp(antes + variacao, 0, 100);
            if (!pontos.TryGetValue(timeId, out var lista)) pontos[timeId] = lista = new List<PontoConfianca>();
            lista.Add(new PontoConfianca(j.PartidaId, j.Competicao, j.Data, adversario, pro, contra,
                Math.Round(depois - antes, 1), Math.Round(depois, 1), null,
                Math.Round(chance, 3), ctx.RegrasNovas && j.Classico));
        }

        // Ajustes entram na linha do tempo depois dos jogos que já tinham acontecido na hora da decisão.
        var pendentes = new Queue<DiretoriaAjusteInput>((ajustes ?? Array.Empty<DiretoriaAjusteInput>()).OrderBy(a => a.Data));

        void AplicarAjustesAte(DateTime? data)
        {
            while (pendentes.Count > 0 && (data is null || pendentes.Peek().Data <= data))
            {
                var a = pendentes.Dequeue();
                var antes = Atual(a.TimeId);
                var depois = a.Evento switch
                {
                    EventoDiretoria.VotoDeConfianca => DiretoriaCriterios.ConfiancaVotoDeConfianca,
                    EventoDiretoria.SaidaDeIdolo => Math.Clamp(antes + IdolosCriterios.SaidaNaConfianca, 0, 100),
                    EventoDiretoria.Coletiva => Math.Clamp(antes + a.Valor, 0, 100),
                    _ => DiretoriaCriterios.ConfiancaInicial
                };
                if (!pontos.TryGetValue(a.TimeId, out var lista)) pontos[a.TimeId] = lista = new List<PontoConfianca>();
                lista.Add(new PontoConfianca(Guid.Empty, NomeDoEvento(a.Evento, a.Detalhe), a.Data, Guid.Empty, 0, 0,
                    Math.Round(depois - antes, 1), depois, a.Evento));
            }
        }

        foreach (var j in jogosEmOrdem)
        {
            AplicarAjustesAte(j.Data);

            // W.O. não diz nada do trabalho do técnico: só conta na tabela.
            if (!j.WO)
            {
                var chance = ctx.RegrasNovas ? ChanceDoJogo(j, tabelas) : j.EsperadoCasa;
                var resultado = j.GolsCasa > j.GolsFora ? 1.0 : j.GolsCasa < j.GolsFora ? 0.0 : 0.5;
                var variacao = DiretoriaCriterios.K
                               * PowerRankingCriterios.MultiplicadorMargem(Math.Abs(j.GolsCasa - j.GolsFora))
                               * (resultado - chance);

                if (ctx.RegrasNovas && j.Classico)
                    variacao = variacao * DiretoriaCriterios.MultiplicadorClassico
                               + DiretoriaCriterios.BonusClassico * (resultado - 0.5) * 2;

                Registrar(j, j.CasaId, j.ForaId, j.GolsCasa, j.GolsFora, variacao, chance);
                Registrar(j, j.ForaId, j.CasaId, j.GolsFora, j.GolsCasa, -variacao, 1 - chance);
            }

            tabelas.Registrar(j);
        }

        AplicarAjustesAte(null);
        return pontos;
    }

    /// <summary>
    /// Chance do mandante que a diretoria espera: <see cref="DiretoriaCriterios.PesoEloNaChance"/>% do Elo e o resto
    /// pela posição dos dois na régua única (Série A e depois a B). Sem a posição de um dos lados, só o Elo.
    /// </summary>
    private static double ChanceDoJogo(DiretoriaJogoInput j, TabelasDaTemporada tabelas)
    {
        if (tabelas.PosicaoNaRegua(j.CasaId) is not double casa || tabelas.PosicaoNaRegua(j.ForaId) is not double fora)
            return j.EsperadoCasa;

        var peso = DiretoriaCriterios.PesoEloNaChance / 100.0;
        return peso * j.EsperadoCasa + (1 - peso) * ChancePelaPosicao(casa, fora);
    }

    /// <summary>
    /// Chance de quem está na posição <paramref name="posicao"/> contra quem está em <paramref name="adversario"/>
    /// (posições na régua única: menor é melhor). Mesma curva do Elo, com <see cref="DiretoriaCriterios.EscalaPosicoes"/>.
    /// </summary>
    public static double ChancePelaPosicao(double posicao, double adversario) =>
        1 / (1 + Math.Pow(10, (posicao - adversario) / DiretoriaCriterios.EscalaPosicoes));

    /// <summary>Posição na régua única: a Série A de 1 a N; a B começa <see cref="DiretoriaCriterios.DistanciaEntreSeries"/> depois.</summary>
    public static double NaRegua(Divisao divisao, double posicao, int timesNaSerieA) =>
        divisao == Divisao.SerieB ? timesNaSerieA + DiretoriaCriterios.DistanciaEntreSeries + posicao : posicao;

    /// <summary>
    /// Tabela de pontos corridos de cada liga, montada jogo a jogo, para saber onde cada time está antes de
    /// cada partida. A posição do time na régua mistura a esperada (meta) com a da tabela.
    /// </summary>
    private sealed class TabelasDaTemporada
    {
        private sealed class Linha
        {
            public int Jogos, Pontos, Saldo, GolsPro;
        }

        private readonly DiretoriaContexto _ctx;
        private readonly Dictionary<Guid, Dictionary<Guid, Linha>> _porLiga = new();

        public TabelasDaTemporada(DiretoriaContexto ctx)
        {
            _ctx = ctx;
            foreach (var (timeId, r) in ctx.Referencias ?? new Dictionary<Guid, DiretoriaReferencia>())
            {
                if (!_porLiga.TryGetValue(r.LigaId, out var tabela)) _porLiga[r.LigaId] = tabela = new();
                tabela[timeId] = new Linha();
            }
        }

        public void Registrar(DiretoriaJogoInput j)
        {
            if (j.TabelaLigaId is not Guid ligaId || !_porLiga.TryGetValue(ligaId, out var tabela)) return;
            Somar(tabela, j.CasaId, j.GolsCasa, j.GolsFora);
            Somar(tabela, j.ForaId, j.GolsFora, j.GolsCasa);
        }

        private static void Somar(Dictionary<Guid, Linha> tabela, Guid timeId, int pro, int contra)
        {
            if (!tabela.TryGetValue(timeId, out var l)) tabela[timeId] = l = new Linha();
            l.Jogos++;
            l.Pontos += pro > contra ? 3 : pro == contra ? 1 : 0;
            l.Saldo += pro - contra;
            l.GolsPro += pro;
        }

        public double? PosicaoNaRegua(Guid timeId)
        {
            if (_ctx.Referencias is null || !_ctx.Referencias.TryGetValue(timeId, out var r)) return null;

            var esperada = NaRegua(r.Divisao, r.PosicaoEsperada, _ctx.TimesNaSerieA);
            var tabela = _porLiga[r.LigaId];
            var jogos = tabela.TryGetValue(timeId, out var linha) ? linha.Jogos : 0;
            if (jogos == 0) return esperada;

            // Empate na tabela: quem a diretoria esperava mais acima fica na frente.
            var posicao = 1 + tabela
                .OrderByDescending(x => x.Value.Pontos)
                .ThenByDescending(x => x.Value.Saldo)
                .ThenByDescending(x => x.Value.GolsPro)
                .ThenBy(x => _ctx.Referencias.TryGetValue(x.Key, out var o) ? o.PosicaoEsperada : int.MaxValue)
                .Select(x => x.Key)
                .ToList()
                .IndexOf(timeId);

            var pesoTabela = jogos / (jogos + DiretoriaCriterios.JogosParaTabelaValerMetade);
            return (1 - pesoTabela) * esperada + pesoTabela * NaRegua(r.Divisao, posicao, _ctx.TimesNaSerieA);
        }
    }

    public static string NomeDoEvento(EventoDiretoria evento, string? detalhe = null) => evento switch
    {
        EventoDiretoria.VotoDeConfianca => "Voto de confiança",
        EventoDiretoria.SaidaDeIdolo => string.IsNullOrWhiteSpace(detalhe) ? "Saída de um ídolo" : $"Saída do ídolo {detalhe}",
        EventoDiretoria.Coletiva => "Entrevista coletiva",
        _ => "Técnico novo"
    };

    /// <summary>
    /// Ultimatos de um time ao longo da temporada. Ao cair para "cadeira balançando", a diretoria exige
    /// <see cref="DiretoriaCriterios.UltimatoPontos"/> pontos nos <see cref="DiretoriaCriterios.UltimatoJogos"/>
    /// jogos seguintes. Cumpriu: segue a vida. Ficou impossível: fracassou e a diretoria pede a demissão; até
    /// a organização decidir não há ultimato novo. Voto de confiança dá alguns jogos de carência; técnico novo
    /// começa do zero.
    /// </summary>
    public static IReadOnlyList<UltimatoCalculado> Ultimatos(Guid timeId, IReadOnlyList<PontoConfianca> pontos)
    {
        var ultimatos = new List<UltimatoCalculado>();
        UltimatoCalculado? atual = null;
        var aguardandoDecisao = false;
        var carencia = 0;

        foreach (var p in pontos)
        {
            // A saída de um ídolo e a coletiva só mexem no número: o ultimato segue (ou começa no próximo jogo, se a queda
            // levou à crise). Sair da crise falando com a imprensa não cumpre ultimato: isso é em campo.
            if (p.Evento is EventoDiretoria.SaidaDeIdolo or EventoDiretoria.Coletiva) continue;
            if (p.Evento is EventoDiretoria evento)
            {
                atual = null;
                aguardandoDecisao = false;
                carencia = evento == EventoDiretoria.VotoDeConfianca ? DiretoriaCriterios.JogosDeCarencia : 0;
                continue;
            }

            if (atual is not null)
            {
                var pontosDoJogo = p.GolsPro > p.GolsContra ? 3 : p.GolsPro == p.GolsContra ? 1 : 0;
                atual = atual with { Pontos = atual.Pontos + pontosDoJogo, Jogos = atual.Jogos + 1 };

                if (atual.Pontos >= DiretoriaCriterios.UltimatoPontos)
                {
                    ultimatos.Add(atual with { Situacao = SituacaoUltimato.Cumprido, PartidaFinalId = p.PartidaId, Fim = p.Data });
                    atual = null;
                }
                else if (atual.Pontos + 3 * atual.JogosRestantes < DiretoriaCriterios.UltimatoPontos)
                {
                    ultimatos.Add(atual with { Situacao = SituacaoUltimato.Fracassado, PartidaFinalId = p.PartidaId, Fim = p.Data });
                    atual = null;
                    aguardandoDecisao = true;
                }
                continue;
            }

            if (aguardandoDecisao) continue;
            if (carencia > 0)
            {
                carencia--;
                continue;
            }

            if (Faixa(p.Valor) == FaixaConfianca.CadeiraBalancando)
                atual = new UltimatoCalculado(timeId, p.PartidaId, p.Data, 0, 0, SituacaoUltimato.EmAndamento, null, null);
        }

        if (atual is not null) ultimatos.Add(atual);
        return ultimatos;
    }

    /// <summary>Quantos times aparecem em "na corda bamba" no resumo da rodada.</summary>
    public const int NaCordaNoResumo = 3;

    /// <summary>
    /// A diretoria numa rodada: quem mudou de faixa nos jogos dela e os times mais perto da demissão
    /// (abaixo de "estável") logo depois dela.
    /// </summary>
    public static DiretoriaResumoRodadaDto ResumoDaRodada(IEnumerable<DiretoriaTimeDto> times, IReadOnlyCollection<Guid> partidasDaRodada)
    {
        var lista = times.ToList();
        var mudancas = new List<DiretoriaMudancaDto>();
        DateTime? fimDaRodada = null;

        foreach (var time in lista)
        {
            for (int i = 0; i < time.Historico.Count; i++)
            {
                var ponto = time.Historico[i];
                if (!partidasDaRodada.Contains(ponto.PartidaId)) continue;

                if (fimDaRodada is null || ponto.Data > fimDaRodada) fimDaRodada = ponto.Data;

                var antes = Faixa(i > 0 ? time.Historico[i - 1].Valor : time.Inicial);
                var depois = Faixa(ponto.Valor);
                if (antes != depois)
                    mudancas.Add(new DiretoriaMudancaDto(time.TimeNome, antes, depois, ponto.Valor));
            }
        }

        // Ninguém jogou: nada a dizer sobre a diretoria nesta rodada.
        if (fimDaRodada is not DateTime fim)
            return new DiretoriaResumoRodadaDto(Array.Empty<DiretoriaMudancaDto>(), Array.Empty<DiretoriaNaCordaDto>());

        var naCorda = lista
            .Select(t => (t.TimeNome, Valor: t.Historico.LastOrDefault(p => p.Data <= fim)?.Valor ?? t.Inicial))
            .Where(x => x.Valor < DiretoriaCriterios.LimiteEstavel)
            .OrderBy(x => x.Valor)
            .Take(NaCordaNoResumo)
            .Select(x => new DiretoriaNaCordaDto(x.TimeNome, Faixa(x.Valor), x.Valor))
            .ToArray();

        return new DiretoriaResumoRodadaDto(
            mudancas.OrderBy(m => m.Depois > m.Antes).ThenBy(m => m.Confianca).ToArray(),
            naCorda);
    }

    public static FaixaConfianca Faixa(double confianca) => confianca switch
    {
        >= DiretoriaCriterios.LimitePrestigiado => FaixaConfianca.Prestigiado,
        >= DiretoriaCriterios.LimiteEstavel => FaixaConfianca.Estavel,
        >= DiretoriaCriterios.LimiteSobObservacao => FaixaConfianca.SobObservacao,
        >= DiretoriaCriterios.LimitePressionado => FaixaConfianca.Pressionado,
        _ => FaixaConfianca.CadeiraBalancando
    };

    /// <summary>
    /// Notícias do Plantão quando a confiança muda de faixa depois de um jogo. Só a mudança vira
    /// notícia: ficar na mesma faixa não gera nada.
    /// </summary>
    /// <param name="iniciais">Confiança de cada time no começo da temporada (herdada); sem valor, a inicial.</param>
    public static IReadOnlyList<PlantaoNoticiaDto> NoticiasDeConfianca(
        IReadOnlyDictionary<Guid, List<PontoConfianca>> pontos, IReadOnlyDictionary<Guid, string> nomes,
        IReadOnlyDictionary<Guid, double>? iniciais = null)
    {
        var noticias = new List<PlantaoNoticiaDto>();

        foreach (var (timeId, lista) in pontos)
        {
            var nome = nomes.GetValueOrDefault(timeId, "?");
            var antes = Faixa(iniciais?.GetValueOrDefault(timeId, DiretoriaCriterios.ConfiancaInicial) ?? DiretoriaCriterios.ConfiancaInicial);

            foreach (var p in lista)
            {
                var agora = Faixa(p.Valor);
                // Ajuste da diretoria (voto de confiança, técnico novo) tem notícia própria.
                if (p.Evento is not null)
                {
                    antes = agora;
                    continue;
                }
                if (agora != antes)
                {
                    var adversario = nomes.GetValueOrDefault(p.AdversarioId, "?");
                    var (emoji, manchete) = Manchete(nome, antes, agora);
                    noticias.Add(new PlantaoNoticiaDto(
                        p.Data.AddSeconds(3), PlantaoCategoria.Diretoria, emoji, manchete,
                        $"Depois do {p.GolsPro} x {p.GolsContra} contra o {adversario} · confiança {p.Valor:0} de 100",
                        $"/teams/details/{timeId}", nome));
                }
                antes = agora;
            }
        }

        return noticias;
    }

    private static (string Emoji, string Manchete) Manchete(string time, FaixaConfianca antes, FaixaConfianca agora)
    {
        var subiu = agora > antes;
        return agora switch
        {
            FaixaConfianca.Prestigiado => ("💚", $"Lua de mel: diretoria do {time} está em êxtase com o técnico"),
            FaixaConfianca.Estavel when subiu => ("😮‍💨", $"Diretoria do {time} volta a confiar no trabalho"),
            FaixaConfianca.Estavel => ("🙂", $"Diretoria do {time} esfria a empolgação, mas segue confiante"),
            FaixaConfianca.SobObservacao when subiu => ("📈", $"{time} reage e alivia a pressão da diretoria"),
            FaixaConfianca.SobObservacao => ("👀", $"Diretoria do {time} começa a desconfiar"),
            FaixaConfianca.Pressionado when subiu => ("🩹", $"Vitória dá sobrevida ao técnico do {time}"),
            FaixaConfianca.Pressionado => ("⚠️", $"Diretoria do {time} perde a paciência"),
            _ => ("🔥", $"Cadeira balança no {time}: diretoria em crise")
        };
    }
}
