using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Todas as partidas encerradas de um time, do lado dele ("pro" = o time, "contra" = o adversário): placar,
/// formação deduzida dos lugares dos titulares, números do PES, titulares e banco com a nota, lances e o registro
/// individual de cada jogador. Resultado segurado em /admin/resultados-pendentes não aparece (a partida ainda não
/// foi encerrada).
/// </summary>
public class PartidasDoTimeService : IPartidasDoTimeService
{
    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public PartidasDoTimeService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    public async Task<PartidasDoTimeDto?> DoTimeAsync(Guid timeId, int? temporada, CancellationToken ct)
    {
        var nomeDoTime = await _db.Teams.AsNoTracking()
            .Where(t => t.TeamId == timeId)
            .Select(t => t.TeamName)
            .FirstOrDefaultAsync(ct);
        if (nomeDoTime is null) return null;

        var query = _db.LigaPartidas.AsNoTracking()
            .Where(p => (p.TimeCasaId == timeId || p.TimeForaId == timeId) && p.Status == PartidaStatus.Encerrada);
        if (temporada is int ano)
            query = query.Where(p => p.Rodada.Liga.Temporada == ano);

        var partidas = await query
            .Select(p => new
            {
                p.PartidaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.IsWO, p.TemPenaltis,
                p.PenaltisVencedorId, p.DataHora, p.EncerradaEm,
                Casa = p.TimeCasa.TeamName, Fora = p.TimeFora.TeamName,
                p.Rodada.Numero, p.Rodada.Desempate, DataDaRodada = p.Rodada.DataHora,
                p.Rodada.LigaId, LigaNome = p.Rodada.Liga.Nome, LigaTipo = p.Rodada.Liga.Tipo,
                p.Rodada.Liga.Temporada, LigaCriadaEm = p.Rodada.Liga.CriadoEm
            })
            .ToListAsync(ct);

        var ids = partidas.Select(p => p.PartidaId).ToList();

        var fases = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => k.PartidaId != null && ids.Contains(k.PartidaId.Value))
            .Select(k => new { PartidaId = k.PartidaId!.Value, k.Fase })
            .ToDictionaryAsync(k => k.PartidaId, k => k.Fase, ct);

        var supercopasComSemifinal = (await _db.LigaTimes.AsNoTracking()
            .Where(t => t.Liga.Tipo == TipoCompetition.Supercopa)
            .GroupBy(t => t.LigaId)
            .Where(g => g.Count() > 2)
            .Select(g => g.Key)
            .ToListAsync(ct)).ToHashSet();

        var escalacoes = (await _db.LigaEscalacoes.AsNoTracking()
                .Where(e => ids.Contains(e.PartidaId))
                .OrderBy(e => e.Ordem)
                .Select(e => new { e.PartidaId, e.TimeId, e.JogadorId, e.Titular, e.SlotCode, Nome = e.Jogador.Name, e.Jogador.PositionId })
                .ToListAsync(ct))
            .ToLookup(e => (e.PartidaId, e.TimeId));

        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => ids.Contains(n.PartidaId))
            .Select(n => new { n.PartidaId, n.JogadorId, n.Nota, n.MelhorEmCampo })
            .ToDictionaryAsync(n => (n.PartidaId, n.JogadorId), n => (n.Nota, n.MelhorEmCampo), ct);

        var eventos = (await _db.LigaEventos.AsNoTracking()
                .Where(e => ids.Contains(e.PartidaId))
                .OrderBy(e => e.Minuto == null).ThenBy(e => e.Minuto).ThenBy(e => e.CriadoEm)
                .Select(e => new
                {
                    e.PartidaId, e.Tipo, e.TimeId, e.Minuto, e.JogadorId, Jogador = e.Jogador.Name,
                    e.AssistenteId, Assistente = e.Assistente != null ? e.Assistente.Name : null,
                    e.JogadorSaiuId, Saiu = e.JogadorSaiu != null ? e.JogadorSaiu.Name : null
                })
                .ToListAsync(ct))
            .ToLookup(e => e.PartidaId);

        var registros = (await _db.LigaEstatisticasJogadores.AsNoTracking()
                .Where(x => ids.Contains(x.PartidaId))
                .OrderBy(x => x.Ordem)
                .Select(x => new { Linha = x, Nome = x.Jogador != null ? x.Jogador.Name : x.NomePes })
                .ToListAsync(ct))
            .ToLookup(x => (x.Linha.PartidaId, x.Linha.TimeId));

        var jsons = await _db.LigaPartidaImportacoes.AsNoTracking()
            .Where(i => ids.Contains(i.PartidaId))
            .Select(i => new { i.PartidaId, i.Json })
            .ToDictionaryAsync(i => i.PartidaId, i => i.Json, ct);

        var formacoes = LineupTemplateCatalog.Atual.Formacoes
            .Select(f => (f.Nome, Codigos: f.Lugares.Select(l => l.Codigo.ToUpperInvariant()).ToHashSet()))
            .ToList();

        string? Formacao(Guid partidaId, Guid time)
        {
            var codigos = escalacoes[(partidaId, time)]
                .Where(e => e.Titular && e.SlotCode != null)
                .Select(e => e.SlotCode!.ToUpperInvariant())
                .ToHashSet();
            if (codigos.Count != LineupTemplateCatalog.TitularesPorFormacao) return null;
            return formacoes.FirstOrDefault(f => f.Codigos.SetEquals(codigos)).Nome;
        }

        IReadOnlyList<TitularDto> Jogadores(Guid partidaId, Guid time, bool titular) =>
            escalacoes[(partidaId, time)]
                .Where(e => e.Titular == titular)
                .Select(e =>
                {
                    var nota = notas.TryGetValue((partidaId, e.JogadorId), out var n) ? n : default((decimal, bool)?);
                    return new TitularDto(e.JogadorId, e.Nome, e.SlotCode,
                        LineupTemplateCatalog.SiglasPes.GetValueOrDefault(e.PositionId),
                        nota?.Item1, nota?.Item2 ?? false);
                })
                .ToList();

        IReadOnlyList<RegistroDoJogoDto> Registros(Guid partidaId, Guid time) =>
            registros[(partidaId, time)]
                .Select(r =>
                {
                    var x = r.Linha;
                    decimal? nota = x.JogadorId is int id && notas.TryGetValue((partidaId, id), out var n) ? n.Nota : null;
                    return new RegistroDoJogoDto(x.JogadorId, r.Nome, x.Posicao, nota, x.NotaPes, x.Minutos,
                        x.Gols, x.GolsDePenalti, x.GolsDeFalta, x.Assistencias, x.Chutes, x.ChutesAGol,
                        x.Passes, x.PassesCertos, x.Cruzamentos, x.Faltas, x.Impedimentos, x.CobrancasDeFalta,
                        x.Escanteios, x.Interceptacoes, x.Toques, x.DistanciaDeDrible, x.VelocidadeMedia,
                        x.Desarmes, x.DesarmesCertos, x.Afastamentos, x.ChutesSofridos, x.ChutesSofridosAGol, x.Defesas);
                })
                .ToList();

        var lista = partidas
            .OrderBy(p => p.DataHora ?? p.DataDaRodada ?? p.EncerradaEm ?? DateTime.MaxValue)
            .ThenBy(p => p.LigaCriadaEm)
            .ThenBy(p => p.Numero)
            .Select(p =>
            {
                var mandante = p.TimeCasaId == timeId;
                var adversarioId = mandante ? p.TimeForaId : p.TimeCasaId;
                var pro = mandante ? p.GolsCasa : p.GolsFora;
                var contra = mandante ? p.GolsFora : p.GolsCasa;
                FaseKnockout? fase = fases.TryGetValue(p.PartidaId, out var f) ? f : null;

                var resultado = pro > contra ? "V" : pro < contra ? "D"
                    : p.TemPenaltis && p.PenaltisVencedorId is Guid venceu ? (venceu == timeId ? "V" : "D")
                    : "E";

                var estatisticas = EstatisticasPesService.NumerosBrutos(jsons.GetValueOrDefault(p.PartidaId))
                    .ToDictionary(
                        n => n.Key.ToLowerInvariant(),
                        n => mandante ? new LadosDto<decimal>(n.Value.Casa, n.Value.Fora) : new LadosDto<decimal>(n.Value.Fora, n.Value.Casa));

                var lances = eventos[p.PartidaId]
                    .Select(e => new EventoDoTimeDto(e.Minuto, TipoDoLance(e.Tipo), e.TimeId == timeId ? "pro" : "contra",
                        e.JogadorId, e.Jogador, e.AssistenteId, e.Assistente, e.JogadorSaiuId, e.Saiu))
                    .ToList();

                return new PartidaDoTimeDto(
                    p.PartidaId,
                    p.LigaNome,
                    p.LigaTipo.ToString(),
                    p.Temporada,
                    Etapa(p.LigaTipo, p.Numero, p.Desempate, fase, supercopasComSemifinal.Contains(p.LigaId) && p.Numero == 1),
                    fase is null && p.Numero > 0 ? p.Numero : null,
                    p.DataHora ?? p.DataDaRodada ?? p.EncerradaEm,
                    mandante,
                    adversarioId,
                    mandante ? p.Fora : p.Casa,
                    new PlacarDoTimeDto(pro, contra, p.GolsCasa, p.GolsFora),
                    resultado,
                    p.IsWO,
                    p.TemPenaltis,
                    p.PenaltisVencedorId is Guid v ? (v == p.TimeCasaId ? p.Casa : p.Fora) : null,
                    new LadosDto<string?>(Formacao(p.PartidaId, timeId), Formacao(p.PartidaId, adversarioId)),
                    estatisticas,
                    new LadosDto<IReadOnlyList<TitularDto>>(Jogadores(p.PartidaId, timeId, true), Jogadores(p.PartidaId, adversarioId, true)),
                    new LadosDto<IReadOnlyList<TitularDto>>(Jogadores(p.PartidaId, timeId, false), Jogadores(p.PartidaId, adversarioId, false)),
                    lances,
                    new LadosDto<IReadOnlyList<RegistroDoJogoDto>>(Registros(p.PartidaId, timeId), Registros(p.PartidaId, adversarioId)));
            })
            .ToList();

        return new PartidasDoTimeDto(timeId, nomeDoTime, _time.GetUtcNow().UtcDateTime, lista.Count, lista);
    }

    private static string TipoDoLance(TipoEvento tipo) => tipo switch
    {
        TipoEvento.Gol => "gol",
        TipoEvento.GolContra => "gol_contra",
        TipoEvento.CartaoAmarelo => "cartao_amarelo",
        TipoEvento.CartaoVermelho => "cartao_vermelho",
        TipoEvento.Substituicao => "substituicao",
        _ => tipo.ToString().ToLowerInvariant()
    };

    /// <summary>Como no perfil do time: a fase do mata-mata, a etapa da Supercopa, "Jogo decisivo" ou "Rodada N".</summary>
    private static string Etapa(TipoCompetition tipo, int rodada, bool desempate, FaseKnockout? fase, bool semifinalDaSupercopa) =>
        fase is FaseKnockout f ? FasesKnockout.Nome(f)
            : tipo == TipoCompetition.Supercopa ? (semifinalDaSupercopa ? "Semifinal" : "Final")
            : desempate || rodada == -1 ? "Jogo decisivo"
            : rodada == -2 ? "Playoff de acesso"
            : rodada > 0 ? $"Rodada {rodada}"
            : "Jogo extra";
}
