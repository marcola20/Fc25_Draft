using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Liga de base (decisões de 30/11/2026): 10 times da Série B do PES com os sem clube até a idade do draft (e
/// zagueiros/laterais até 25), turno único, montados e sorteados pelo Editor PES. Os jogadores continuam SEM CLUBE
/// no site; o elenco da base fica em <see cref="LigaBaseJogador"/>. A liga é uma Liga comum (Divisao.Base): as
/// rodadas, a tabela, a importação do PES e as páginas são as mesmas; o resto do site ignora essa divisão.
/// </summary>
public sealed class LigaBaseService : ILigaBaseService
{
    public static readonly string[] Formacoes = { "4-4-2", "4-3-3", "4-1-2-1-2" };

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public LigaBaseService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    public async Task<LigaBaseRespostaDto> DefinirAsync(LigaBaseRequest request, CancellationToken ct)
    {
        if (request.Times is not { Count: >= 2 })
            throw new InvalidOperationException("O sorteio precisa ter ao menos 2 times.");
        var nomes = request.Times.Select(t => (t.Nome ?? "").Trim()).ToList();
        if (nomes.Any(n => n.Length == 0) || nomes.Select(NomesPes.Normalizar).Distinct().Count() != nomes.Count)
            throw new InvalidOperationException("Os times precisam de nome, sem repetir.");
        var repetidos = request.Times.SelectMany(t => t.Jogadores).GroupBy(j => j.PlayerId).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToList();
        if (repetidos.Count > 0)
            throw new InvalidOperationException($"Jogador em dois times da base: {string.Join(", ", repetidos)}.");

        var temporada = request.Temporada
            ?? await _db.Ligas.AsNoTracking()
                .Where(l => l.Temporada != null && l.Tipo == TipoCompetition.Liga && l.Divisao != Divisao.Base)
                .MaxAsync(l => l.Temporada, ct)
            ?? throw new InvalidOperationException("Não há temporada cadastrada para pôr a liga de base.");

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            var resposta = await GravarAsync(request, nomes, temporada, ct);
            await tx.CommitAsync(ct);
            return resposta;
        });
    }

    private async Task<LigaBaseRespostaDto> GravarAsync(LigaBaseRequest request, List<string> nomes, int temporada,
        CancellationToken ct)
    {
        var avisos = new List<string>();
        var agora = _time.GetUtcNow().UtcDateTime;

        // Times: o mesmo nome do PES. Um time do site com o mesmo nome não pode virar time da base.
        var todos = await _db.Teams.ToListAsync(ct);
        var times = new List<Team>();
        var criados = 0;
        foreach (var nome in nomes)
        {
            var time = todos.FirstOrDefault(t => NomesPes.MesmoTime(nome, t.TeamName));
            if (time is { EhBase: false })
                throw new InvalidOperationException($"\"{nome}\" já é um time do site; a base precisa de outro nome.");
            if (time is null)
            {
                time = new Team { TeamId = Guid.NewGuid(), TeamName = nome, EhBase = true };
                _db.Teams.Add(time);
                criados++;
            }
            times.Add(time);
        }

        // Uma Liga de Base por temporada; se a da temporada já acabou, o envio abre a edição seguinte
        // (2011 teve duas: a 1ª antes das academias e a 2ª, no meio da temporada, já com elas).
        var edicoes = await _db.Ligas.Include(l => l.Times)
            .Where(l => l.Divisao == Divisao.Base && l.Temporada == temporada)
            .OrderByDescending(l => l.CriadoEm)
            .ToListAsync(ct);
        var liga = edicoes.FirstOrDefault();
        if (liga is null || liga.Status == LigaStatus.Encerrada)
        {
            liga = new Liga
            {
                LigaId = Guid.NewGuid(),
                Nome = NomeDaEdicao(temporada, edicoes.Count + 1),
                TotalRodadas = times.Count - 1,   // turno único
                DataInicio = agora,
                DataFim = agora,
                Status = LigaStatus.Criada,
                Tipo = TipoCompetition.Liga,
                Temporada = temporada,
                Divisao = Divisao.Base,
                CriadoEm = agora,
                AtualizadoEm = agora
            };
            _db.Ligas.Add(liga);
        }

        var idsTimes = times.Select(t => t.TeamId).ToHashSet();
        if (liga.Status != LigaStatus.Criada && !liga.Times.Select(t => t.TimeId).ToHashSet().SetEquals(idsTimes))
            throw new InvalidOperationException(
                $"A {liga.Nome} já começou: dá para trocar elencos, mas não os times.");

        // Inscrição e formação de cada time.
        foreach (var velho in liga.Times.Where(t => !idsTimes.Contains(t.TimeId)).ToList())
            _db.LigaTimes.Remove(velho);
        for (var i = 0; i < times.Count; i++)
        {
            var formacao = request.Times[i].Formacao?.Trim();
            if (formacao is not null && !Formacoes.Contains(formacao))
                avisos.Add($"{times[i].TeamName}: formação \"{formacao}\" fora das combinadas.");
            var inscricao = liga.Times.FirstOrDefault(t => t.TimeId == times[i].TeamId);
            if (inscricao is null)
                liga.Times.Add(new LigaTime { Id = Guid.NewGuid(), LigaId = liga.LigaId, TimeId = times[i].TeamId, Formacao = formacao });
            else
                inscricao.Formacao = formacao;
        }

        // Elencos: substitui tudo pelo sorteio.
        var pedidos = request.Times.SelectMany(t => t.Jogadores).Select(j => j.PlayerId).ToList();
        var jogadores = await _db.Players.AsNoTracking()
            .Where(p => pedidos.Contains(p.PlayerId))
            .Select(p => new { p.PlayerId, p.Name, p.AposentadoEm, p.InativoEm, Clube = p.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault() })
            .ToDictionaryAsync(p => p.PlayerId, ct);
        await _db.LigaBaseJogadores.Where(x => x.LigaId == liga.LigaId).ExecuteDeleteAsync(ct);
        var total = 0;
        for (var i = 0; i < times.Count; i++)
        {
            foreach (var j in request.Times[i].Jogadores)
            {
                if (!jogadores.TryGetValue(j.PlayerId, out var p))
                {
                    avisos.Add($"{times[i].TeamName}: jogador {j.PlayerId} não existe no site — ficou de fora.");
                    continue;
                }
                if (p.InativoEm is not null)
                {
                    avisos.Add($"{p.Name} ({times[i].TeamName}) está inativo no site — ficou de fora.");
                    continue;
                }
                if (p.AposentadoEm is not null)
                    avisos.Add($"{p.Name} ({times[i].TeamName}) está aposentado no site.");
                if (p.Clube is not null)
                    avisos.Add($"{p.Name} ({times[i].TeamName}) já tem clube no site ({p.Clube}).");
                _db.LigaBaseJogadores.Add(new LigaBaseJogador
                {
                    Id = Guid.NewGuid(),
                    LigaId = liga.LigaId,
                    TimeId = times[i].TeamId,
                    PlayerId = j.PlayerId,
                    Papel = string.IsNullOrWhiteSpace(j.Papel) ? "RES" : j.Papel.Trim().ToUpperInvariant()[..Math.Min(5, j.Papel.Trim().Length)],
                    Titular = j.Titular,
                    Ordem = j.Ordem
                });
                total++;
            }
        }

        liga.TotalRodadas = times.Count - 1;   // turno único (decisão de 03/12/2026)
        liga.AtualizadoEm = agora;
        await _db.SaveChangesAsync(ct);

        return new LigaBaseRespostaDto(liga.LigaId, liga.Nome, temporada, criados, times.Count, total, avisos);
    }

    /// <summary>"Liga de Base 2011" na 1ª edição da temporada; "Liga de Base 2011 – 2ª edição" nas seguintes.</summary>
    public static string NomeDaEdicao(int temporada, int edicao) =>
        edicao <= 1 ? $"Liga de Base {temporada}" : $"Liga de Base {temporada} – {edicao}ª edição";

    public async Task<IReadOnlyDictionary<int, LigaBaseOlheiroDto>> GetOlheiroAsync(
        IReadOnlyCollection<int> playerIds, bool comJogos, CancellationToken ct)
    {
        var ids = playerIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, LigaBaseOlheiroDto>();

        // A liga de base mais recente de cada jogador (e o time dele lá).
        var elencos = await _db.LigaBaseJogadores.AsNoTracking()
            .Where(j => ids.Contains(j.PlayerId))
            .Select(j => new { j.PlayerId, j.LigaId, j.TimeId, j.Papel, Liga = j.Liga.Nome, j.Liga.Temporada, j.Liga.CriadoEm, Time = j.Time.TeamName })
            .ToListAsync(ct);
        var doJogador = elencos.GroupBy(e => e.PlayerId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Temporada).ThenByDescending(e => e.CriadoEm).First());
        if (doJogador.Count == 0) return new Dictionary<int, LigaBaseOlheiroDto>();

        var ligas = doJogador.Values.Select(e => e.LigaId).Distinct().ToList();
        var jogadores = doJogador.Keys.ToList();
        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Where(p => ligas.Contains(p.Rodada.LigaId) && p.Status == PartidaStatus.Encerrada)
            .Select(p => new
            {
                p.PartidaId, p.Rodada.LigaId, p.Rodada.Numero, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora,
                p.YoutubeVideoId, Casa = p.TimeCasa.TeamName, Fora = p.TimeFora.TeamName
            })
            .ToListAsync(ct);
        var idsPartidas = partidas.Select(p => p.PartidaId).ToList();

        var titulares = await _db.LigaEscalacoes.AsNoTracking()
            .Where(e => idsPartidas.Contains(e.PartidaId) && jogadores.Contains(e.JogadorId) && e.Titular)
            .Select(e => new { e.PartidaId, e.JogadorId })
            .ToListAsync(ct);
        var eventos = await _db.LigaEventos.AsNoTracking()
            .Where(e => idsPartidas.Contains(e.PartidaId)
                        && (jogadores.Contains(e.JogadorId) || (e.AssistenteId != null && jogadores.Contains(e.AssistenteId.Value))))
            .Select(e => new { e.PartidaId, e.Tipo, e.JogadorId, e.AssistenteId })
            .ToListAsync(ct);
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => idsPartidas.Contains(n.PartidaId) && jogadores.Contains(n.JogadorId))
            .Select(n => new { n.PartidaId, n.JogadorId, n.Nota, n.MelhorEmCampo })
            .ToListAsync(ct);

        var resultado = new Dictionary<int, LigaBaseOlheiroDto>();
        foreach (var (pid, e) in doJogador)
        {
            // Os jogos do time dele na liga (o elenco da base é fixo; quem assinou com um clube para de somar).
            var jogosDoTime = partidas.Where(p => p.LigaId == e.LigaId && (p.TimeCasaId == e.TimeId || p.TimeForaId == e.TimeId))
                .OrderBy(p => p.Numero).ToList();
            var lista = new List<LigaBaseJogoDto>();
            foreach (var p in jogosDoTime)
            {
                var titular = titulares.Any(t => t.PartidaId == p.PartidaId && t.JogadorId == pid);
                var entrou = eventos.Any(x => x.PartidaId == p.PartidaId && x.Tipo == TipoEvento.Substituicao && x.JogadorId == pid);
                var nota = notas.FirstOrDefault(n => n.PartidaId == p.PartidaId && n.JogadorId == pid);
                var emCasa = p.TimeCasaId == e.TimeId;
                lista.Add(new LigaBaseJogoDto(
                    p.PartidaId, p.Numero, emCasa ? p.Fora : p.Casa, emCasa,
                    emCasa ? p.GolsCasa : p.GolsFora, emCasa ? p.GolsFora : p.GolsCasa,
                    titular || entrou || nota is not null, titular || nota is not null,
                    eventos.Count(x => x.PartidaId == p.PartidaId && x.Tipo == TipoEvento.Gol && x.JogadorId == pid),
                    eventos.Count(x => x.PartidaId == p.PartidaId && x.Tipo == TipoEvento.Gol && x.AssistenteId == pid),
                    nota?.Nota, nota?.MelhorEmCampo == true, p.YoutubeVideoId));
            }
            var jogou = lista.Where(j => j.Jogou).ToList();
            var notasDele = jogou.Where(j => j.Nota is not null).Select(j => j.Nota!.Value).ToList();
            resultado[pid] = new LigaBaseOlheiroDto(
                pid, e.LigaId, e.Liga, e.Temporada, e.TimeId, e.Time, e.Papel,
                jogou.Count, jogou.Count(j => j.Titular), jogou.Sum(j => j.Gols), jogou.Sum(j => j.Assistencias),
                notasDele.Count > 0 ? Math.Round(notasDele.Average(), 2) : null, jogou.Count(j => j.MelhorEmCampo),
                eventos.Count(x => x.JogadorId == pid && x.Tipo == TipoEvento.CartaoAmarelo && jogosDoTime.Any(p => p.PartidaId == x.PartidaId)),
                eventos.Count(x => x.JogadorId == pid && x.Tipo == TipoEvento.CartaoVermelho && jogosDoTime.Any(p => p.PartidaId == x.PartidaId)),
                jogou.Count(j => j.YoutubeVideoId is not null),
                comJogos ? lista : null);
        }
        return resultado;
    }

    public async Task<LigaBaseAtualDto?> GetAtualAsync(CancellationToken ct)
    {
        var liga = await _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base)
            .OrderByDescending(l => l.Temporada).ThenByDescending(l => l.CriadoEm)
            .Select(l => new { l.LigaId, l.Nome })
            .FirstOrDefaultAsync(ct);
        return liga is null ? null : new LigaBaseAtualDto(liga.LigaId, liga.Nome, await GetElencosAsync(liga.LigaId, ct));
    }

    public async Task<IReadOnlyList<LigaBaseElencoDto>> GetElencosAsync(Guid ligaId, CancellationToken ct)
    {
        var times = await _db.LigaTimes.AsNoTracking()
            .Where(t => t.LigaId == ligaId)
            .Select(t => new { t.TimeId, t.Time.TeamName, t.Formacao })
            .ToListAsync(ct);
        var jogadores = await _db.LigaBaseJogadores.AsNoTracking()
            .Where(j => j.LigaId == ligaId && j.Jogador.InativoEm == null)
            .Select(j => new
            {
                j.TimeId,
                Dto = new LigaBaseJogadorDto(j.PlayerId, j.Jogador.Name, j.Jogador.Age, j.Jogador.Overall,
                    j.Jogador.PositionId, j.Papel, j.Titular, j.Ordem,
                    j.Jogador.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault())
            })
            .ToListAsync(ct);
        return times
            .OrderBy(t => t.TeamName)
            .Select(t => new LigaBaseElencoDto(t.TimeId, t.TeamName, t.Formacao,
                jogadores.Where(j => j.TimeId == t.TimeId).Select(j => j.Dto).OrderBy(j => j.Ordem).ToList()))
            .ToList();
    }
}
