using System.Text.Json;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>Rodada em andamento no PES: ver <see cref="ITravaEscalacaoService"/> e <see cref="EscalacaoTravada"/>.</summary>
public class TravaEscalacaoService : ITravaEscalacaoService
{
    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public TravaEscalacaoService(DraftDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task<IReadOnlyList<RodadaTravadaDto>> RodadasTravadasAsync(CancellationToken ct)
    {
        // Jogo encerrado (liberado ou encerrado à mão) já não segura ninguém.
        await _db.EscalacoesTravadas.Where(x => x.Partida.Status == PartidaStatus.Encerrada).ExecuteDeleteAsync(ct);

        var linhas = await _db.EscalacoesTravadas.AsNoTracking()
            .Select(x => new
            {
                x.RodadaId,
                Competicao = x.Rodada.Liga.Nome,
                x.Rodada.Numero,
                x.TravadaEm,
                Desde = x.GravandoDesde ?? x.TravadaEm,
                x.TimeId,
                Nome = x.Time.TeamName,
                SemEscalacao = x.Retrato == null
            })
            .ToListAsync(ct);

        var gravando = linhas.OrderByDescending(x => x.Desde).FirstOrDefault()?.RodadaId;
        return linhas
            .GroupBy(x => x.RodadaId)
            .Select(g => new RodadaTravadaDto(
                g.Key, g.First().Competicao, g.First().Numero, g.Min(x => x.TravadaEm),
                g.OrderBy(x => x.Nome).Select(x => new TimeTravadoDto(x.TimeId, x.Nome, x.SemEscalacao)).ToList(),
                g.Key == gravando))
            .OrderBy(r => r.TravadaEm)
            .ToList();
    }

    public async Task<IReadOnlyList<RodadaParaTravarDto>> RodadasParaTravarAsync(CancellationToken ct)
    {
        var rodadas = await _db.LigaRodadas.AsNoTracking()
            .Where(r => r.Liga.Status != LigaStatus.Encerrada
                        && r.Liga.Divisao != Divisao.Base
                        && r.Partidas.Any(p => p.Status != PartidaStatus.Encerrada && !p.IsWO))
            .Select(r => new
            {
                r.RodadaId,
                r.Liga.Nome,
                r.Numero,
                DataHora = r.DataHora ?? r.Partidas.Min(p => p.DataHora),
                Abertos = r.Partidas.Count(p => p.Status != PartidaStatus.Encerrada && !p.IsWO)
            })
            .ToListAsync(ct);

        return rodadas
            .OrderBy(r => r.DataHora is null).ThenBy(r => r.DataHora).ThenBy(r => r.Nome).ThenBy(r => r.Numero)
            .Select(r => new RodadaParaTravarDto(r.RodadaId, r.Nome, r.Numero, r.DataHora, r.Abertos))
            .ToList();
    }

    public async Task<RodadaTravadaDto> TravarAsync(Guid rodadaId, CancellationToken ct)
    {
        var rodada = await _db.LigaRodadas.AsNoTracking()
            .Where(r => r.RodadaId == rodadaId)
            .Select(r => new { r.RodadaId, r.Liga.Nome, r.Numero })
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("Rodada não encontrada.");

        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.RodadaId == rodadaId && p.Status != PartidaStatus.Encerrada && !p.IsWO)
            .Select(p => new { p.PartidaId, p.TimeCasaId, p.TimeForaId })
            .ToListAsync(ct);
        if (partidas.Count == 0)
            throw new InvalidOperationException("Esta rodada não tem jogo em aberto para travar.");

        var jaTravados = await _db.EscalacoesTravadas.AsNoTracking()
            .Where(x => x.RodadaId == rodadaId)
            .Select(x => new { x.PartidaId, x.TimeId })
            .ToListAsync(ct);

        var alvos = partidas
            .SelectMany(p => new[] { (p.PartidaId, TimeId: p.TimeCasaId), (p.PartidaId, TimeId: p.TimeForaId) })
            .Where(a => !jaTravados.Any(j => j.PartidaId == a.PartidaId && j.TimeId == a.TimeId))
            .ToList();
        var times = alvos.Select(a => a.TimeId).Distinct().ToList();

        // Sempre a escalação ativa de agora, mesmo com o time travado em outra rodada: dá para gravar a Copa e a liga
        // sem liberar nada no meio, e o que o time mudou depois da primeira vale na segunda.
        var ativas = await _db.TeamLineups.AsNoTracking().AsSplitQuery()
            .Where(l => l.IsActive && times.Contains(l.TeamId))
            .Include(l => l.Slots)
            .Include(l => l.OffensiveInstructions)
            .Include(l => l.DefensiveInstructions)
            .Include(l => l.AdvancedInstructions)
            .ToListAsync(ct);

        var agora = _time.GetUtcNow().UtcDateTime;
        foreach (var (partidaId, timeId) in alvos)
        {
            var retrato = ativas.FirstOrDefault(l => l.TeamId == timeId) is { } ativa
                ? EscalacoesTravadas.Serializar(EscalacoesTravadas.Retrato(ativa))
                : null;

            _db.EscalacoesTravadas.Add(new EscalacaoTravada
            {
                Id = Guid.NewGuid(), RodadaId = rodadaId, PartidaId = partidaId, TimeId = timeId, Retrato = retrato, TravadaEm = agora,
                GravandoDesde = agora
            });
        }
        await _db.SaveChangesAsync(ct);
        await GravarAsync(rodadaId, ct);

        return (await RodadasTravadasAsync(ct)).First(r => r.RodadaId == rodadaId);
    }

    public async Task GravarAsync(Guid rodadaId, CancellationToken ct)
    {
        var agora = _time.GetUtcNow().UtcDateTime;
        await _db.EscalacoesTravadas.Where(x => x.RodadaId == rodadaId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.GravandoDesde, agora), ct);
    }

    public async Task DestravarAsync(Guid rodadaId, CancellationToken ct) =>
        await _db.EscalacoesTravadas.Where(x => x.RodadaId == rodadaId).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<RetratoDepoisDoJogoDto>> RetratosDepoisDoJogoAsync(CancellationToken ct)
    {
        var achados = await RetratosComVistaAsync(null, null, ct);
        var ids = achados
            .SelectMany(a => Titulares(a.Retrato).Concat(Titulares(a.Vista)))
            .Distinct().ToList();
        var nomes = await _db.Players.AsNoTracking()
            .Where(p => ids.Contains(p.PlayerId))
            .ToDictionaryAsync(p => p.PlayerId, p => p.Name, ct);
        List<string> Nomes(IEnumerable<int> jogadores) => jogadores.Select(id => nomes.GetValueOrDefault(id) ?? $"#{id}").ToList();

        return achados
            .OrderBy(a => a.Nome)
            .Select(a => new RetratoDepoisDoJogoDto(a.RodadaId, a.TimeId, a.Nome, a.Retrato.UpdatedAt, a.VistaEm,
                Nomes(Titulares(a.Vista).Except(Titulares(a.Retrato))),
                Nomes(Titulares(a.Retrato).Except(Titulares(a.Vista)))))
            .ToList();
    }

    public async Task UsarADoJogoAsync(Guid rodadaId, Guid timeId, CancellationToken ct)
    {
        var achados = await RetratosComVistaAsync(rodadaId, timeId, ct);
        if (achados.Count == 0)
            throw new InvalidOperationException("Este time já está com a escalação que foi para o jogo.");

        foreach (var a in achados)
        {
            var json = EscalacoesTravadas.Serializar(a.Vista);
            await _db.EscalacoesTravadas.Where(x => x.Id == a.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Retrato, json), ct);
        }
    }

    private sealed record RetratoComVista(
        Guid Id, Guid RodadaId, Guid TimeId, string Nome, RetratoEscalacao Retrato, RetratoEscalacao Vista, DateTime VistaEm);

    /// <summary>Retratos salvos pelo time depois da última vez que a escalação foi vista, com a versão vista.</summary>
    private async Task<List<RetratoComVista>> RetratosComVistaAsync(Guid? rodadaId, Guid? timeId, CancellationToken ct)
    {
        var travadas = await _db.EscalacoesTravadas.AsNoTracking()
            .Where(x => x.Retrato != null && x.Partida.Status != PartidaStatus.Encerrada
                        && (rodadaId == null || x.RodadaId == rodadaId) && (timeId == null || x.TimeId == timeId))
            .Select(x => new { x.Id, x.RodadaId, x.TimeId, Nome = x.Time.TeamName, x.Retrato })
            .ToListAsync(ct);
        var retratos = travadas.Select(x => (Linha: x, Retrato: EscalacoesTravadas.Ler(x.Retrato)!)).ToList();

        var ids = retratos.Select(x => x.Retrato.LineupId).Distinct().ToList();
        var vistas = await _db.TeamLineups.AsNoTracking()
            .Where(l => ids.Contains(l.LineupId) && l.LastSeenSnapshotJson != null && l.LastSeenAtUtc != null)
            .Select(l => new { l.LineupId, Json = l.LastSeenSnapshotJson!, Em = l.LastSeenAtUtc!.Value })
            .ToDictionaryAsync(l => l.LineupId, ct);

        var achados = new List<RetratoComVista>();
        foreach (var (linha, retrato) in retratos)
        {
            if (!vistas.TryGetValue(retrato.LineupId, out var v) || retrato.UpdatedAt <= v.Em) continue;
            if (JsonSerializer.Deserialize<TeamLineupDto>(v.Json) is not { } vista) continue;
            achados.Add(new RetratoComVista(linha.Id, linha.RodadaId, linha.TimeId, linha.Nome, retrato,
                EscalacoesTravadas.Retrato(vista), v.Em));
        }
        return achados;
    }

    private static IEnumerable<int> Titulares(RetratoEscalacao r) =>
        r.Lugares.Where(l => !l.IsBench && l.PlayerId is not null).Select(l => l.PlayerId!.Value);

    public async Task<TravaDoTimeDto?> TravaDoTimeAsync(Guid timeId, CancellationToken ct)
    {
        var trava = await _db.EscalacoesTravadas.AsNoTracking()
            .Where(x => x.TimeId == timeId && x.Partida.Status != PartidaStatus.Encerrada)
            .OrderByDescending(x => x.TravadaEm)
            .Select(x => new
            {
                Competicao = x.Rodada.Liga.Nome,
                x.Rodada.Numero,
                Adversario = x.Partida.TimeCasaId == timeId ? x.Partida.TimeFora.TeamName : x.Partida.TimeCasa.TeamName,
                x.TravadaEm,
                x.Retrato
            })
            .FirstOrDefaultAsync(ct);
        if (trava is null) return null;

        // Mudou desde então: a ativa de agora não é a mesma versão da que foi retratada.
        var retrato = EscalacoesTravadas.Ler(trava.Retrato);
        var ativa = await _db.TeamLineups.AsNoTracking()
            .Where(l => l.TeamId == timeId && l.IsActive)
            .Select(l => new { l.LineupId, l.UpdatedAt })
            .FirstOrDefaultAsync(ct);
        var mudou = retrato is null
            ? ativa is not null
            : ativa is null || ativa.LineupId != retrato.LineupId || ativa.UpdatedAt != retrato.UpdatedAt;

        return new TravaDoTimeDto(trava.Competicao, trava.Numero, trava.Adversario, trava.TravadaEm, mudou);
    }
}
