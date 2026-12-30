using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Calendário de uma temporada: sai da abertura gravada (<see cref="AberturaTemporada"/>) e do
/// tamanho de cada competição (rodadas da Série A e da B = times - 1; grupos da Copa = rodadas criadas).
/// </summary>
internal static class CalendarioDaTemporada
{
    /// <summary>
    /// Temporada cujo calendário vale para a liga. A Supercopa de uma temporada (campeão da Série A
    /// x campeão da Copa) é o jogo que abre a seguinte.
    /// </summary>
    public static int? TemporadaDoCalendario(Liga liga) =>
        liga.Tipo == TipoCompetition.Supercopa ? liga.Temporada + 1 : liga.Temporada;

    public static async Task<DateTime?> AberturaAsync(DraftDbContext db, int temporada, CancellationToken ct) =>
        await db.AberturasTemporada.AsNoTracking()
            .Where(a => a.Temporada == temporada)
            .Select(a => (DateTime?)a.Abertura)
            .FirstOrDefaultAsync(ct);

    /// <summary>Calendário pela conta a partir da abertura; nulo se a temporada ainda não tem abertura.</summary>
    public static async Task<IReadOnlyList<DataDaTemporada>?> MontarAsync(DraftDbContext db, int temporada, CancellationToken ct)
    {
        var registro = await db.AberturasTemporada.AsNoTracking().FirstOrDefaultAsync(a => a.Temporada == temporada, ct);
        if (registro is null) return null;
        var abertura = registro.Abertura;

        var rodadasSerieA = await RodadasDaDivisaoAsync(db, temporada, Divisao.SerieA, ct);
        var rodadasSerieB = await RodadasDaDivisaoAsync(db, temporada, Divisao.SerieB, ct);
        var rodadasGrupoCopa = await db.LigaRodadas
            .CountAsync(r => r.Liga.Temporada == temporada && r.Liga.Tipo == TipoCompetition.Copa && r.Numero > 0 && !r.Desempate, ct);

        // Copa ainda não criada: a nova nasce em fase de liga.
        var formatoDaCopa = await db.Ligas.AsNoTracking()
            .Where(l => l.Temporada == temporada && l.Tipo == TipoCompetition.Copa)
            .Select(l => (FormatoCopa?)l.FormatoCopa)
            .FirstOrDefaultAsync(ct) ?? FormatoCopa.FaseDeLiga;

        // Liga de base (turno único): o maior entre o previsto na liga e as rodadas já criadas.
        // 2011 teve duas edições: a 1ª corre desde a estreia; a seguinte, do dia da 1ª rodada marcada.
        var edicoesBase = await db.Ligas.AsNoTracking()
            .Where(l => l.Temporada == temporada && l.Divisao == Divisao.Base)
            .OrderBy(l => l.CriadoEm)
            .Select(l => new
            {
                l.TotalRodadas,
                Criadas = l.Rodadas.Count(r => r.Numero > 0 && !r.Desempate),
                Inicio = l.Rodadas.Where(r => r.Numero > 0 && !r.Desempate && r.DataHora != null).Min(r => r.DataHora)
            })
            .ToListAsync(ct);
        var rodadasBase = edicoesBase.Count == 0 ? 0 : Math.Max(edicoesBase[0].TotalRodadas, edicoesBase[0].Criadas);
        var outrasEdicoesDaBase = edicoesBase.Skip(1)
            .Select(e => (Math.Max(e.TotalRodadas, e.Criadas), e.Inicio))
            .ToList();

        return CalendarioTemporada.Montar(
            abertura,
            rodadasSerieA > 0 ? rodadasSerieA : 9,
            rodadasSerieB,
            rodadasGrupoCopa > 0 ? rodadasGrupoCopa : 4,
            formatoDaCopa == FormatoCopa.FaseDeLiga,
            rodadasBase,
            registro.JanelaDoMeioAbre,
            registro.JanelaDoMeioFecha,
            registro.PlayoffAcesso,
            outrasEdicoesDaBase);
    }

    /// <summary>
    /// Calendário como está marcado: a conta a partir da abertura, com a data gravada nas rodadas
    /// que já têm uma (aplicada pelo calendário ou mudada à mão).
    /// </summary>
    public static async Task<IReadOnlyList<DataDaTemporada>?> MontarComDatasGravadasAsync(DraftDbContext db, int temporada, CancellationToken ct)
    {
        var calendario = await MontarAsync(db, temporada, ct);
        if (calendario is null) return null;

        var rodadas = await db.LigaRodadas.AsNoTracking()
            .Where(r => r.DataHora != null && r.Numero > 0 && !r.Desempate
                        && ((r.Liga.Temporada == temporada && r.Liga.Tipo != TipoCompetition.Supercopa)
                            || (r.Liga.Temporada == temporada - 1 && r.Liga.Tipo == TipoCompetition.Supercopa)))
            .Select(r => new { r.Liga.Tipo, r.Liga.Divisao, r.LigaId, r.Numero, DataHora = r.DataHora!.Value })
            .ToListAsync(ct);
        var edicaoDaLiga = await EdicoesDaBaseAsync(db, temporada, ct);
        var finalDaCopa = await db.AberturasTemporada.AsNoTracking()
            .Where(a => a.Temporada == temporada)
            .Select(a => a.FinalDaCopa)
            .FirstOrDefaultAsync(ct);

        return CalendarioTemporada.ComDatasGravadas(calendario, d =>
            d.Tipo == TipoCompetition.Supercopa
                ? rodadas.Where(r => r.Tipo == TipoCompetition.Supercopa).OrderByDescending(r => r.Numero).FirstOrDefault()?.DataHora
                : d.Rodada is int numero
                    ? rodadas.FirstOrDefault(r => r.Tipo == d.Tipo && r.Divisao == d.Divisao && r.Numero == numero
                                                  && (d.Divisao != Divisao.Base || edicaoDaLiga.GetValueOrDefault(r.LigaId, 1) == (d.Edicao ?? 1)))?.DataHora
                    : null,
            finalDaCopa);
    }

    /// <summary>Edição de cada Liga de Base da temporada (1, 2…), na ordem em que foram criadas.</summary>
    public static async Task<Dictionary<Guid, int>> EdicoesDaBaseAsync(DraftDbContext db, int temporada, CancellationToken ct) =>
        (await db.Ligas.AsNoTracking()
            .Where(l => l.Temporada == temporada && l.Divisao == Divisao.Base)
            .OrderBy(l => l.CriadoEm)
            .Select(l => l.LigaId)
            .ToListAsync(ct))
        .Select((id, i) => (id, i))
        .ToDictionary(x => x.id, x => x.i + 1);

    /// <summary>Rodadas de uma divisão = times - 1 (turno único).</summary>
    private static async Task<int> RodadasDaDivisaoAsync(DraftDbContext db, int temporada, Divisao divisao, CancellationToken ct)
    {
        var times = await db.LigaTimes
            .CountAsync(t => t.Liga.Temporada == temporada && t.Liga.Tipo == TipoCompetition.Liga && t.Liga.Divisao == divisao, ct);

        return times > 1 ? times - 1 : 0;
    }
}
