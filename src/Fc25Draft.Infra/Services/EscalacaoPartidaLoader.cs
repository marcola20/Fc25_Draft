using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>Carrega as escalações (titulares e banco) dos times de uma partida.</summary>
internal static class EscalacaoPartidaLoader
{
    internal sealed record Linha(Guid TimeId, int JogadorId, string JogadorNome, short PositionId, bool Titular, int Ordem,
        string? SlotCode = null);

    /// <summary>
    /// Retrato gravado no encerramento; se ainda não existe e a partida não foi
    /// encerrada, a escalação ativa atual de cada time. Partida antiga encerrada
    /// sem retrato devolve vazio.
    /// </summary>
    public static async Task<List<Linha>> CarregarAsync(DraftDbContext db, LigaPartida partida, CancellationToken ct)
    {
        var retrato = await db.LigaEscalacoes
            .AsNoTracking()
            .Where(x => x.PartidaId == partida.PartidaId)
            .Select(x => new Linha(x.TimeId, x.JogadorId, x.Jogador.Name, x.Jogador.PositionId, x.Titular, x.Ordem, x.SlotCode))
            .ToListAsync(ct);

        if (retrato.Count > 0 || partida.Status == PartidaStatus.Encerrada)
            return retrato;

        return await EscalacaoAtivaAsync(db, new[] { partida.TimeCasaId, partida.TimeForaId }, ct, partida.PartidaId);
    }

    /// <summary>
    /// Escalação ativa de cada time; o time com a rodada em andamento (<see cref="EscalacoesTravadas"/>) vale
    /// pelo retrato de quando travou, não pela de agora. <paramref name="partidaId"/>: o jogo em questão.
    /// </summary>
    public static async Task<List<Linha>> EscalacaoAtivaAsync(DraftDbContext db, Guid[] timeIds, CancellationToken ct,
        Guid? partidaId = null)
    {
        var travadas = await EscalacoesTravadas.ValendoAsync(db, timeIds, partidaId, ct);
        var livres = timeIds.Where(t => !travadas.ContainsKey(t)).ToArray();

        var linhas = livres.Length == 0 ? new List<Linha>() : await db.TeamLineupSlots
            .AsNoTracking()
            .Where(s => s.Lineup.IsActive && livres.Contains(s.Lineup.TeamId) && s.PlayerId != null
                        // Ignora jogador que ficou na escalação mas já não é do elenco.
                        && db.TeamRosters.Any(r => r.TeamId == s.Lineup.TeamId && r.PlayerId == s.PlayerId))
            .Select(s => new Linha(s.Lineup.TeamId, s.PlayerId!.Value, s.Player!.Name, s.Player.PositionId, !s.IsBench, s.Order,
                s.IsBench ? null : s.SlotCode))
            .ToListAsync(ct);

        var doRetrato = travadas
            .Where(t => t.Value is not null)
            .SelectMany(t => t.Value!.Lugares.Where(s => s.PlayerId is not null).Select(s => (TimeId: t.Key, Lugar: s)))
            .ToList();
        if (doRetrato.Count > 0)
        {
            var ids = doRetrato.Select(x => x.Lugar.PlayerId!.Value).Distinct().ToList();
            var travados = travadas.Keys.ToList();
            // Mesma regra da escalação ativa: quem já não é do elenco fica de fora.
            var noElenco = (await db.TeamRosters.AsNoTracking()
                    .Where(r => travados.Contains(r.TeamId) && ids.Contains(r.PlayerId))
                    .Select(r => new { r.TeamId, r.PlayerId })
                    .ToListAsync(ct))
                .Select(r => (r.TeamId, r.PlayerId))
                .ToHashSet();
            var jogadores = await db.Players.AsNoTracking()
                .Where(p => ids.Contains(p.PlayerId))
                .Select(p => new { p.PlayerId, p.Name, p.PositionId })
                .ToDictionaryAsync(p => p.PlayerId, ct);
            linhas.AddRange(doRetrato
                .Where(x => noElenco.Contains((x.TimeId, x.Lugar.PlayerId!.Value)) && jogadores.ContainsKey(x.Lugar.PlayerId!.Value))
                .Select(x =>
                {
                    var j = jogadores[x.Lugar.PlayerId!.Value];
                    return new Linha(x.TimeId, j.PlayerId, j.Name, j.PositionId, !x.Lugar.IsBench, x.Lugar.Order,
                        x.Lugar.IsBench ? null : x.Lugar.SlotCode);
                }));
        }

        // Um jogador em dois slots vale uma vez só (titular tem prioridade).
        return linhas
            .GroupBy(l => (l.TimeId, l.JogadorId))
            .Select(g => g.OrderByDescending(l => l.Titular).ThenBy(l => l.Ordem).First())
            .ToList();
    }
}
