using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;

namespace Fc25Draft.Infra.Data;

/// <summary>
/// "Sem a liga de base": a liga de base (<see cref="Divisao.Base"/>) e os times dela (<see cref="Team.EhBase"/>) são
/// só vitrine do draft. Tudo que paga, premia, dá pacote, gera arte/notícia, conta para ídolo/Hall da Fama/ranking
/// ou lista os times do site usa estes filtros. <c>Divisao != Base</c> mantém as competições sem divisão (Copa,
/// Supercopa, ligas antigas): no EF a comparação com nulo segue a do C#.
/// </summary>
public static class LigaBaseFiltros
{
    public static IQueryable<Liga> SemBase(this IQueryable<Liga> q) =>
        q.Where(l => l.Divisao != Divisao.Base);

    public static IQueryable<LigaRodada> SemBase(this IQueryable<LigaRodada> q) =>
        q.Where(r => r.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaPartida> SemBase(this IQueryable<LigaPartida> q) =>
        q.Where(p => p.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaEventoPartida> SemBase(this IQueryable<LigaEventoPartida> q) =>
        q.Where(e => e.Partida.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaEscalacaoPartida> SemBase(this IQueryable<LigaEscalacaoPartida> q) =>
        q.Where(e => e.Partida.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaNotaJogador> SemBase(this IQueryable<LigaNotaJogador> q) =>
        q.Where(n => n.Partida.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaEstatisticaJogador> SemBase(this IQueryable<LigaEstatisticaJogador> q) =>
        q.Where(e => e.Partida.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaGoleiroPartida> SemBase(this IQueryable<LigaGoleiroPartida> q) =>
        q.Where(g => g.Partida.Rodada.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaClassificacao> SemBase(this IQueryable<LigaClassificacao> q) =>
        q.Where(c => c.Liga.Divisao != Divisao.Base);

    public static IQueryable<LigaTime> SemBase(this IQueryable<LigaTime> q) =>
        q.Where(t => t.Liga.Divisao != Divisao.Base);

    /// <summary>Times do site (sem os da liga de base).</summary>
    public static IQueryable<Team> SemBase(this IQueryable<Team> q) =>
        q.Where(t => !t.EhBase);
}
