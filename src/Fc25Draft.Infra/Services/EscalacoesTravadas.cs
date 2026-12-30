using System.Text.Json;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Retratos da escalação tirados quando a rodada entrou em andamento (ver <see cref="EscalacaoTravada"/>).
/// Quem lê "a escalação ativa do time para o jogo" passa por aqui: o Editor PES e o retrato da partida.
/// </summary>
public static class EscalacoesTravadas
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static RetratoEscalacao Retrato(TeamLineup l) => new(
        l.LineupId, l.Name, l.Formation, l.AutoSubstitution, l.UpdatedAt,
        l.CaptainPlayerId, l.ShortFreeKick1PlayerId, l.ShortFreeKick2PlayerId, l.LongFreeKickPlayerId,
        l.PenaltiesPlayerId, l.CornerLeftPlayerId, l.CornerRightPlayerId,
        l.AttackingPlayer1Id, l.AttackingPlayer2Id, l.AttackingPlayer3Id,
        l.OffensiveInstructions is { } o
            ? new TeamLineupOffensiveInstructionsDto(o.OffensiveStyle, o.Playmaker, o.AttackArea, o.Positioning, o.SupportRange)
            : null,
        l.DefensiveInstructions is { } d
            ? new TeamLineupDefensiveInstructionsDto(d.DefensiveStyle, d.ContainmentArea, d.Pressure, d.DefensiveLine, d.Density)
            : null,
        l.AdvancedInstructions is { } a
            ? new TeamLineupAdvancedInstructionsSaveDto(a.Attack1, a.AttackPlayer1Id, a.Attack2, a.AttackPlayer2Id,
                a.Defense1, a.DefensePlayer1Id, a.Defense2, a.DefensePlayer2Id)
            : null,
        l.Slots.OrderBy(s => s.IsBench).ThenBy(s => s.Order)
            .Select(s => new RetratoLugar(s.SlotCode, s.DisplayName, s.IsBench, s.Order, s.PlayerId))
            .ToList());

    /// <summary>O mesmo retrato a partir da escalação guardada como vista (<c>TeamLineup.LastSeenSnapshotJson</c>).</summary>
    public static RetratoEscalacao Retrato(TeamLineupDto l) => new(
        l.LineupId, l.Name, l.Formation, l.AutoSubstitution, l.UpdatedAtUtc,
        l.Roles.Captain?.PlayerId, l.Roles.ShortFreeKick1?.PlayerId, l.Roles.ShortFreeKick2?.PlayerId, l.Roles.LongFreeKick?.PlayerId,
        l.Roles.Penalties?.PlayerId, l.Roles.CornerLeft?.PlayerId, l.Roles.CornerRight?.PlayerId,
        l.Roles.AttackingPlayer1?.PlayerId, l.Roles.AttackingPlayer2?.PlayerId, l.Roles.AttackingPlayer3?.PlayerId,
        l.OffensiveInstructions,
        l.DefensiveInstructions,
        l.AdvancedInstructions is { } a
            ? new TeamLineupAdvancedInstructionsSaveDto(a.Attack1, a.AttackPlayer1Id, a.Attack2, a.AttackPlayer2Id,
                a.Defense1, a.DefensePlayer1Id, a.Defense2, a.DefensePlayer2Id)
            : null,
        l.Starters.Concat(l.Bench).OrderBy(s => s.IsBench).ThenBy(s => s.Order)
            .Select(s => new RetratoLugar(s.SlotCode, s.DisplayName, s.IsBench, s.Order, s.Player?.PlayerId))
            .ToList());

    public static string Serializar(RetratoEscalacao r) => JsonSerializer.Serialize(r, Opcoes);

    public static RetratoEscalacao? Ler(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<RetratoEscalacao>(json, Opcoes);

    /// <summary>
    /// Retrato que vale agora para cada time travado (os outros ficam fora do dicionário; valor nulo = travou sem
    /// escalação ativa). Com <paramref name="partidaId"/>, o retrato desse jogo vale mesmo que ele já tenha sido
    /// encerrado (reenvio/encerramento); os outros só enquanto o jogo deles não foi encerrado. O time travado em
    /// duas rodadas usa a que o admin pôs para gravar por último (<see cref="EscalacaoTravada.GravandoDesde"/>).
    /// </summary>
    public static async Task<Dictionary<Guid, RetratoEscalacao?>> ValendoAsync(
        DraftDbContext db, Guid[]? timeIds, Guid? partidaId, CancellationToken ct)
    {
        var q = db.EscalacoesTravadas.AsNoTracking()
            .Where(x => x.Partida.Status != PartidaStatus.Encerrada || x.PartidaId == partidaId);
        if (timeIds is not null) q = q.Where(x => timeIds.Contains(x.TimeId));
        var linhas = await q.Select(x => new { x.TimeId, x.PartidaId, x.Retrato, Desde = x.GravandoDesde ?? x.TravadaEm }).ToListAsync(ct);

        return linhas
            .GroupBy(x => x.TimeId)
            .ToDictionary(g => g.Key, g => Ler(g
                .OrderByDescending(x => x.PartidaId == partidaId)
                .ThenByDescending(x => x.Desde)
                .First().Retrato));
    }

    /// <summary>
    /// Monta uma <see cref="TeamLineup"/> solta (não rastreada) a partir do retrato, com os jogadores de
    /// <paramref name="jogadores"/> nos lugares: o mesmo formato que a consulta da escalação ativa devolve.
    /// </summary>
    public static TeamLineup ParaEntidade(RetratoEscalacao r, Team time, IReadOnlyDictionary<int, Player> jogadores)
    {
        var l = new TeamLineup
        {
            LineupId = r.LineupId,
            TeamId = time.TeamId,
            Team = time,
            Name = r.Name,
            Formation = r.Formation,
            AutoSubstitution = r.AutoSubstitution,
            IsActive = true,
            UpdatedAt = r.UpdatedAt,
            CaptainPlayerId = r.CaptainPlayerId,
            ShortFreeKick1PlayerId = r.ShortFreeKick1PlayerId,
            ShortFreeKick2PlayerId = r.ShortFreeKick2PlayerId,
            LongFreeKickPlayerId = r.LongFreeKickPlayerId,
            PenaltiesPlayerId = r.PenaltiesPlayerId,
            CornerLeftPlayerId = r.CornerLeftPlayerId,
            CornerRightPlayerId = r.CornerRightPlayerId,
            AttackingPlayer1Id = r.AttackingPlayer1Id,
            AttackingPlayer2Id = r.AttackingPlayer2Id,
            AttackingPlayer3Id = r.AttackingPlayer3Id,
        };
        if (r.Ofensivas is { } o)
            l.OffensiveInstructions = new TeamLineupOffensiveInstructions
            {
                LineupId = r.LineupId, OffensiveStyle = o.OffensiveStyle, Playmaker = o.Playmaker, AttackArea = o.AttackArea,
                Positioning = o.Positioning, SupportRange = o.SupportRange
            };
        if (r.Defensivas is { } d)
            l.DefensiveInstructions = new TeamLineupDefensiveInstructions
            {
                LineupId = r.LineupId, DefensiveStyle = d.DefensiveStyle, ContainmentArea = d.ContainmentArea, Pressure = d.Pressure,
                DefensiveLine = d.DefensiveLine, Density = d.Density
            };
        if (r.Avancadas is { } a)
            l.AdvancedInstructions = new TeamLineupAdvancedInstructions
            {
                LineupId = r.LineupId, Attack1 = a.Attack1, AttackPlayer1Id = a.AttackPlayer1Id, Attack2 = a.Attack2,
                AttackPlayer2Id = a.AttackPlayer2Id, Defense1 = a.Defense1, DefensePlayer1Id = a.DefensePlayer1Id,
                Defense2 = a.Defense2, DefensePlayer2Id = a.DefensePlayer2Id
            };
        foreach (var s in r.Lugares)
            l.Slots.Add(new TeamLineupSlot
            {
                LineupId = r.LineupId, SlotCode = s.SlotCode, DisplayName = s.DisplayName, IsBench = s.IsBench, Order = s.Order,
                PlayerId = s.PlayerId,
                Player = s.PlayerId is int id ? jogadores.GetValueOrDefault(id) : null
            });
        return l;
    }

    /// <summary>Jogadores citados no retrato (lugares, funções e instruções).</summary>
    public static IEnumerable<int> Jogadores(RetratoEscalacao r) =>
        r.Lugares.Select(s => s.PlayerId)
            .Concat(new[]
            {
                r.CaptainPlayerId, r.ShortFreeKick1PlayerId, r.ShortFreeKick2PlayerId, r.LongFreeKickPlayerId,
                r.PenaltiesPlayerId, r.CornerLeftPlayerId, r.CornerRightPlayerId,
                r.AttackingPlayer1Id, r.AttackingPlayer2Id, r.AttackingPlayer3Id,
                r.Avancadas?.AttackPlayer1Id, r.Avancadas?.AttackPlayer2Id, r.Avancadas?.DefensePlayer1Id, r.Avancadas?.DefensePlayer2Id
            })
            .Where(id => id is not null)
            .Select(id => id!.Value);
}
