using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>Uma data do calendário da temporada.</summary>
/// <param name="Numero">Posição no calendário (1 = abertura).</param>
/// <param name="Rodada">Número da rodada da competição, quando for rodada de liga ou de grupos.</param>
/// <param name="EhJogo">Falso nas datas de janela de transferências.</param>
/// <param name="Edicao">Só na Liga de Base: 1 = a da temporada; 2 = a 2ª edição (2011 teve duas).</param>
public record DataDaTemporada(
    int Numero,
    DateTime Quando,
    TipoCompetition? Tipo,
    Divisao? Divisao,
    int? Rodada,
    string Titulo,
    string Detalhe,
    bool EhJogo,
    DateTime? Abre = null,
    int? Edicao = null);

/// <summary>
/// Calendário real da temporada, montado a partir da data da Supercopa (a abertura).
/// A janela de transferências fecha na véspera da Supercopa e a Série A estreia sozinha no sábado
/// seguinte. Da semana depois em diante o ritmo é fixo: <b>terça</b> Série B, <b>quinta</b> Série A e
/// <b>sábado</b> Copa. A Série A tem mais rodadas que a B, então termina depois; a última data é o
/// playoff de acesso, no sábado seguinte ao último jogo (ou no dia gravado na temporada). A janela do
/// meio da temporada só entra quando a temporada grava quando ela abre e fecha.
/// </summary>
public static class CalendarioTemporada
{
    /// <summary>Horário dos jogos.</summary>
    public static readonly TimeSpan Horario = new(18, 0, 0);

    /// <summary>Horário em que a janela de transferências abre, depois dos jogos.</summary>
    public static readonly TimeSpan HorarioDaJanela = new(20, 0, 0);

    /// <summary>Dias da semana de cada competição no ritmo fixo.</summary>
    public const DayOfWeek DiaDaSerieB = DayOfWeek.Tuesday, DiaDaSerieA = DayOfWeek.Thursday, DiaDaCopa = DayOfWeek.Saturday;

    /// <summary>
    /// Liga de base: três rodadas por semana, segunda, quarta e sexta (decisão de 01/12/2026), a partir da primeira
    /// quarta depois da estreia da Série A (o primeiro da lista é o dia da estreia). Fica de fora da conta do
    /// playoff de acesso. Turno único, 9 rodadas (decisão de 03/12/2026): em 2011, de 02/12 a 21/12.
    /// </summary>
    public static readonly DayOfWeek[] DiasDaBase = { DayOfWeek.Wednesday, DayOfWeek.Friday, DayOfWeek.Monday };

    /// <summary>Detalhe das datas do mata-mata da Copa (que não têm número de rodada).</summary>
    public const string PlayoffDaCopa = "Playoff", QuartasDaCopa = "Quartas de final", SemifinaisDaCopa = "Semifinais", FinalDaCopa = "Final";

    public static IReadOnlyList<DataDaTemporada> Montar(
        DateTime abertura,
        int rodadasSerieA = 9,
        int rodadasSerieB = 7,
        int rodadasGrupoCopa = 4,
        bool copaEmFaseDeLiga = false,
        int rodadasBase = 0,
        DateTime? janelaDoMeioAbre = null,
        DateTime? janelaDoMeioFecha = null,
        DateTime? playoffAcesso = null,
        IReadOnlyList<(int Rodadas, DateTime? Inicio)>? outrasEdicoesDaBase = null)
    {
        var datas = new List<DataDaTemporada>();
        void Add(DateTime dia, TipoCompetition? tipo, Divisao? divisao, int? rodada, string titulo, string detalhe,
                 bool ehJogo = true, DateTime? abre = null, int? edicao = null) =>
            datas.Add(new DataDaTemporada(datas.Count + 1, dia.Date + Horario, tipo, divisao, rodada, titulo, detalhe, ehJogo, abre, edicao));

        // A janela fecha na véspera da Supercopa, que abre a temporada; a Série A estreia no sábado
        // seguinte, antes de o ritmo da semana começar.
        var diaDaAbertura = abertura.Date;
        var estreiaDaSerieA = ProximoDia(diaDaAbertura, DiaDaCopa);

        Add(diaDaAbertura.AddDays(-1), null, null, null, "Mercado", "fecha a janela", ehJogo: false);
        Add(diaDaAbertura, TipoCompetition.Supercopa, null, null, "Supercopa", "abre a temporada");

        int serieA = 1, serieB = 1;
        if (rodadasSerieA > 0)
            Add(estreiaDaSerieA, TipoCompetition.Liga, Divisao.SerieA, serieA, "Série A", $"Rodada {serieA++}");

        // Datas da Copa na ordem em que acontecem, uma por sábado.
        var daCopa = new Queue<(string Titulo, string Detalhe, int? Rodada)>();
        var primeiraFase = copaEmFaseDeLiga ? "fase de liga" : "grupos";
        for (int g = 1; g <= rodadasGrupoCopa; g++) daCopa.Enqueue(("Copa", $"Rodada {g} · {primeiraFase}", g));
        if (copaEmFaseDeLiga) daCopa.Enqueue(("Copa", PlayoffDaCopa, null));
        daCopa.Enqueue(("Copa", QuartasDaCopa, null));
        daCopa.Enqueue(("Copa", SemifinaisDaCopa, null));
        daCopa.Enqueue(("Copa", FinalDaCopa, null));

        // Semana a semana, de terça a sábado, até acabar tudo.
        var terca = ProximoDia(estreiaDaSerieA, DiaDaSerieB);
        while (serieB <= rodadasSerieB || serieA <= rodadasSerieA || daCopa.Count > 0)
        {
            if (serieB <= rodadasSerieB)
                Add(terca, TipoCompetition.Liga, Divisao.SerieB, serieB, "Série B", $"Rodada {serieB++}");
            if (serieA <= rodadasSerieA)
                Add(ProximoDia(terca, DiaDaSerieA), TipoCompetition.Liga, Divisao.SerieA, serieA, "Série A", $"Rodada {serieA++}");
            if (daCopa.Count > 0)
            {
                var (titulo, detalhe, rodada) = daCopa.Dequeue();
                Add(ProximoDia(terca, DiaDaCopa), TipoCompetition.Copa, null, rodada, titulo, detalhe);
            }

            terca = terca.AddDays(7);
        }

        // Fecha a temporada com o playoff: no dia gravado na temporada ou no sábado seguinte ao último jogo.
        var ultimoJogo = datas.Where(d => d.EhJogo).Max(d => d.Quando);
        Add(playoffAcesso ?? ProximoDia(ultimoJogo.Date, DiaDaCopa), TipoCompetition.Liga, null, null, "Playoff de acesso", "");

        // Janela do meio da temporada: abre na hora gravada (depois dos jogos do dia) e fecha no dia gravado.
        if (janelaDoMeioAbre is DateTime abre && janelaDoMeioFecha is DateTime fecha)
            Add(fecha, null, null, null, "Mercado", "janela do meio", ehJogo: false, abre: abre);

        datas = datas.OrderBy(d => d.Quando).ThenBy(d => d.Numero)
            .Select((d, i) => d with { Numero = i + 1 }).ToList();

        // Liga de base: segunda, quarta e sexta, rodada a rodada (não mexe no playoff, que é da Série A e B).
        var edicoesDaBase = new List<(int Rodadas, DateTime? Inicio)> { (rodadasBase, null) };
        edicoesDaBase.AddRange(outrasEdicoesDaBase ?? []);
        if (edicoesDaBase.Any(e => e.Rodadas > 0))
        {
            DateTime? ultimoDaBase = null;
            for (int e = 0; e < edicoesDaBase.Count; e++)
            {
                var (rodadas, inicio) = edicoesDaBase[e];
                // 1ª: logo depois da estreia da Série A. Seguintes: no dia da 1ª rodada já marcada ou, sem ela,
                // depois que a janela do meio fecha (ou depois da edição anterior).
                var dia = e == 0
                    ? ProximoDia(estreiaDaSerieA, DiasDaBase[0])
                    : inicio is DateTime i
                        ? DiasDaBase.Select(d => ProximoDia(i.Date.AddDays(-1), d)).Min()
                        : DiasDaBase.Select(d => ProximoDia((janelaDoMeioFecha ?? ultimoDaBase ?? estreiaDaSerieA).Date, d)).Min();
                for (int r = 1; r <= rodadas; r++)
                {
                    Add(dia, TipoCompetition.Liga, Divisao.Base, r, TituloDaBase(e + 1), $"Rodada {r}", edicao: e + 1);
                    ultimoDaBase = dia;
                    dia = DiasDaBase.Select(d => ProximoDia(dia, d)).Min();
                }
            }

            // Na ordem dos dias, com a numeração refeita (a base corre junto com o resto).
            datas = datas.OrderBy(d => d.Quando).ThenBy(d => d.Numero)
                .Select((d, i) => d with { Numero = i + 1 }).ToList();
        }

        return datas;
    }

    /// <summary>
    /// Troca a data das rodadas que já têm data gravada (mudada à mão ou aplicada antes) e põe o
    /// calendário na ordem cronológica, renumerando. O mata-mata da Copa não tem data própria: cada fase
    /// fica num sábado, a partir do primeiro depois da última rodada dos grupos, na hora dela (decisão
    /// de 29/12/2026: em 2011 a fase de liga acabou no domingo 27/12 e o playoff é no sábado 02/01). A final
    /// pode ter um dia gravado na temporada (<paramref name="finalDaCopa"/>), na mesma hora. O resto
    /// (mercado, playoff de acesso) segue a conta a partir da abertura.
    /// </summary>
    public static IReadOnlyList<DataDaTemporada> ComDatasGravadas(
        IEnumerable<DataDaTemporada> calendario, Func<DataDaTemporada, DateTime?> dataGravada,
        DateTime? finalDaCopa = null)
    {
        var datas = calendario
            .Select(d => dataGravada(d) is DateTime gravada ? d with { Quando = gravada } : d)
            .ToList();

        var ultimaDosGrupos = datas
            .Where(d => d.Tipo == TipoCompetition.Copa && d.Rodada is not null)
            .MaxBy(d => d.Rodada);
        if (ultimaDosGrupos is not null)
        {
            var anterior = ultimaDosGrupos.Quando;
            datas = datas
                .Select(d =>
                {
                    if (d.Tipo != TipoCompetition.Copa || d.Rodada is not null) return d;
                    var dia = d.Detalhe == FinalDaCopa && finalDaCopa is DateTime final
                        ? final.Date
                        : ProximoDia(anterior.Date, DiaDaCopa);
                    var quando = dia + ultimaDosGrupos.Quando.TimeOfDay;
                    anterior = quando;
                    return d with { Quando = quando };
                })
                .ToList();
        }

        return datas
            .OrderBy(d => d.Quando)
            .ThenBy(d => d.Numero)
            .Select((d, i) => d with { Numero = i + 1 })
            .ToList();
    }

    /// <summary>Datas de uma competição da temporada, na ordem das rodadas.</summary>
    public static IReadOnlyList<DateTime> DatasDasRodadas(
        IEnumerable<DataDaTemporada> calendario, TipoCompetition tipo, Divisao? divisao, int edicaoDaBase = 1) =>
        calendario
            .Where(d => d.Tipo == tipo && d.Divisao == divisao && d.Rodada is not null
                        && (divisao != Divisao.Base || (d.Edicao ?? 1) == edicaoDaBase))
            .OrderBy(d => d.Rodada)
            .Select(d => d.Quando)
            .ToList();

    /// <summary>Título das datas da Liga de Base: "Liga de Base" ou "Liga de Base – 2ª edição".</summary>
    public static string TituloDaBase(int edicao) => edicao <= 1 ? "Liga de Base" : $"Liga de Base – {edicao}ª edição";

    /// <summary>Primeiro dia da semana pedido depois da data (nunca a própria data).</summary>
    private static DateTime ProximoDia(DateTime depoisDe, DayOfWeek dia)
    {
        var dias = ((int)dia - (int)depoisDe.DayOfWeek + 7) % 7;
        return depoisDe.AddDays(dias == 0 ? 7 : dias);
    }

}
