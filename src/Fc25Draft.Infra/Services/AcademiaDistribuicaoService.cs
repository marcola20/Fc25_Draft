using System.Data;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>Distribuição dos atletas pelas academias (regras em <see cref="AcademiasDistribuicao"/>).</summary>
public class AcademiaDistribuicaoService : IAcademiaDistribuicaoService
{
    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public AcademiaDistribuicaoService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    private DateTime AgoraUtc => _time.GetUtcNow().UtcDateTime;

    private async Task<T> EmTransacaoAsync<T>(Func<Task<T>> acao, CancellationToken ct)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            try
            {
                var r = await acao();
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return r;
            }
            catch
            {
                _db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private Task EmTransacaoAsync(Func<Task> acao, CancellationToken ct) =>
        EmTransacaoAsync(async () => { await acao(); return true; }, ct);

    public async Task<int?> TemporadaAsync(CancellationToken ct) =>
        (await ComissaoService.TemporadaAtualAsync(_db, HorarioDeBrasilia.Agora(_time), ct)).Temporada
        ?? await _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base && l.Tipo == TipoCompetition.Liga && l.Temporada != null)
            .OrderByDescending(l => l.Temporada).Select(l => l.Temporada).FirstOrDefaultAsync(ct);

    private async Task<Liga?> LigaDeBaseAsync(int temporada, CancellationToken ct) =>
        await _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base && l.Temporada == temporada && l.Tipo == TipoCompetition.Liga)
            .OrderByDescending(l => l.CriadoEm)
            .FirstOrDefaultAsync(ct);

    private async Task<AcademiaDistribuicao> CarregarAsync(int temporada, CancellationToken ct) =>
        await _db.AcademiaDistribuicoes.Include(d => d.Cotas).Include(d => d.Atletas)
            .FirstOrDefaultAsync(d => d.Temporada == temporada, ct)
        ?? throw new InvalidOperationException($"Ainda não há distribuição de {temporada}: clique em \"Montar ranking\".");

    private static void ExigirRascunho(AcademiaDistribuicao d)
    {
        if (d.Status == StatusDistribuicao.Aplicada) throw new InvalidOperationException("A distribuição já foi aplicada nas academias: não muda mais.");
        if (d.Status == StatusDistribuicao.Sorteada) throw new InvalidOperationException("Já foi sorteada: desfaça o sorteio para mexer no ranking ou nas cotas.");
    }

    // ── Leitura ────────────────────────────────────────────────────────────────

    public async Task<AcademiaDistribuicaoDto?> ObterAsync(int temporada, CancellationToken ct)
    {
        var d = await _db.AcademiaDistribuicoes.AsNoTracking().Include(x => x.Cotas).Include(x => x.Atletas)
            .FirstOrDefaultAsync(x => x.Temporada == temporada, ct);
        return d is null ? null : await MontarAsync(d, ct);
    }

    private sealed record Contexto(
        List<AcademiaDistribuicaoAcademiaDto> Academias,
        List<AcademiaDistribuicaoAtletaDto> Atletas,
        List<string> Problemas);

    private async Task<AcademiaDistribuicaoDto> MontarAsync(AcademiaDistribuicao d, CancellationToken ct)
    {
        var ctx = await ContextoAsync(d, ct);
        var liga = await LigaDeBaseAsync(d.Temporada, ct);
        return new AcademiaDistribuicaoDto(d.DistribuicaoId, d.Temporada, d.Status, liga?.Nome,
            d.MediaReferencia, d.PesoDesempenho, d.LimiteDesempenho, d.JogosMinimos, d.DadosEm, d.SorteadaEm, d.AplicadaEm,
            d.Cotas.OrderBy(c => c.Categoria).ThenBy(c => c.Nivel)
                .Select(c => new AcademiaDistribuicaoCotaDto(c.Categoria, c.Nivel, c.Quantidade)).ToList(),
            ctx.Academias, ctx.Atletas, ctx.Problemas);
    }

    /// <summary>
    /// Junta jogador, nota, ranking e nível. No rascunho o ranking e o nível são recalculados agora (refletem cada ajuste);
    /// depois do sorteio valem os gravados.
    /// </summary>
    private async Task<Contexto> ContextoAsync(AcademiaDistribuicao d, CancellationToken ct)
    {
        var ids = d.Atletas.Select(a => a.PlayerId).ToList();
        var jogadores = await _db.Players.AsNoTracking()
            .Where(p => ids.Contains(p.PlayerId))
            .Select(p => new { p.PlayerId, p.Name, Posicao = p.Position.Name, p.PositionId, p.Age, p.Overall })
            .ToDictionaryAsync(p => p.PlayerId, ct);

        var academias = await _db.Academias.AsNoTracking()
            .OrderByDescending(a => a.Categoria).ThenBy(a => a.Nome)
            .Select(a => new { a.AcademiaId, a.Nome, a.Categoria, a.Vagas, TimeBase = a.TimeBase.TeamName })
            .ToListAsync(ct);
        var nomeDaAcademia = academias.ToDictionary(a => a.AcademiaId, a => a.Nome);

        // Vínculos de atleta abertos: academia atual de cada um e quem fica (não está no sorteio).
        var abertos = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.SaidaEm == null && !v.Complemento)
            .Select(v => new { v.PlayerId, v.AcademiaId, v.Jogador.PositionId })
            .ToListAsync(ct);
        var academiaAtual = abertos.GroupBy(v => v.PlayerId).ToDictionary(g => g.Key, g => g.First().AcademiaId);
        var noSorteio = d.Atletas.Where(a => !a.Excluido).Select(a => a.PlayerId).ToHashSet();
        var mantidos = abertos.Where(v => !noSorteio.Contains(v.PlayerId)).GroupBy(v => v.AcademiaId).ToDictionary(g => g.Key, g => g.Count());
        var mantidosSetor = abertos.Where(v => !noSorteio.Contains(v.PlayerId)).GroupBy(v => v.AcademiaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<SelecaoDaRodada.Setor, int>)g
                .GroupBy(v => SelecaoDaRodada.SetorDa(v.PositionId)).ToDictionary(x => x.Key, x => x.Count()));

        var complementosSetor = (await _db.AcademiaVinculos.AsNoTracking()
                .Where(v => v.SaidaEm == null && v.Complemento)
                .Select(v => new { v.AcademiaId, v.Jogador.PositionId })
                .ToListAsync(ct))
            .GroupBy(v => v.AcademiaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<SelecaoDaRodada.Setor, int>)g
                .GroupBy(v => SelecaoDaRodada.SetorDa(v.PositionId)).ToDictionary(x => x.Key, x => x.Count()));

        var academiasDto = academias
            .Select(a => new AcademiaDistribuicaoAcademiaDto(a.AcademiaId, a.Nome, a.Categoria, a.Vagas, mantidos.GetValueOrDefault(a.AcademiaId), a.TimeBase,
                mantidosSetor.GetValueOrDefault(a.AcademiaId) ?? new Dictionary<SelecaoDaRodada.Setor, int>(),
                complementosSetor.GetValueOrDefault(a.AcademiaId) ?? new Dictionary<SelecaoDaRodada.Setor, int>()))
            .ToList();
        int Cota(CategoriaAcademia c, NivelAtleta n) => d.Cotas.FirstOrDefault(x => x.Categoria == c && x.Nivel == n)?.Quantidade ?? 0;

        decimal Desempenho(AcademiaDistribuicaoAtleta a) =>
            AcademiasDistribuicao.Desempenho(a.Jogos, a.Media, d.MediaReferencia, d.PesoDesempenho, d.LimiteDesempenho, d.JogosMinimos);
        decimal Nota(AcademiaDistribuicaoAtleta a) => a.Potencial + Desempenho(a) + a.Ajuste;

        Dictionary<int, int> rankings;
        Dictionary<int, NivelAtleta> niveis;
        if (d.Status == StatusDistribuicao.Rascunho)
        {
            var ordenados = AcademiasDistribuicao.Ordenar(d.Atletas.Where(a => !a.Excluido && jogadores.ContainsKey(a.PlayerId)).Select(a =>
            {
                var j = jogadores[a.PlayerId];
                return new AcademiasDistribuicao.Ranqueavel(a.PlayerId, Nota(a), j.Overall, j.Age ?? 99, j.Name, a.NivelFixo);
            }));
            rankings = ordenados.Select((a, i) => (a.PlayerId, Posicao: i + 1)).ToDictionary(x => x.PlayerId, x => x.Posicao);
            var tamanhos = AcademiasDistribuicao.Niveis.ToDictionary(n => n, n => academiasDto.Sum(a => Cota(a.Categoria, n)));
            niveis = AcademiasDistribuicao.DarNiveis(ordenados, tamanhos);
        }
        else
        {
            rankings = d.Atletas.Where(a => a.Ranking is not null).ToDictionary(a => a.PlayerId, a => a.Ranking!.Value);
            niveis = d.Atletas.Where(a => a.Nivel is not null).ToDictionary(a => a.PlayerId, a => a.Nivel!.Value);
        }

        var atletas = d.Atletas
            .Where(a => jogadores.ContainsKey(a.PlayerId))
            .Select(a =>
            {
                var j = jogadores[a.PlayerId];
                return new AcademiaDistribuicaoAtletaDto(a.PlayerId, j.Name, j.Posicao, j.PositionId, j.Age, j.Overall,
                    a.Potencial, a.Jogos, a.Media, Desempenho(a), a.Ajuste, Nota(a),
                    rankings.TryGetValue(a.PlayerId, out var r) ? r : null,
                    niveis.TryGetValue(a.PlayerId, out var n) ? n : null,
                    a.NivelFixo, a.Excluido,
                    academiaAtual.TryGetValue(a.PlayerId, out var at) ? nomeDaAcademia.GetValueOrDefault(at) : null,
                    a.AcademiaId, a.AcademiaId is Guid s ? nomeDaAcademia.GetValueOrDefault(s) : null,
                    a.OrdemSorteio);
            })
            .OrderBy(a => a.Excluido).ThenBy(a => a.Ranking ?? int.MaxValue).ThenBy(a => a.Nome)
            .ToList();

        return new Contexto(academiasDto, atletas, Problemas(academiasDto, atletas, Cota));
    }

    /// <summary>O que impede o sorteio (vazio = pode sortear).</summary>
    private static List<string> Problemas(
        List<AcademiaDistribuicaoAcademiaDto> academias,
        List<AcademiaDistribuicaoAtletaDto> atletas,
        Func<CategoriaAcademia, NivelAtleta, int> cota)
    {
        var p = new List<string>();
        if (academias.Count == 0) p.Add("Não há academias cadastradas.");
        foreach (var a in academias)
        {
            var soma = AcademiasDistribuicao.Niveis.Sum(n => cota(a.Categoria, n));
            if (soma + a.Mantidos > a.Vagas)
                p.Add($"{a.Nome}: cotas somam {soma}{(a.Mantidos > 0 ? $" + {a.Mantidos} que já estão lá" : "")}, mas ela tem {a.Vagas} vagas.");
        }
        foreach (var n in AcademiasDistribuicao.Niveis.Where(n => n != NivelAtleta.Bronze))
        {
            var tamanho = academias.Sum(a => cota(a.Categoria, n));
            var no = atletas.Count(a => !a.Excluido && a.Nivel == n);
            if (no > tamanho)
                p.Add($"{AcademiasDistribuicao.Nome(n)}: {no} atletas com nível fixo, mas as cotas somam {tamanho}.");
        }
        if (atletas.All(a => a.Excluido)) p.Add("Ninguém no sorteio.");
        return p;
    }

    // ── Rascunho ───────────────────────────────────────────────────────────────

    public async Task<AcademiaDistribuicaoDto> AtualizarDadosAsync(int temporada, CancellationToken ct)
    {
        await EmTransacaoAsync(async () =>
        {
            var d = await _db.AcademiaDistribuicoes.Include(x => x.Cotas).Include(x => x.Atletas)
                .FirstOrDefaultAsync(x => x.Temporada == temporada, ct);
            var agora = AgoraUtc;
            if (d is null)
            {
                d = new AcademiaDistribuicao { DistribuicaoId = Guid.NewGuid(), Temporada = temporada, CriadaEm = agora };
                foreach (var (categoria, nivel, quantidade) in AcademiasDistribuicao.CotasPadrao)
                    d.Cotas.Add(new AcademiaDistribuicaoCota { Categoria = categoria, Nivel = nivel, Quantidade = quantidade });
                _db.AcademiaDistribuicoes.Add(d);
            }
            else ExigirRascunho(d);

            // Quem pode: sem clube, 15–23, que nunca saiu de academia para um clube.
            var elegiveis = await _db.Players.AsNoTracking()
                .Where(p => p.CurrentTeamId == null && !p.TeamRosters.Any() && p.InativoEm == null
                            && p.Age >= AcademiasRegras.IdadeMinima && p.Age <= AcademiasRegras.IdadeMaxima
                            && !_db.AcademiaEgressos.Any(e => e.PlayerId == p.PlayerId))
                .Select(p => new { p.PlayerId, p.Overall, p.Age })
                .ToListAsync(ct);
            var ids = elegiveis.Select(e => e.PlayerId).ToList();
            var potenciais = await _db.AcademiaPotenciais.AsNoTracking()
                .Where(x => ids.Contains(x.PlayerId))
                .ToDictionaryAsync(x => x.PlayerId, x => x.Potencial, ct);

            var notas = new Dictionary<int, (int Jogos, decimal Media)>();
            if (await LigaDeBaseAsync(temporada, ct) is { } liga)
            {
                notas = (await _db.LigaNotasJogadores.AsNoTracking()
                        .Where(n => n.Partida.Rodada.LigaId == liga.LigaId && n.Partida.Status == PartidaStatus.Encerrada && ids.Contains(n.JogadorId))
                        .Select(n => new { n.JogadorId, n.PartidaId, n.Nota })
                        .ToListAsync(ct))
                    .GroupBy(n => n.JogadorId)
                    .ToDictionary(g => g.Key, g => (g.Select(n => n.PartidaId).Distinct().Count(), MediaDeNotas.SemAPior(g.Select(n => n.Nota))));
            }

            var porJogador = d.Atletas.ToDictionary(a => a.PlayerId);
            foreach (var e in elegiveis)
            {
                if (!porJogador.TryGetValue(e.PlayerId, out var a))
                {
                    a = new AcademiaDistribuicaoAtleta { Id = Guid.NewGuid(), DistribuicaoId = d.DistribuicaoId, PlayerId = e.PlayerId };
                    d.Atletas.Add(a);
                }
                a.Potencial = potenciais.TryGetValue(e.PlayerId, out var pot)
                    ? pot
                    : AcademiasDesenvolvimento.PotencialInicial(e.Overall, e.Age ?? AcademiasRegras.IdadeMaxima);
                (a.Jogos, a.Media) = notas.TryGetValue(e.PlayerId, out var n) ? (n.Jogos, (decimal?)n.Media) : (0, null);
            }

            // Quem deixou de poder (assinou com clube, passou da idade) sai da lista.
            var ficam = ids.ToHashSet();
            foreach (var a in d.Atletas.Where(a => !ficam.Contains(a.PlayerId)).ToList())
            {
                d.Atletas.Remove(a);
                _db.AcademiaDistribuicaoAtletas.Remove(a);
            }
            d.DadosEm = agora;
        }, ct);

        return (await ObterAsync(temporada, ct))!;
    }

    public Task SalvarFormulaAsync(int temporada, decimal mediaReferencia, decimal peso, decimal limite, int jogosMinimos, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            ExigirRascunho(d);
            if (mediaReferencia is < 0 or > 10) throw new InvalidOperationException("A média de referência vai de 0 a 10.");
            if (peso is < 0 or > 50) throw new InvalidOperationException("O peso vai de 0 a 50.");
            if (limite is < 0 or > 50) throw new InvalidOperationException("O limite vai de 0 a 50.");
            if (jogosMinimos is < 1 or > 50) throw new InvalidOperationException("Jogos mínimos de 1 a 50.");
            d.MediaReferencia = mediaReferencia;
            d.PesoDesempenho = peso;
            d.LimiteDesempenho = limite;
            d.JogosMinimos = jogosMinimos;
        }, ct);

    public Task SalvarCotasAsync(int temporada, IReadOnlyCollection<AcademiaDistribuicaoCotaDto> cotas, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            ExigirRascunho(d);
            foreach (var c in cotas)
            {
                if (c.Quantidade is < 0 or > 40) throw new InvalidOperationException("Cada cota vai de 0 a 40.");
                var atual = d.Cotas.FirstOrDefault(x => x.Categoria == c.Categoria && x.Nivel == c.Nivel);
                if (atual is null)
                    d.Cotas.Add(new AcademiaDistribuicaoCota { DistribuicaoId = d.DistribuicaoId, Categoria = c.Categoria, Nivel = c.Nivel, Quantidade = c.Quantidade });
                else
                    atual.Quantidade = c.Quantidade;
            }
        }, ct);

    public Task AjustarAtletaAsync(int temporada, int playerId, decimal ajuste, NivelAtleta? nivelFixo, bool excluido, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            ExigirRascunho(d);
            var a = d.Atletas.FirstOrDefault(x => x.PlayerId == playerId)
                ?? throw new KeyNotFoundException("Jogador não está no ranking.");
            if (ajuste is < -50 or > 50) throw new InvalidOperationException("O ajuste vai de −50 a +50.");
            a.Ajuste = Math.Round(ajuste, 2);
            a.NivelFixo = nivelFixo;
            a.Excluido = excluido;
        }, ct);

    // ── Sorteio ────────────────────────────────────────────────────────────────

    public async Task<AcademiaDistribuicaoDto> SortearAsync(int temporada, CancellationToken ct)
    {
        await EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            ExigirRascunho(d);
            var ctx = await ContextoAsync(d, ct);
            if (ctx.Problemas.Count > 0) throw new InvalidOperationException(string.Join(" ", ctx.Problemas));

            int Cota(CategoriaAcademia c, NivelAtleta n) => d.Cotas.FirstOrDefault(x => x.Categoria == c && x.Nivel == n)?.Quantidade ?? 0;
            var noSorteio = ctx.Atletas.Where(a => !a.Excluido && a.Nivel is not null && a.Ranking is not null).ToList();
            var sorteados = AcademiasDistribuicao.Sortear(
                noSorteio.Select(a => new AcademiasDistribuicao.AtletaNoSorteio(a.PlayerId, a.Nivel!.Value, a.Ranking!.Value, SelecaoDaRodada.SetorDa(a.PositionId))).ToList(),
                ctx.Academias.Select(a => new AcademiasDistribuicao.AcademiaNoSorteio(a.AcademiaId, a.Categoria, a.Vagas - a.Mantidos, a.MantidosPorSetor)).ToList(),
                Cota,
                Random.Shared);

            var porId = sorteados.ToDictionary(s => s.PlayerId);
            var dto = noSorteio.ToDictionary(a => a.PlayerId);
            foreach (var a in d.Atletas)
            {
                if (dto.TryGetValue(a.PlayerId, out var x) && porId.TryGetValue(a.PlayerId, out var s))
                {
                    a.Nivel = x.Nivel;
                    a.Ranking = x.Ranking;
                    a.AcademiaId = s.AcademiaId;
                    a.OrdemSorteio = s.Ordem;
                }
                else
                {
                    a.Nivel = null; a.Ranking = null; a.AcademiaId = null; a.OrdemSorteio = null;
                }
            }
            d.Status = StatusDistribuicao.Sorteada;
            d.SorteadaEm = AgoraUtc;
        }, ct);

        return (await ObterAsync(temporada, ct))!;
    }

    public Task DesfazerSorteioAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            if (d.Status == StatusDistribuicao.Aplicada) throw new InvalidOperationException("Já aplicada nas academias: não dá para desfazer.");
            if (d.Status != StatusDistribuicao.Sorteada) return;
            foreach (var a in d.Atletas)
            {
                a.Nivel = null; a.Ranking = null; a.AcademiaId = null; a.OrdemSorteio = null;
            }
            d.Status = StatusDistribuicao.Rascunho;
            d.SorteadaEm = null;
        }, ct);

    public Task<string> AplicarAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            if (d.Status == StatusDistribuicao.Aplicada) throw new InvalidOperationException("Já aplicada.");
            if (d.Status != StatusDistribuicao.Sorteada) throw new InvalidOperationException("Sorteie antes de aplicar.");

            var noSorteio = d.Atletas.Where(a => a.OrdemSorteio is not null).ToList();
            var ids = noSorteio.Select(a => a.PlayerId).ToList();
            var jogadores = await _db.Players.Where(p => ids.Contains(p.PlayerId))
                .Select(p => new { p.PlayerId, p.Name, p.Age, p.Overall, p.CurrentTeamId, ComClube = p.TeamRosters.Any(), Inativo = p.InativoEm != null })
                .ToDictionaryAsync(p => p.PlayerId, ct);
            foreach (var a in noSorteio.Where(a => a.AcademiaId is not null))
            {
                var j = jogadores[a.PlayerId];
                if (j.Inativo)
                    throw new InvalidOperationException($"{j.Name} foi inativado depois do sorteio: desfaça e sorteie de novo.");
                if (j.CurrentTeamId is not null || j.ComClube)
                    throw new InvalidOperationException($"{j.Name} assinou com um clube depois do sorteio: desfaça e sorteie de novo.");
                if (j.Age is not (>= AcademiasRegras.IdadeMinima and <= AcademiasRegras.IdadeMaxima))
                    throw new InvalidOperationException($"{j.Name} não tem mais idade de academia: desfaça e sorteie de novo.");
            }

            // Todos do sorteio passam por ele: fecha o vínculo de quem muda de academia (ou ficou sem vaga).
            var agora = AgoraUtc;
            var abertos = await _db.AcademiaVinculos.Where(v => ids.Contains(v.PlayerId) && v.SaidaEm == null).ToListAsync(ct);
            var destino = noSorteio.ToDictionary(a => a.PlayerId, a => a.AcademiaId);
            var ficam = new HashSet<int>();
            foreach (var v in abertos)
            {
                if (!v.Complemento && destino[v.PlayerId] == v.AcademiaId) { ficam.Add(v.PlayerId); continue; }
                v.SaidaEm = agora;
                v.MotivoSaida = destino[v.PlayerId] is null ? "ADMIN" : "TRANSFERIDO";
            }
            await _db.SaveChangesAsync(ct); // libera o índice de "um vínculo aberto por jogador"

            var comPotencial = (await _db.AcademiaPotenciais.Where(x => ids.Contains(x.PlayerId)).Select(x => x.PlayerId).ToListAsync(ct)).ToHashSet();
            var lotados = 0;
            foreach (var a in noSorteio.Where(a => a.AcademiaId is not null && !ficam.Contains(a.PlayerId)))
            {
                var j = jogadores[a.PlayerId];
                _db.AcademiaVinculos.Add(new AcademiaVinculo
                {
                    VinculoId = Guid.NewGuid(), AcademiaId = a.AcademiaId!.Value, PlayerId = a.PlayerId, Complemento = false,
                    TemporadaEntrada = temporada, EntradaEm = agora
                });
                if (comPotencial.Add(a.PlayerId))
                    _db.AcademiaPotenciais.Add(AcademiaDesenvolvimentoService.NovoPotencial(a.PlayerId, j.Overall, j.Age!.Value, agora));
                lotados++;
            }
            await _db.SaveChangesAsync(ct);

            // Ninguém passa das vagas (quem já estava + sorteados).
            var lotacao = await _db.AcademiaVinculos.Where(v => v.SaidaEm == null && !v.Complemento)
                .GroupBy(v => v.AcademiaId).Select(g => new { g.Key, Total = g.Count() }).ToListAsync(ct);
            var vagas = await _db.Academias.ToDictionaryAsync(a => a.AcademiaId, a => new { a.Nome, a.Vagas }, ct);
            foreach (var l in lotacao.Where(l => l.Total > vagas[l.Key].Vagas))
                throw new InvalidOperationException($"{vagas[l.Key].Nome} ficaria com {l.Total} atletas para {vagas[l.Key].Vagas} vagas.");

            d.Status = StatusDistribuicao.Aplicada;
            d.AplicadaEm = agora;
            var semVaga = noSorteio.Count(a => a.AcademiaId is null);
            return $"{lotados} atleta(s) lotado(s) agora, {ficam.Count} já estavam na academia sorteada" +
                   (semVaga > 0 ? $", {semVaga} sem vaga (ficaram sem academia)." : ".");
        }, ct);

    public Task<string> SortearComplementosAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var d = await CarregarAsync(temporada, ct);
            if (d.Status != StatusDistribuicao.Aplicada)
                throw new InvalidOperationException("Aplique o sorteio nas academias antes: os complementos cobrem o que faltar depois dele.");

            var academias = await _db.Academias.AsNoTracking().Select(a => new { a.AcademiaId, a.Nome }).ToListAsync(ct);
            var abertos = await _db.AcademiaVinculos.AsNoTracking()
                .Where(v => v.SaidaEm == null)
                .Select(v => new { v.AcademiaId, v.PlayerId, v.Complemento, v.Jogador.PositionId })
                .ToListAsync(ct);
            var noSorteio = academias.Select(a =>
            {
                var meus = abertos.Where(v => v.AcademiaId == a.AcademiaId).ToList();
                return new AcademiasDistribuicao.AcademiaNosComplementos(a.AcademiaId,
                    meus.GroupBy(v => SelecaoDaRodada.SetorDa(v.PositionId)).ToDictionary(g => g.Key, g => g.Count()),
                    Math.Max(0, AcademiasRegras.MaxComplementos - meus.Count(v => v.Complemento)));
            }).ToList();

            var candidatos = (await _db.Players.AsNoTracking()
                    .Where(p => p.CurrentTeamId == null && !p.TeamRosters.Any() && p.InativoEm == null && p.AposentadoNaTemporada == null
                                && p.Age >= AcademiasRegras.IdadeMinimaComplemento && p.Age <= AcademiasRegras.IdadeMaximaComplemento
                                && !_db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.SaidaEm == null))
                    .Select(p => new { p.PlayerId, p.PositionId, p.Age })
                    .ToListAsync(ct))
                .GroupBy(p => SelecaoDaRodada.SetorDa(p.PositionId))
                .ToDictionary(g => g.Key, g => (IReadOnlyList<(int PlayerId, int Faixa)>)g
                    .Select(p => (p.PlayerId, Math.Max(0, (p.Age ?? 0) - AcademiasRegras.IdadePreferidaComplemento))).ToList());

            var escolhidos = AcademiasDistribuicao.SortearComplementos(noSorteio, candidatos, Random.Shared);
            var agora = AgoraUtc;
            foreach (var (academiaId, playerId, _) in escolhidos)
                _db.AcademiaVinculos.Add(new AcademiaVinculo
                {
                    VinculoId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = playerId, Complemento = true,
                    TemporadaEntrada = temporada, EntradaEm = agora
                });

            // O que não deu para cobrir (faltou gente na lista ou acabaram os 4).
            var restos = noSorteio.Select(a =>
                {
                    var ganhou = escolhidos.Where(e => e.AcademiaId == a.AcademiaId).GroupBy(e => e.Setor).ToDictionary(g => g.Key, g => g.Count());
                    var resto = AcademiasDistribuicao.Faltam(s => a.Tem.GetValueOrDefault(s) + ganhou.GetValueOrDefault(s));
                    return (Nome: academias.First(x => x.AcademiaId == a.AcademiaId).Nome, Resto: resto);
                })
                .Where(x => x.Resto.Count > 0)
                .ToList();
            var semCobrir = restos
                .Select(x => $"{x.Nome} ({string.Join(", ", x.Resto.Select(r => $"{r.Value} {SiglaSetor(r.Key)}"))})")
                .ToList();
            var faltaNaLista = restos.SelectMany(x => x.Resto.Keys).Distinct()
                .Where(s => escolhidos.Count(e => e.Setor == s) >= (candidatos.GetValueOrDefault(s)?.Count ?? 0))
                .OrderBy(s => s).Select(SiglaSetor).ToList();

            var msg = escolhidos.Count == 0 ? "Nenhum complemento sorteado" : $"{escolhidos.Count} complemento(s) sorteado(s)";
            if (semCobrir.Count == 0) return msg + ": todos os times completos.";
            return msg + $". Ainda falta: {string.Join("; ", semCobrir)}" +
                   (faltaNaLista.Count > 0 ? $" — acabaram os sem clube de {AcademiasRegras.IdadeMinimaComplemento}–{AcademiasRegras.IdadeMaximaComplemento} anos em {string.Join(", ", faltaNaLista)}." : ".");
        }, ct);

    public Task<int> TirarComplementosAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var agora = AgoraUtc;
            var abertos = await _db.AcademiaVinculos.Where(v => v.SaidaEm == null && v.Complemento).ToListAsync(ct);
            foreach (var v in abertos)
            {
                v.SaidaEm = agora;
                v.MotivoSaida = "ADMIN";
            }
            return abertos.Count;
        }, ct);

    private static string SiglaSetor(SelecaoDaRodada.Setor s) => s switch
    {
        SelecaoDaRodada.Setor.Goleiro => "GOL",
        SelecaoDaRodada.Setor.Defesa => "DEF",
        SelecaoDaRodada.Setor.Meio => "MEI",
        _ => "ATA"
    };
}
