using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Evolução de fim de temporada: a conta de cada jogador (curva G pela idade + desempenho), aplicada uma vez por
/// temporada nos atributos e no overall. Cada mudança vira uma <see cref="EvolucaoPes"/> que o Editor PES grava no save.
/// </summary>
public class EvolucaoTemporadaService : IEvolucaoTemporadaService
{
    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public EvolucaoTemporadaService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    // ── Prévia ─────────────────────────────────────────────────────────────

    public async Task<EvolucaoPreviaDto> GetPreviaAsync(int temporada, CancellationToken ct, IReadOnlyCollection<int>? surpresasCanceladas = null)
    {
        var registro = await _db.EvolucoesDaTemporada.AsNoTracking().FirstOrDefaultAsync(e => e.Temporada == temporada, ct);
        if (registro is null)
            return new EvolucaoPreviaDto(temporada, null, false,
                (await CalcularAsync(temporada, surpresasCanceladas, ct)).Select(c => c.Linha).ToArray());

        var linhas = await _db.VariacoesDaTemporada.AsNoTracking()
            .Where(v => v.Temporada == temporada)
            .Select(v => new
            {
                Linha = new EvolucaoLinhaDto(
                    v.PlayerId, v.Player.Name, v.Player.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault(),
                    v.Player.Position.Name, v.Idade, v.OverallAntes, v.OverallDepois, v.Pontos, v.Variacao, v.Curva, v.Desempenho,
                    v.JogosDoClube, v.Titular, v.NotaMedia, v.Explicacao, "", v.Surpresa),
                Mudancas = _db.EvolucoesPes.Where(e => e.EvolucaoPesId == v.EvolucaoPesId).Select(e => e.Mudancas).FirstOrDefault()
            })
            .ToListAsync(ct);

        var evolucaoIds = await _db.VariacoesDaTemporada.AsNoTracking()
            .Where(v => v.Temporada == temporada && v.EvolucaoPesId != null)
            .Select(v => v.EvolucaoPesId!.Value)
            .ToListAsync(ct);
        var jaNoJogo = await _db.EvolucoesPes.AsNoTracking()
            .AnyAsync(e => evolucaoIds.Contains(e.EvolucaoPesId) && e.AplicadaNoJogoEmUtc != null, ct);

        return new EvolucaoPreviaDto(temporada, registro.AplicadaEm, !jaNoJogo, Ordenar(linhas.Select(l =>
            l.Mudancas is null
                ? l.Linha
                : l.Linha with { Atributos = OverallPes.DescreverMudancas(new int[OverallPes.NumAtributos], l.Mudancas.Split(',').Select(int.Parse).ToArray()) })));
    }

    /// <param name="Novos">Atributos depois da evolução; nulo para quem não tem atributos do jogo.</param>
    private sealed record Calculo(EvolucaoLinhaDto Linha, DesempenhoTemporada Desempenho, int[]? Antes, int[]? Novos, int Afetados);

    /// <summary>A conta de todos os jogadores com idade, pelos jogos da temporada.</summary>
    private async Task<IReadOnlyList<Calculo>> CalcularAsync(int temporada, IReadOnlyCollection<int>? surpresasCanceladas, CancellationToken ct)
    {
        // A idade que vale é a da temporada: se a próxima já fez aniversário, desconta.
        var aniversariosDepois = await _db.EnvelhecimentosTemporada.AsNoTracking().CountAsync(e => e.Temporada > temporada, ct);

        var jogadores = await _db.Players.AsNoTracking()
            // Quem anunciou que esta é a última temporada se aposenta na virada: não evolui mais.
            .Where(p => p.Age != null && p.InativoEm == null && p.AposentadoNaTemporada == null && (p.UltimaTemporada == null || p.UltimaTemporada > temporada))
            .Select(p => new
            {
                p.PlayerId, p.Name, Idade = p.Age!.Value - aniversariosDepois, p.Overall, p.PositionId, Posicao = p.Position.Name,
                p.Atributos,
                TimeId = p.TeamRosters.Select(r => (Guid?)r.TeamId).FirstOrDefault(),
                TimeNome = p.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault()
            })
            .ToListAsync(ct);

        // Liga de base fica fora (só vitrine do draft): titular e nota lá não contam.
        var partidas = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada && p.Rodada.Liga.Temporada == temporada)
            .Select(p => new { p.PartidaId, Quando = p.EncerradaEm ?? p.Rodada.DataHora })
            .ToListAsync(ct);
        var ids = partidas.Select(p => p.PartidaId).ToList();
        var quando = partidas.ToDictionary(p => p.PartidaId, p => p.Quando);

        // Escalação gravada no fim do jogo: só os titulares. É ela que diz quem começou e quais jogos do clube contam.
        var titulares = await _db.LigaEscalacoes.AsNoTracking()
            .Where(e => ids.Contains(e.PartidaId) && e.Titular)
            .Select(e => new { e.PartidaId, e.TimeId, e.JogadorId })
            .ToListAsync(ct);
        var jogosComEscalacao = titulares
            .Select(t => (t.TimeId, t.PartidaId)).Distinct()
            .GroupBy(x => x.TimeId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.PartidaId).ToList());
        var titularesPorJogador = titulares.GroupBy(t => t.JogadorId).ToDictionary(g => g.Key, g => g.ToList());

        var notas = (await _db.LigaNotasJogadores.AsNoTracking()
                .Where(n => ids.Contains(n.PartidaId))
                .Select(n => new { n.JogadorId, n.Nota })
                .ToListAsync(ct))
            .GroupBy(n => n.JogadorId)
            .ToDictionary(g => g.Key, g => (Media: Math.Round(g.Average(n => n.Nota), 2), Jogos: g.Count()));

        // Quando cada um chegou ao clube atual: jogo do clube antes disso não conta contra ele.
        var chegadas = (await _db.TransferHistories.AsNoTracking()
                .Where(t => t.ToTeamId != null)
                .Select(t => new { t.PlayerId, t.ToTeamId, t.PerformedAtUtc })
                .ToListAsync(ct))
            .GroupBy(t => (t.PlayerId, t.ToTeamId!.Value))
            .ToDictionary(g => g.Key, g => g.Max(t => t.PerformedAtUtc));

        // Padrinho que cumpriu a temporada com o afilhado treinando: cai menos.
        var padrinhos = await TreinoService.PadrinhosComBonusAsync(_db, temporada, ct);

        // Preparador físico: os mais velhos de cada time que contratou caem menos.
        var timesComPreparador = await ComissaoService.TimesComAsync(_db, temporada, CargoDaComissao.PreparadorFisico, ct);
        var doPreparador = jogadores
            .Where(j => j.TimeId is Guid t && timesComPreparador.Contains(t))
            .GroupBy(j => j.TimeId)
            .SelectMany(g => g.OrderByDescending(j => j.Idade).ThenByDescending(j => j.Overall).Take(ComissaoCriterios.VeteranosDoPreparador))
            .Select(j => j.PlayerId)
            .ToHashSet();

        var resultado = new List<Calculo>(jogadores.Count);
        foreach (var j in jogadores)
        {
            var dele = titularesPorJogador.GetValueOrDefault(j.PlayerId) ?? [];
            var jogosDoClube = 0;
            if (j.TimeId is Guid time)
            {
                var desde = chegadas.TryGetValue((j.PlayerId, time), out var c) ? c : (DateTime?)null;
                jogosDoClube = (jogosComEscalacao.GetValueOrDefault(time) ?? [])
                    .Count(pid => desde is null || quando[pid] is not DateTime q || q >= desde);
                // Jogos que ele começou por outro clube na temporada (antes de ser transferido).
                jogosDoClube += dele.Count(t => t.TimeId != time);
            }

            var nota = notas.TryGetValue(j.PlayerId, out var n) ? n : default;
            var desempenho = new DesempenhoTemporada(
                j.TimeId is null, jogosDoClube, dele.Count, nota.Jogos > 0 ? nota.Media : null, nota.Jogos);
            var dto = j.Atributos is null ? null : AtributosPes.ParaDto(j.Atributos);
            var goleiro = dto?.PosicaoPes is int pp ? pp == 0 : j.PositionId == (short)PositionType.Goleiro;
            var surpresa = surpresasCanceladas?.Contains(j.PlayerId) == true ? 0 : EvolucaoTemporada.Surpresa(temporada, j.PlayerId, j.Idade);
            var conta = EvolucaoTemporada.Calcular(j.Idade, goleiro, desempenho, surpresa, padrinhos.GetValueOrDefault(j.PlayerId),
                doPreparador.Contains(j.PlayerId));
            var pontos = conta.Total;
            var afetados = EvolucaoTemporada.AtributosAfetados(temporada, j.PlayerId, pontos, goleiro);

            // Os pontos vão para os atributos; o overall é o que a fórmula der.
            int[]? antes = null, novos = null;
            var depois = j.Overall;
            var atributos = "";
            if (dto?.PosicaoPes is int pos)
            {
                antes = OverallPes.Valores(dto);
                novos = OverallPes.AplicarPontos(antes, pos, dto.EstiloDeJogo, dto.PeFracoUso, dto.PeFracoPrecisao, pontos, afetados);
                depois = Math.Clamp(OverallPes.Arredondar(OverallPes.Calcular(novos, pos, dto.PeFracoUso, dto.PeFracoPrecisao)), 1, 99);
                atributos = OverallPes.DescreverMudancas(antes, novos);
            }
            else
            {
                // Sem atributos do jogo: só o overall do site muda, pela metade dos pontos (como os atributos fariam).
                depois = Math.Clamp(j.Overall + pontos / 2, AtributosPes.Minimo, AtributosPes.Maximo);
            }

            var motivos = conta.Motivos.ToList();
            if (pontos != 0) motivos.Add($"{EvolucaoTemporada.Sinal(pontos)} em {afetados} atributos");

            resultado.Add(new Calculo(
                new EvolucaoLinhaDto(j.PlayerId, j.Name, j.TimeNome, j.Posicao, j.Idade, j.Overall, depois, pontos, depois - j.Overall,
                    conta.Curva, conta.Desempenho, jogosDoClube, dele.Count, desempenho.NotaMedia, string.Join(" · ", motivos), atributos,
                    conta.Surpresa),
                desempenho, antes, novos, afetados));
        }

        return resultado.OrderByDescending(r => r.Linha.Pontos).ThenByDescending(r => r.Linha.Variacao)
            .ThenByDescending(r => r.Linha.OverallAntes).ToArray();
    }

    private static IReadOnlyList<EvolucaoLinhaDto> Ordenar(IEnumerable<EvolucaoLinhaDto> linhas) =>
        linhas.OrderByDescending(l => l.Pontos).ThenByDescending(l => l.Variacao).ThenByDescending(l => l.OverallAntes).ToArray();

    // ── Aplicar e desfazer ─────────────────────────────────────────────────

    public async Task<EvolucaoPreviaDto> AplicarAsync(int temporada, CancellationToken ct, IReadOnlyCollection<int>? surpresasCanceladas = null)
    {
        await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var transacao = await _db.Database.BeginTransactionAsync(ct);

            if (await _db.EvolucoesDaTemporada.AnyAsync(e => e.Temporada == temporada, ct))
                throw new InvalidOperationException($"A evolução da temporada {temporada} já foi aplicada.");

            var calculos = await CalcularAsync(temporada, surpresasCanceladas, ct);
            var agora = _time.GetUtcNow().UtcDateTime;

            var mudam = calculos.Where(c => c.Linha.Pontos != 0).Select(c => c.Linha.PlayerId).ToList();
            var jogadores = await _db.Players.Include(p => p.Atributos)
                .Where(p => mudam.Contains(p.PlayerId))
                .ToDictionaryAsync(p => p.PlayerId, ct);

            var evolucoes = new Dictionary<int, EvolucaoPes>();
            foreach (var c in calculos.Where(c => c.Linha.Pontos != 0))
            {
                var jogador = jogadores[c.Linha.PlayerId];
                var antesOverall = jogador.Overall;

                if (jogador.Atributos?.PosicaoPes is not null && c.Antes is { } antes && c.Novos is { } novos)
                {
                    if (novos.SequenceEqual(antes)) continue;

                    var dto = AtributosPes.ParaDto(jogador.Atributos);
                    for (var i = 0; i < novos.Length; i++)
                        AtributosPes.Todos[i].Set(dto, novos[i]);
                    AtributosPes.Aplicar(dto, jogador.Atributos);
                    OverallPes.Recalcular(jogador);

                    var e = new EvolucaoPes
                    {
                        PlayerId = jogador.PlayerId,
                        Motivo = $"Temporada {temporada}: {EvolucaoTemporada.Sinal(c.Linha.Pontos)} em {c.Afetados} atributos",
                        CriadaEmUtc = agora,
                        OverallAntes = antesOverall,
                        OverallDepois = jogador.Overall,
                        Mudancas = EvolucaoPes.EscreverMudancas(antes, novos),
                    };
                    _db.EvolucoesPes.Add(e);
                    evolucoes[jogador.PlayerId] = e;
                }
                else
                {
                    // Sem atributos do jogo: só o overall do site muda.
                    jogador.Overall = c.Linha.OverallDepois;
                }
            }

            await _db.SaveChangesAsync(ct);

            foreach (var c in calculos)
            {
                var depois = jogadores.TryGetValue(c.Linha.PlayerId, out var j) ? j.Overall : c.Linha.OverallAntes;
                _db.VariacoesDaTemporada.Add(new VariacaoDaTemporada
                {
                    Id = Guid.NewGuid(),
                    Temporada = temporada,
                    PlayerId = c.Linha.PlayerId,
                    Idade = c.Linha.Idade,
                    SemClube = c.Desempenho.SemClube,
                    JogosDoClube = c.Desempenho.JogosDoClube,
                    Titular = c.Desempenho.Titular,
                    NotaMedia = c.Desempenho.NotaMedia,
                    Curva = c.Linha.Curva,
                    Desempenho = c.Linha.Desempenho,
                    Pontos = c.Linha.Pontos,
                    Surpresa = c.Linha.Surpresa,
                    Variacao = depois - c.Linha.OverallAntes,
                    OverallAntes = c.Linha.OverallAntes,
                    OverallDepois = depois,
                    Explicacao = c.Linha.Explicacao.Length > 200 ? c.Linha.Explicacao[..197] + "..." : c.Linha.Explicacao,
                    EvolucaoPesId = evolucoes.TryGetValue(c.Linha.PlayerId, out var e) ? e.EvolucaoPesId : null
                });
            }

            // Um aviso por time (sino e celular) com quem mudou de overall.
            var porTime = await _db.TeamRosters.AsNoTracking()
                .Select(r => new { r.TeamId, r.PlayerId })
                .ToListAsync(ct);
            foreach (var time in porTime.GroupBy(r => r.TeamId))
            {
                var doTime = time.Select(r => r.PlayerId).ToHashSet();
                var mudaram = calculos
                    .Where(c => doTime.Contains(c.Linha.PlayerId) && jogadores.TryGetValue(c.Linha.PlayerId, out var j) && j.Overall != c.Linha.OverallAntes)
                    .Select(c => (c.Linha.Nome, Antes: c.Linha.OverallAntes, Depois: jogadores[c.Linha.PlayerId].Overall))
                    .OrderByDescending(x => x.Depois - x.Antes)
                    .ToList();
                if (mudaram.Count == 0) continue;

                var texto = $"Virada de {temporada}: " + string.Join(", ", mudaram.Take(6).Select(m => $"{m.Nome} {m.Antes}→{m.Depois}"))
                            + (mudaram.Count > 6 ? $" e mais {mudaram.Count - 6}" : "") + ".";
                AvisosDoTime.Criar(_db, time.Key, AvisosDoTime.Virada, texto, "/virada", agora);
            }

            _db.EvolucoesDaTemporada.Add(new EvolucaoDaTemporada
            {
                Temporada = temporada,
                AplicadaEm = agora,
                Jogadores = calculos.Count(c => c.Linha.Pontos != 0)
            });

            await _db.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
        });

        return await GetPreviaAsync(temporada, ct);
    }

    public async Task<IReadOnlyList<int>> ListTemporadasAplicadasAsync(CancellationToken ct) =>
        await _db.EvolucoesDaTemporada.AsNoTracking().OrderByDescending(e => e.Temporada).Select(e => e.Temporada).ToListAsync(ct);

    public async Task<VariacaoJogadorDto?> GetUltimaDoJogadorAsync(int playerId, CancellationToken ct) =>
        await _db.VariacoesDaTemporada.AsNoTracking()
            .Where(v => v.PlayerId == playerId)
            .OrderByDescending(v => v.Temporada)
            .Select(v => new VariacaoJogadorDto(v.Temporada, v.Pontos, v.Surpresa, v.OverallAntes, v.OverallDepois, v.Explicacao))
            .FirstOrDefaultAsync(ct);

    public async Task<string> AjustarAsync(int playerId, int pontos, string motivo, CancellationToken ct)
    {
        if (pontos == 0 || Math.Abs(pontos) > 10)
            throw new ArgumentException("Informe de −10 a +10 pontos (diferente de zero).");
        if (string.IsNullOrWhiteSpace(motivo))
            throw new ArgumentException("Informe o motivo do ajuste.");

        var jogador = await _db.Players.Include(p => p.Atributos).FirstOrDefaultAsync(p => p.PlayerId == playerId, ct)
            ?? throw new InvalidOperationException("Jogador não encontrado.");
        var agora = _time.GetUtcNow().UtcDateTime;
        var antesOverall = jogador.Overall;
        var texto = $"Ajuste: {motivo.Trim()}";
        if (texto.Length > 60) texto = texto[..57] + "...";

        if (jogador.Atributos?.PosicaoPes is not int pos)
        {
            // Sem atributos do jogo: só o overall do site muda (pela metade, como os atributos fariam).
            jogador.Overall = Math.Clamp(jogador.Overall + pontos / 2, AtributosPes.Minimo, AtributosPes.Maximo);
            await _db.SaveChangesAsync(ct);
            return $"overall {antesOverall} → {jogador.Overall}";
        }

        var dto = AtributosPes.ParaDto(jogador.Atributos);
        var antes = OverallPes.Valores(dto);
        var afetados = EvolucaoTemporada.AtributosAfetados(agora.Year * 1000 + agora.DayOfYear, playerId, pontos, pos == 0);
        var novos = OverallPes.AplicarPontos(antes, pos, dto.EstiloDeJogo, dto.PeFracoUso, dto.PeFracoPrecisao, pontos, afetados);
        if (novos.SequenceEqual(antes))
            throw new InvalidOperationException("Os atributos já estão no limite: nada mudou.");

        for (var i = 0; i < novos.Length; i++)
            AtributosPes.Todos[i].Set(dto, novos[i]);
        AtributosPes.Aplicar(dto, jogador.Atributos);
        OverallPes.Recalcular(jogador);

        _db.EvolucoesPes.Add(new EvolucaoPes
        {
            PlayerId = playerId,
            Motivo = texto,
            CriadaEmUtc = agora,
            OverallAntes = antesOverall,
            OverallDepois = jogador.Overall,
            Mudancas = EvolucaoPes.EscreverMudancas(antes, novos),
        });
        await _db.SaveChangesAsync(ct);

        return $"overall {antesOverall} → {jogador.Overall} · {OverallPes.DescreverMudancas(antes, novos)}";
    }

    public async Task<EvolucaoPreviaDto> DesfazerAsync(int temporada, CancellationToken ct)
    {
        await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var transacao = await _db.Database.BeginTransactionAsync(ct);

            var registro = await _db.EvolucoesDaTemporada.FirstOrDefaultAsync(e => e.Temporada == temporada, ct)
                ?? throw new InvalidOperationException($"A evolução da temporada {temporada} não foi aplicada.");

            var variacoes = await _db.VariacoesDaTemporada.Where(v => v.Temporada == temporada).ToListAsync(ct);
            var evolucaoIds = variacoes.Where(v => v.EvolucaoPesId != null).Select(v => v.EvolucaoPesId!.Value).ToList();
            var evolucoes = await _db.EvolucoesPes.Where(e => evolucaoIds.Contains(e.EvolucaoPesId)).ToDictionaryAsync(e => e.EvolucaoPesId, ct);

            if (evolucoes.Values.Any(e => e.AplicadaNoJogoEmUtc != null))
                throw new InvalidOperationException(
                    "O Editor PES já gravou parte dessa evolução no jogo: desfazer agora deixaria o site e o jogo diferentes.");

            var mudaram = variacoes.Where(v => v.Pontos != 0).Select(v => v.PlayerId).ToList();
            var jogadores = await _db.Players.Include(p => p.Atributos)
                .Where(p => mudaram.Contains(p.PlayerId))
                .ToDictionaryAsync(p => p.PlayerId, ct);

            foreach (var v in variacoes.Where(v => v.Pontos != 0))
            {
                if (!jogadores.TryGetValue(v.PlayerId, out var jogador)) continue;

                if (v.EvolucaoPesId is int id && evolucoes.TryGetValue(id, out var e) && jogador.Atributos is not null)
                {
                    var dto = AtributosPes.ParaDto(jogador.Atributos);
                    var atuais = OverallPes.Valores(dto);
                    var mudancas = e.LerMudancas();
                    for (var i = 0; i < atuais.Length; i++)
                        AtributosPes.Todos[i].Set(dto, Math.Clamp(atuais[i] - mudancas[i], AtributosPes.Minimo, AtributosPes.Maximo));
                    AtributosPes.Aplicar(dto, jogador.Atributos);
                    OverallPes.Recalcular(jogador);
                    _db.EvolucoesPes.Remove(e);
                }
                else
                {
                    jogador.Overall -= v.Variacao;
                }
            }

            _db.VariacoesDaTemporada.RemoveRange(variacoes);
            _db.EvolucoesDaTemporada.Remove(registro);
            await _db.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
        });

        return await GetPreviaAsync(temporada, ct);
    }
}
