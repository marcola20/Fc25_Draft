using System.Globalization;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Extensions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Prêmios de destaque da temporada, votados pela liga. Os finalistas saem dos números da temporada (notas do PES,
/// gols, assistências, jogos sem sofrer gol, overall que subiu, campanha do clube) e o admin ajusta; o +1 over dos
/// vencedores vai pelos atributos, como a venda rápida, e o Editor PES leva para o save.
/// </summary>
public class PremiosService : IPremiosService
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Quantos finalistas o site sugere em cada categoria (o admin tira os que sobrarem).</summary>
    private static readonly IReadOnlyDictionary<CategoriaPremio, int> Sugeridos = new Dictionary<CategoriaPremio, int>
    {
        [CategoriaPremio.MVP] = 5,
        [CategoriaPremio.ROY] = 6,
        [CategoriaPremio.MIP] = 8,
        [CategoriaPremio.DPOY] = 12,
        [CategoriaPremio.GKOY] = 5,
        [CategoriaPremio.COTY] = 4,
    };

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public PremiosService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    private DateTime Agora => HorarioDeBrasilia.Agora(_time);

    // ── Leitura ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<int>> TemporadasAsync(CancellationToken ct) =>
        await _db.VotacoesPremios.AsNoTracking().OrderByDescending(v => v.Temporada).Select(v => v.Temporada).ToListAsync(ct);

    public async Task<VotacaoPremiosDto?> GetVisivelAsync(CancellationToken ct)
    {
        var temporada = await _db.VotacoesPremios.AsNoTracking()
            .Where(v => v.Situacao != SituacaoVotacao.Preparando)
            .OrderByDescending(v => v.Temporada)
            .Select(v => (int?)v.Temporada)
            .FirstOrDefaultAsync(ct);

        return temporada is int t ? await GetAsync(t, false, ct) : null;
    }

    public async Task<VotacaoPremiosDto?> GetAsync(int temporada, bool comVotos, CancellationToken ct)
    {
        var votacao = await _db.VotacoesPremios.AsNoTracking().FirstOrDefaultAsync(v => v.Temporada == temporada, ct);
        if (votacao is null) return null;

        var candidatos = await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.Temporada == temporada)
            .Select(c => new
            {
                c.CandidatoId, c.Categoria, c.PlayerId, c.TreinadorId, c.TimeId, c.Resumo, c.Vencedor,
                c.OverParaPlayerId, c.OverAplicadoEm,
                Jogador = c.Player == null ? null : c.Player.Name,
                PositionId = c.Player == null ? (short?)null : c.Player.PositionId,
                Overall = c.Player == null ? (int?)null : c.Player.Overall,
                Treinador = c.Treinador == null ? null : c.Treinador.Nome,
                TimeNome = c.Time == null ? null : c.Time.TeamName,
                OverParaNome = c.OverPara == null ? null : c.OverPara.Name,
            })
            .ToListAsync(ct);

        // O placar só aparece para todo mundo depois de publicado; o admin vê sempre.
        var mostrarVotos = comVotos || votacao.Situacao == SituacaoVotacao.Publicada;
        var votos = mostrarVotos
            ? await _db.PremiosVotos.AsNoTracking()
                .Where(v => v.Candidato.Temporada == temporada)
                .GroupBy(v => v.CandidatoId)
                .Select(g => new { g.Key, Total = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Total, ct)
            : new Dictionary<Guid, int>();

        var categorias = PremiosTemporada.Todas
            .Select(regra => new PremioCategoriaDto(regra, candidatos
                .Where(c => c.Categoria == regra.Categoria)
                .Select(c => new PremioCandidatoDto(
                    c.CandidatoId, c.Categoria, c.PlayerId, c.TreinadorId,
                    c.Jogador ?? c.Treinador ?? "?",
                    c.TimeId, c.TimeNome,
                    c.PositionId is short pos ? ((int)pos).ToPositionSigla() : null,
                    c.Overall, c.Resumo,
                    mostrarVotos ? votos.GetValueOrDefault(c.CandidatoId) : null,
                    c.Vencedor, c.OverParaPlayerId, c.OverParaNome, c.OverAplicadoEm))
                .OrderByDescending(c => c.Votos ?? 0).ThenByDescending(c => c.Vencedor).ThenBy(c => c.Nome)
                .ToList()))
            .ToList();

        var eleitores = await _db.Treinadores.AsNoTracking().CountAsync(t => t.Ativo, ct);
        var votaram = await _db.PremiosVotos.AsNoTracking()
            .Where(v => v.Candidato.Temporada == temporada)
            .Select(v => v.EleitorId).Distinct().CountAsync(ct);

        return new VotacaoPremiosDto(
            temporada, votacao.Situacao, votacao.AbertaEm, votacao.EncerradaEm, votacao.PublicadaEm,
            categorias, eleitores, votaram);
    }

    // ── Admin: montar ────────────────────────────────────────────────────────

    public async Task CriarAsync(int temporada, CancellationToken ct)
    {
        if (await _db.VotacoesPremios.AnyAsync(v => v.Temporada == temporada, ct))
            throw new InvalidOperationException($"A votação de {temporada} já existe.");

        _db.VotacoesPremios.Add(new VotacaoPremios { Temporada = temporada, Situacao = SituacaoVotacao.Preparando, CriadaEm = Agora });

        var numeros = await NumerosAsync(temporada, ct);
        foreach (var regra in PremiosTemporada.Todas)
            _db.PremiosCandidatos.AddRange(await SugerirAsync(temporada, regra.Categoria, numeros, ct));

        await _db.SaveChangesAsync(ct);
    }

    public async Task SugerirDeNovoAsync(int temporada, CategoriaPremio categoria, CancellationToken ct)
    {
        await ExigirAsync(temporada, SituacaoVotacao.Preparando, "Só dá para refazer os finalistas antes de abrir a votação.", ct);

        _db.PremiosCandidatos.RemoveRange(
            await _db.PremiosCandidatos.Where(c => c.Temporada == temporada && c.Categoria == categoria).ToListAsync(ct));
        _db.PremiosCandidatos.AddRange(await SugerirAsync(temporada, categoria, await NumerosAsync(temporada, ct), ct));

        await _db.SaveChangesAsync(ct);
    }

    public async Task AdicionarJogadorAsync(int temporada, CategoriaPremio categoria, int playerId, CancellationToken ct)
    {
        await ExigirAsync(temporada, SituacaoVotacao.Preparando, "Os finalistas só mudam antes de abrir a votação.", ct);
        if (PremiosTemporada.De(categoria).DeTreinador)
            throw new InvalidOperationException("Nessa categoria o finalista é um treinador.");

        if (await _db.PremiosCandidatos.AnyAsync(c => c.Temporada == temporada && c.Categoria == categoria && c.PlayerId == playerId, ct))
            throw new InvalidOperationException("Esse jogador já é finalista.");

        var jogador = await _db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.PlayerId == playerId, ct)
            ?? throw new InvalidOperationException("Jogador não encontrado.");

        var numeros = await NumerosAsync(temporada, ct);
        var linha = numeros.Jogadores.GetValueOrDefault(playerId);

        _db.PremiosCandidatos.Add(new PremioCandidato
        {
            CandidatoId = Guid.NewGuid(),
            Temporada = temporada,
            Categoria = categoria,
            PlayerId = playerId,
            TimeId = linha?.TimeId ?? jogador.CurrentTeamId,
            Resumo = linha is null ? null : Resumo(categoria, linha, numeros),
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task AdicionarTreinadorAsync(int temporada, Guid treinadorId, CancellationToken ct)
    {
        await ExigirAsync(temporada, SituacaoVotacao.Preparando, "Os finalistas só mudam antes de abrir a votação.", ct);

        if (await _db.PremiosCandidatos.AnyAsync(c => c.Temporada == temporada && c.TreinadorId == treinadorId, ct))
            throw new InvalidOperationException("Esse treinador já é finalista.");

        var clube = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.TreinadorId == treinadorId && p.Ate == null)
            .Select(p => (Guid?)p.TimeId)
            .FirstOrDefaultAsync(ct);

        _db.PremiosCandidatos.Add(new PremioCandidato
        {
            CandidatoId = Guid.NewGuid(),
            Temporada = temporada,
            Categoria = CategoriaPremio.COTY,
            TreinadorId = treinadorId,
            TimeId = clube,
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task RemoverCandidatoAsync(Guid candidatoId, CancellationToken ct)
    {
        var candidato = await _db.PremiosCandidatos.FirstOrDefaultAsync(c => c.CandidatoId == candidatoId, ct)
            ?? throw new InvalidOperationException("Finalista não encontrado.");
        await ExigirAsync(candidato.Temporada, SituacaoVotacao.Preparando, "Os finalistas só mudam antes de abrir a votação.", ct);

        _db.PremiosCandidatos.Remove(candidato);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PremioJogadorOpcaoDto>> BuscarJogadoresAsync(string termo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(termo) || termo.Trim().Length < 2) return Array.Empty<PremioJogadorOpcaoDto>();
        var padrao = $"%{termo.Trim()}%";

        var jogadores = await _db.Players.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.Name, padrao))
            .OrderByDescending(p => p.Overall)
            .Take(15)
            .Select(p => new { p.PlayerId, p.Name, p.PositionId, p.Overall, Time = p.CurrentTeam == null ? null : p.CurrentTeam.TeamName })
            .ToListAsync(ct);

        return jogadores.Select(j => new PremioJogadorOpcaoDto(j.PlayerId, j.Name, ((int)j.PositionId).ToPositionSigla(), j.Overall, j.Time)).ToList();
    }

    public async Task<IReadOnlyList<PremioTreinadorOpcaoDto>> TreinadoresAsync(CancellationToken ct)
    {
        var clubes = await ClubesAtuaisAsync(ct);

        return (await _db.Treinadores.AsNoTracking()
                .Where(t => t.Ativo)
                .OrderBy(t => t.Nome)
                .Select(t => new { t.TreinadorId, t.Nome })
                .ToListAsync(ct))
            .Select(t => new PremioTreinadorOpcaoDto(t.TreinadorId, t.Nome, clubes.GetValueOrDefault(t.TreinadorId).Nome))
            .ToList();
    }

    // ── Admin: andamento ─────────────────────────────────────────────────────

    public async Task AbrirAsync(int temporada, CancellationToken ct)
    {
        var votacao = await ExigirAsync(temporada, SituacaoVotacao.Preparando, "A votação já foi aberta.", ct);

        var comFinalista = (await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.Temporada == temporada)
            .Select(c => c.Categoria).Distinct().ToListAsync(ct)).ToHashSet();
        var vazias = PremiosTemporada.Todas.Where(r => !comFinalista.Contains(r.Categoria)).Select(r => r.Sigla).ToList();
        if (vazias.Count > 0)
            throw new InvalidOperationException($"Sem finalistas em: {string.Join(", ", vazias)}.");

        votacao.Situacao = SituacaoVotacao.Aberta;
        votacao.AbertaEm = Agora;
        await _db.SaveChangesAsync(ct);
    }

    public async Task EncerrarAsync(int temporada, CancellationToken ct)
    {
        var votacao = await ExigirAsync(temporada, SituacaoVotacao.Aberta, "A votação não está aberta.", ct);
        votacao.Situacao = SituacaoVotacao.Encerrada;
        votacao.EncerradaEm = Agora;

        // Sugestão de vencedores: os mais votados. Empate na linha de corte fica para o admin decidir.
        var candidatos = await _db.PremiosCandidatos.Where(c => c.Temporada == temporada).ToListAsync(ct);
        var votos = await _db.PremiosVotos.AsNoTracking()
            .Where(v => v.Candidato.Temporada == temporada)
            .GroupBy(v => v.CandidatoId)
            .Select(g => new { g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);

        foreach (var regra in PremiosTemporada.Todas)
        {
            var daCategoria = candidatos.Where(c => c.Categoria == regra.Categoria).ToList();
            foreach (var c in daCategoria) c.Vencedor = false;

            var comVoto = daCategoria.Where(c => votos.GetValueOrDefault(c.CandidatoId) > 0)
                .OrderByDescending(c => votos.GetValueOrDefault(c.CandidatoId)).ToList();
            if (comVoto.Count == 0) continue;

            var corte = votos.GetValueOrDefault(comVoto[Math.Min(regra.Vencedores, comVoto.Count) - 1].CandidatoId);
            var acima = comVoto.Where(c => votos.GetValueOrDefault(c.CandidatoId) > corte).ToList();
            var noCorte = comVoto.Where(c => votos.GetValueOrDefault(c.CandidatoId) == corte).ToList();

            foreach (var c in acima) c.Vencedor = true;
            if (acima.Count + noCorte.Count <= regra.Vencedores)
                foreach (var c in noCorte) c.Vencedor = true;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task ReabrirAsync(int temporada, CancellationToken ct)
    {
        var votacao = await ExigirAsync(temporada, SituacaoVotacao.Encerrada, "Só dá para reabrir uma votação encerrada (e ainda não publicada).", ct);
        votacao.Situacao = SituacaoVotacao.Aberta;
        votacao.EncerradaEm = null;
        await _db.SaveChangesAsync(ct);
    }

    public async Task VoltarParaMontagemAsync(int temporada, CancellationToken ct)
    {
        var votacao = await ExigirAsync(temporada, SituacaoVotacao.Aberta, "A votação não está aberta.", ct);
        if (await _db.PremiosVotos.AnyAsync(v => v.Candidato.Temporada == temporada, ct))
            throw new InvalidOperationException("Já tem voto: não dá para voltar a mexer nos finalistas.");

        votacao.Situacao = SituacaoVotacao.Preparando;
        votacao.AbertaEm = null;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PremioEleitorDto>> EleitoresAsync(int temporada, CancellationToken ct)
    {
        var votaram = (await _db.PremiosVotos.AsNoTracking()
            .Where(v => v.Candidato.Temporada == temporada)
            .Select(v => v.EleitorId).Distinct().ToListAsync(ct)).ToHashSet();
        var clubes = await ClubesAtuaisAsync(ct);

        return (await _db.Treinadores.AsNoTracking()
                .Where(t => t.Ativo)
                .Select(t => new { t.TreinadorId, t.Nome })
                .ToListAsync(ct))
            .Select(t => new PremioEleitorDto(t.TreinadorId, t.Nome, clubes.GetValueOrDefault(t.TreinadorId).Nome, votaram.Contains(t.TreinadorId)))
            .OrderBy(e => e.Votou).ThenBy(e => e.Nome)
            .ToList();
    }

    public async Task<IReadOnlyList<PremioVotosDoEleitorDto>> CedulasAsync(int temporada, CancellationToken ct)
    {
        var votos = await _db.PremiosVotos.AsNoTracking()
            .Where(v => v.Candidato.Temporada == temporada)
            .Select(v => new { v.EleitorId, v.Eleitor.Nome, v.CandidatoId })
            .ToListAsync(ct);

        return votos
            .GroupBy(v => new { v.EleitorId, v.Nome })
            .Select(g => new PremioVotosDoEleitorDto(g.Key.EleitorId, g.Key.Nome, g.Select(v => v.CandidatoId).ToList()))
            .OrderBy(c => c.Nome)
            .ToList();
    }

    public async Task MarcarVencedorAsync(Guid candidatoId, bool vencedor, CancellationToken ct)
    {
        var candidato = await _db.PremiosCandidatos.FirstOrDefaultAsync(c => c.CandidatoId == candidatoId, ct)
            ?? throw new InvalidOperationException("Finalista não encontrado.");
        await ExigirAsync(candidato.Temporada, SituacaoVotacao.Encerrada, "Os vencedores se confirmam com a votação encerrada, antes de publicar.", ct);

        candidato.Vencedor = vencedor;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<string> PublicarAsync(int temporada, CancellationToken ct)
    {
        var votacao = await ExigirAsync(temporada, SituacaoVotacao.Encerrada, "Encerre a votação antes de publicar.", ct);

        var comVencedor = (await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.Temporada == temporada && c.Vencedor)
            .Select(c => c.Categoria).Distinct().ToListAsync(ct)).ToHashSet();
        var semVencedor = PremiosTemporada.Todas.Where(r => !comVencedor.Contains(r.Categoria)).Select(r => r.Sigla).ToList();
        if (semVencedor.Count > 0)
            throw new InvalidOperationException($"Falta marcar o vencedor de: {string.Join(", ", semVencedor)}.");

        votacao.Situacao = SituacaoVotacao.Publicada;
        votacao.PublicadaEm = Agora;
        await _db.SaveChangesAsync(ct);

        return await DarOversDaTemporadaAsync(temporada, ct);
    }

    /// <summary>
    /// O +1 over de cada vencedor, na ordem dos prêmios (MVP primeiro). Quem já levou over por outro prêmio da
    /// temporada fica pendente: o admin escolhe o companheiro que recebe no lugar.
    /// </summary>
    private async Task<string> DarOversDaTemporadaAsync(int temporada, CancellationToken ct)
    {
        var vencedores = await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.Temporada == temporada && c.Vencedor)
            .Select(c => new { c.CandidatoId, c.Categoria, c.PlayerId, c.OverParaPlayerId, c.OverAplicadoEm, Nome = c.Player != null ? c.Player.Name : null })
            .ToListAsync(ct);

        var jaLevaram = vencedores.Where(c => c.OverAplicadoEm is not null && c.OverParaPlayerId is not null)
            .Select(c => c.OverParaPlayerId!.Value).ToHashSet();

        var dados = new List<string>();
        var pendentes = new List<string>();
        var ordem = PremiosTemporada.Todas.Select(r => r.Categoria).ToList();

        foreach (var c in vencedores.Where(c => PremiosTemporada.De(c.Categoria).DaOver && c.PlayerId is not null && c.OverAplicadoEm is null)
                     .OrderBy(c => ordem.IndexOf(c.Categoria)).ThenBy(c => c.Nome))
        {
            var sigla = PremiosTemporada.De(c.Categoria).Sigla;
            if (jaLevaram.Contains(c.PlayerId!.Value))
            {
                pendentes.Add($"{c.Nome} ({sigla}, já levou over por outro prêmio — repasse a um companheiro)");
                continue;
            }

            try
            {
                await AplicarOverAsync(c.CandidatoId, null, ct);
                jaLevaram.Add(c.PlayerId.Value);
                dados.Add($"{c.Nome} ({sigla})");
            }
            catch (InvalidOperationException ex)
            {
                pendentes.Add($"{c.Nome} ({sigla}: {ex.Message})");
            }
        }

        var resumo = "Resultado publicado no Plantão.";
        if (dados.Count > 0) resumo += $" +1 over dado em: {string.Join(", ", dados)} — abra o Editor PES para levar ao save.";
        if (pendentes.Count > 0) resumo += $" Falta dar à mão: {string.Join("; ", pendentes)}.";
        return resumo;
    }

    public async Task<string> AplicarOverAsync(Guid candidatoId, int? paraPlayerId, CancellationToken ct)
    {
        var candidato = await _db.PremiosCandidatos.Include(c => c.Votacao)
            .FirstOrDefaultAsync(c => c.CandidatoId == candidatoId, ct)
            ?? throw new InvalidOperationException("Finalista não encontrado.");

        var regra = PremiosTemporada.De(candidato.Categoria);
        if (!regra.DaOver) throw new InvalidOperationException($"O {regra.Sigla} é prêmio de honra, sem over.");
        if (candidato.Votacao.Situacao != SituacaoVotacao.Publicada) throw new InvalidOperationException("Publique os vencedores antes de dar o over.");
        if (!candidato.Vencedor) throw new InvalidOperationException("Só o vencedor ganha o over.");
        if (candidato.OverAplicadoEm is not null) throw new InvalidOperationException("O over desse prêmio já foi dado.");

        var alvoId = paraPlayerId ?? candidato.PlayerId ?? throw new InvalidOperationException("Prêmio sem jogador.");
        var jogador = await _db.Players.Include(p => p.Atributos).FirstOrDefaultAsync(p => p.PlayerId == alvoId, ct)
            ?? throw new InvalidOperationException("Jogador não encontrado.");

        if (alvoId != candidato.PlayerId && jogador.Overall > PremiosEstatistica.OverallMaximoDoRepasse)
            throw new InvalidOperationException($"{jogador.Name} tem overall {jogador.Overall}: o over repassado só vai para quem tem até {PremiosEstatistica.OverallMaximoDoRepasse}.");

        var titulo = PremiosTemporada.Titulo(candidato.Categoria, candidato.Temporada);
        var motivo = alvoId == candidato.PlayerId ? $"Prêmio {titulo}" : $"Prêmio {titulo} (repasse)";

        // O "não dá" vem antes de qualquer mudança; só depois marca o candidato (senão a marca ia junto no próximo salvar).
        var (registro, resumo) = OverDePremio.Dar(_db, jogador, motivo, _time.GetUtcNow().UtcDateTime);
        candidato.OverParaPlayerId = alvoId;
        candidato.OverAplicadoEm = Agora;
        await _db.SaveChangesAsync(ct);

        if (registro is null) return resumo;

        candidato.EvolucaoPesId = registro.EvolucaoPesId;
        await _db.SaveChangesAsync(ct);
        return resumo + ". Abra o Editor PES para levar ao save.";
    }

    public async Task<string> DesfazerOverAsync(Guid candidatoId, CancellationToken ct)
    {
        var candidato = await _db.PremiosCandidatos.FirstOrDefaultAsync(c => c.CandidatoId == candidatoId, ct)
            ?? throw new InvalidOperationException("Finalista não encontrado.");
        if (candidato.OverAplicadoEm is null || candidato.OverParaPlayerId is not int playerId)
            throw new InvalidOperationException("O over desse prêmio não foi dado.");

        var jogador = await _db.Players.Include(p => p.Atributos).FirstAsync(p => p.PlayerId == playerId, ct);

        var evolucao = candidato.EvolucaoPesId is int evolucaoId
            ? await _db.EvolucoesPes.FirstAsync(e => e.EvolucaoPesId == evolucaoId, ct)
            : null;
        OverDePremio.Desfazer(_db, jogador, evolucao);

        candidato.OverParaPlayerId = null;
        candidato.OverAplicadoEm = null;
        candidato.EvolucaoPesId = null;
        await _db.SaveChangesAsync(ct);

        return $"{jogador.Name}: over desfeito, overall {jogador.Overall}.";
    }

    public async Task<IReadOnlyList<PremioJogadorOpcaoDto>> CompanheirosAsync(Guid candidatoId, CancellationToken ct)
    {
        var candidato = await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.CandidatoId == candidatoId)
            .Select(c => new { c.PlayerId, Clube = c.Player == null ? c.TimeId : c.Player.CurrentTeamId ?? c.TimeId })
            .FirstOrDefaultAsync(ct);
        if (candidato?.Clube is not Guid clube) return Array.Empty<PremioJogadorOpcaoDto>();

        var jogadores = await _db.Players.AsNoTracking()
            .Where(p => p.CurrentTeamId == clube && p.PlayerId != candidato.PlayerId && p.AposentadoNaTemporada == null
                        && p.Overall <= PremiosEstatistica.OverallMaximoDoRepasse)
            .OrderByDescending(p => p.Overall)
            .Select(p => new { p.PlayerId, p.Name, p.PositionId, p.Overall, Time = p.CurrentTeam!.TeamName })
            .ToListAsync(ct);

        return jogadores.Select(j => new PremioJogadorOpcaoDto(j.PlayerId, j.Name, ((int)j.PositionId).ToPositionSigla(), j.Overall, j.Time)).ToList();
    }

    // ── Pessoal ──────────────────────────────────────────────────────────────

    public async Task<PremioCedulaDto> CedulaAsync(int temporada, Guid eleitorId, CancellationToken ct)
    {
        var votos = await _db.PremiosVotos.AsNoTracking()
            .Where(v => v.EleitorId == eleitorId && v.Candidato.Temporada == temporada)
            .Select(v => v.CandidatoId)
            .ToListAsync(ct);

        return new PremioCedulaDto(eleitorId, await ClubeDoEleitorAsync(eleitorId, ct), votos);
    }

    public async Task VotarAsync(int temporada, Guid eleitorId, IReadOnlyCollection<Guid> candidatos, CancellationToken ct)
    {
        await ExigirAsync(temporada, SituacaoVotacao.Aberta, "A votação não está aberta.", ct);

        var eleitor = await _db.Treinadores.AsNoTracking().FirstOrDefaultAsync(t => t.TreinadorId == eleitorId, ct)
            ?? throw new InvalidOperationException("Treinador não encontrado.");
        if (!eleitor.Ativo) throw new InvalidOperationException("Quem não está mais na liga não vota.");

        var marcados = candidatos.Distinct().ToList();
        var escolhidos = await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => marcados.Contains(c.CandidatoId))
            .Select(c => new { c.CandidatoId, c.Temporada, c.Categoria, c.TimeId, c.TreinadorId })
            .ToListAsync(ct);

        if (escolhidos.Count != marcados.Count || escolhidos.Any(c => c.Temporada != temporada))
            throw new InvalidOperationException("Tem voto em quem não é finalista dessa temporada.");

        foreach (var grupo in escolhidos.GroupBy(c => c.Categoria))
        {
            var regra = PremiosTemporada.De(grupo.Key);
            if (grupo.Count() > regra.Votos)
                throw new InvalidOperationException($"{regra.Sigla}: são no máximo {regra.Votos} votos.");
        }

        var clube = await ClubeDoEleitorAsync(eleitorId, ct);
        if (escolhidos.Any(c => c.TreinadorId == eleitorId || (clube is not null && c.TimeId == clube)))
            throw new InvalidOperationException("Não vale votar no próprio clube.");

        _db.PremiosVotos.RemoveRange(await _db.PremiosVotos
            .Where(v => v.EleitorId == eleitorId && v.Candidato.Temporada == temporada)
            .ToListAsync(ct));

        var agora = Agora;
        _db.PremiosVotos.AddRange(marcados.Select(id => new PremioVoto
        {
            VotoId = Guid.NewGuid(),
            CandidatoId = id,
            EleitorId = eleitorId,
            VotadoEm = agora,
        }));

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PremioConquistadoDto>> DoJogadorAsync(int playerId, CancellationToken ct) =>
        (await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.PlayerId == playerId && c.Vencedor && c.Votacao.Situacao == SituacaoVotacao.Publicada)
            .OrderByDescending(c => c.Temporada).ThenBy(c => c.Categoria)
            .Select(c => new { c.Temporada, c.Categoria, Time = c.Time == null ? null : c.Time.TeamName })
            .ToListAsync(ct))
        .Select(c => new PremioConquistadoDto(c.Temporada, c.Categoria, c.Time))
        .ToList();

    public async Task<IReadOnlyList<PremioConquistadoDto>> DoTreinadorAsync(Guid treinadorId, CancellationToken ct) =>
        (await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => c.TreinadorId == treinadorId && c.Vencedor && c.Votacao.Situacao == SituacaoVotacao.Publicada)
            .OrderByDescending(c => c.Temporada)
            .Select(c => new { c.Temporada, c.Categoria, Time = c.Time == null ? null : c.Time.TeamName })
            .ToListAsync(ct))
        .Select(c => new PremioConquistadoDto(c.Temporada, c.Categoria, c.Time))
        .ToList();

    public async Task<IReadOnlyList<PlantaoNoticiaDto>> GetNoticiasAsync(CancellationToken ct)
    {
        var votacoes = await _db.VotacoesPremios.AsNoTracking()
            .Where(v => v.Situacao != SituacaoVotacao.Preparando)
            .ToListAsync(ct);
        if (votacoes.Count == 0) return Array.Empty<PlantaoNoticiaDto>();

        var noticias = new List<PlantaoNoticiaDto>();
        foreach (var v in votacoes.Where(v => v.AbertaEm is not null))
            noticias.Add(new PlantaoNoticiaDto(v.AbertaEm!.Value, PlantaoCategoria.Carreira, "🗳️",
                $"Aberta a votação dos prêmios de {v.Temporada}",
                "MVP, ROY, MIP, DPOY, GKOY e COTY: os treinadores escolhem os destaques da temporada",
                $"/premios?temporada={v.Temporada}", null));

        var publicadas = votacoes.Where(v => v.Situacao == SituacaoVotacao.Publicada && v.PublicadaEm is not null)
            .ToDictionary(v => v.Temporada, v => v.PublicadaEm!.Value);
        if (publicadas.Count == 0) return noticias;

        var temporadas = publicadas.Keys.ToList();
        var vencedores = await _db.PremiosCandidatos.AsNoTracking()
            .Where(c => temporadas.Contains(c.Temporada) && c.Vencedor)
            .Select(c => new
            {
                c.Temporada, c.Categoria, c.PlayerId,
                Nome = c.Player != null ? c.Player.Name : c.Treinador!.Nome,
                Time = c.Time == null ? null : c.Time.TeamName,
            })
            .ToListAsync(ct);

        foreach (var c in vencedores)
        {
            var regra = PremiosTemporada.De(c.Categoria);
            var varios = regra.Vencedores > 1;
            noticias.Add(new PlantaoNoticiaDto(publicadas[c.Temporada], PlantaoCategoria.Carreira, regra.Emoji,
                varios ? $"{c.Nome} está entre os {regra.Sigla} de {c.Temporada}" : $"{c.Nome} é o {regra.Sigla} de {c.Temporada}",
                $"{regra.Nome}, eleito pelos treinadores{(c.Time is null ? "" : $" · {c.Time}")}",
                c.PlayerId is int id ? $"/players/details/{id}" : $"/premios?temporada={c.Temporada}",
                c.Time, c.PlayerId));
        }

        return noticias.OrderByDescending(n => n.Data).ToArray();
    }

    // ── Bastidores ───────────────────────────────────────────────────────────

    private async Task<VotacaoPremios> ExigirAsync(int temporada, SituacaoVotacao situacao, string erro, CancellationToken ct)
    {
        var votacao = await _db.VotacoesPremios.FirstOrDefaultAsync(v => v.Temporada == temporada, ct)
            ?? throw new InvalidOperationException($"Não há votação de {temporada}.");
        if (votacao.Situacao != situacao) throw new InvalidOperationException(erro);
        return votacao;
    }

    private async Task<Guid?> ClubeDoEleitorAsync(Guid treinadorId, CancellationToken ct) =>
        await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.TreinadorId == treinadorId && p.Ate == null)
            .Select(p => (Guid?)p.TimeId)
            .FirstOrDefaultAsync(ct);

    private async Task<Dictionary<Guid, (Guid TimeId, string Nome)>> ClubesAtuaisAsync(CancellationToken ct) =>
        (await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Ate == null)
            .Select(p => new { p.TreinadorId, p.TimeId, p.Time.TeamName })
            .ToListAsync(ct))
        .GroupBy(p => p.TreinadorId)
        .ToDictionary(g => g.Key, g => (g.First().TimeId, g.First().TeamName));

    /// <summary>
    /// A temporada de um jogador: jogos com nota oficial, média, gols, assistências, jogos sem sofrer gol e os
    /// registros do jogo somados (só nos jogos com o registro individual do PES).
    /// </summary>
    private sealed record Linha(
        int PlayerId, string Nome, short PositionId, int Overall, Guid? TimeId,
        int Jogos, decimal Media, int MelhorEmCampo, int Gols, int Assistencias, int SemSofrer,
        Registros Registros)
    {
        public TemporadaDoJogador Temporada => new(
            (PositionType)PositionId, Jogos, Media, Gols, Assistencias, SemSofrer,
            Registros.Jogos, Registros.DesarmesCertos, Registros.Interceptacoes, Registros.Afastamentos,
            Registros.PassesCertos, Registros.ChutesAGol, Registros.Defesas, Registros.JogosNoGol);

        /// <summary>Pontuação da sugestão: média + contribuição da posição (<see cref="PontuacaoDosPremios"/>).</summary>
        public decimal Pontos => PontuacaoDosPremios.Pontos(Temporada);
    }

    /// <summary>Registros do jogo somados na temporada (jogos com o registro individual do PES).</summary>
    private sealed record Registros(
        int Jogos, int DesarmesCertos, int Interceptacoes, int Afastamentos, int PassesCertos, int ChutesAGol,
        int Defesas, int JogosNoGol)
    {
        public static readonly Registros Nenhum = new(0, 0, 0, 0, 0, 0, 0, 0);
    }

    /// <summary>
    /// <see cref="TemNotas"/>: a temporada tem as notas do PES (desde 2010). Sem elas só há gols e assistências, e a
    /// defesa sai dos clubes que menos sofreram gol (<see cref="Defesas"/>: gols sofridos e jogos de cada clube).
    /// </summary>
    private sealed record Numeros(
        int Temporada,
        IReadOnlyDictionary<int, Linha> Jogadores,
        IReadOnlyDictionary<int, Base> Anterior,
        HashSet<int> Estreantes,
        int MinimoDeJogos,
        bool TemNotas,
        IReadOnlyDictionary<Guid, (int Sofridos, int Jogos)> Defesas,
        // As notas são as da liga (a temporada tem registro individual); senão, as do PES.
        bool NotasDaLiga = false);

    /// <summary>
    /// A temporada anterior de um jogador, base do MIP. <see cref="Jogos"/> soma os com nota e os anotados à mão
    /// (competições sem contador); média e jogos sem sofrer gol só existem nos jogos com nota.
    /// </summary>
    private sealed record Base(int Jogos, int JogosComNota, decimal Media, int GolsEAssistencias, int SemSofrer, bool NotasDaLiga);

    /// <summary>Quanto o jogador melhorou da temporada anterior para esta.</summary>
    private sealed record Evolucao(decimal Pontos, decimal? NotaAntes, decimal? NotaAgora, decimal? TaxaAntes, decimal? TaxaAgora, bool Defensor);

    /// <summary>Base mínima de jogos na temporada anterior para entrar no MIP.</summary>
    private const int JogosMinimosDaBase = 3;

    /// <summary>Os números da temporada: Liga e Copa (a Supercopa com o ano dela abre a temporada seguinte).</summary>
    private async Task<Numeros> NumerosAsync(int temporada, CancellationToken ct, bool comAnterior = true)
    {
        // Liga de base fica fora (só vitrine do draft).
        var partidas = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Rodada.Liga.Temporada == temporada && p.Rodada.Liga.Tipo != TipoCompetition.Supercopa
                        && (p.Status == PartidaStatus.Encerrada || p.EncerradaEm != null) && !p.IsWO)
            .Select(p => new { p.PartidaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, Quando = p.EncerradaEm ?? p.Rodada.DataHora })
            .ToListAsync(ct);
        var ids = partidas.Select(p => p.PartidaId).ToList();

        // Gols sofridos por (partida, time), para os jogos sem sofrer gol.
        var sofreu = partidas
            .SelectMany(p => new[] { (p.PartidaId, Time: p.TimeCasaId, Gols: p.GolsFora), (p.PartidaId, Time: p.TimeForaId, Gols: p.GolsCasa) })
            .ToDictionary(x => (x.PartidaId, x.Time), x => x.Gols);

        var todasAsNotas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => ids.Contains(n.PartidaId))
            .Select(n => new { n.PartidaId, n.JogadorId, n.TimeId, n.Nota, n.MelhorEmCampo, n.DaLiga })
            .ToListAsync(ct);
        // A nota oficial é a da liga: com ela na temporada, a do PES (jogos sem registro) não entra na média.
        var notasDaLiga = todasAsNotas.Any(n => n.DaLiga);
        var notas = notasDaLiga ? todasAsNotas.Where(n => n.DaLiga).ToList() : todasAsNotas;

        var registros = (await _db.LigaEstatisticasJogadores.AsNoTracking()
                .Where(x => x.JogadorId != null && ids.Contains(x.PartidaId))
                .Select(x => new
                {
                    JogadorId = x.JogadorId!.Value, x.Posicao, x.Grupo, x.DesarmesCertos, x.Interceptacoes,
                    x.Afastamentos, x.PassesCertos, x.ChutesAGol, x.Defesas
                })
                .ToListAsync(ct))
            .GroupBy(x => x.JogadorId)
            .ToDictionary(g => g.Key, g =>
            {
                var noGol = g.Where(x => NotaDaLiga.GrupoDe(x.Grupo, x.Posicao) == NotaDaLiga.Goleiro).ToList();
                return new Registros(
                    g.Count(), g.Sum(x => x.DesarmesCertos ?? 0), g.Sum(x => x.Interceptacoes ?? 0),
                    g.Sum(x => x.Afastamentos ?? 0), g.Sum(x => x.PassesCertos ?? 0), g.Sum(x => x.ChutesAGol ?? 0),
                    noGol.Sum(x => x.Defesas ?? 0), noGol.Count);
            });

        var gols = await _db.LigaEventos.AsNoTracking()
            .Where(e => ids.Contains(e.PartidaId) && e.Tipo == TipoEvento.Gol)
            .Select(e => new { e.JogadorId, e.AssistenteId, e.TimeId })
            .ToListAsync(ct);
        var golsPorJogador = gols.GroupBy(g => g.JogadorId).ToDictionary(g => g.Key, g => g.Count());
        var assistPorJogador = gols.Where(g => g.AssistenteId != null).GroupBy(g => g.AssistenteId!.Value).ToDictionary(g => g.Key, g => g.Count());

        // Sem nota (temporadas antigas), quem fez gol ou deu assistência entra pelos números de gol.
        var clubePorGol = gols.Select(g => (Id: g.JogadorId, g.TimeId))
            .Concat(gols.Where(g => g.AssistenteId != null).Select(g => (Id: g.AssistenteId!.Value, g.TimeId)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => x.TimeId).OrderByDescending(t => t.Count()).First().Key);
        var envolvidos = notas.Select(n => n.JogadorId).Concat(clubePorGol.Keys).Distinct().ToList();
        var jogadores = await _db.Players.AsNoTracking()
            .Where(p => envolvidos.Contains(p.PlayerId))
            .Select(p => new { p.PlayerId, p.Name, p.PositionId, p.Overall, p.CurrentTeamId })
            .ToDictionaryAsync(p => p.PlayerId, ct);

        var notasPorJogador = notas.GroupBy(n => n.JogadorId).ToDictionary(g => g.Key, g => g.ToList());
        var linhas = envolvidos
            .Where(jogadores.ContainsKey)
            .Select(id =>
            {
                var j = jogadores[id];
                var dele = notasPorJogador.GetValueOrDefault(id) ?? [];
                Guid? clube = dele.Count > 0
                    ? dele.GroupBy(n => n.TimeId).OrderByDescending(t => t.Count()).First().Key
                    : clubePorGol.TryGetValue(id, out var doGol) ? doGol : j.CurrentTeamId;
                return new Linha(
                    id, j.Name, j.PositionId, j.Overall, clube,
                    dele.Count, dele.Count == 0 ? 0 : Math.Round(dele.Average(n => n.Nota), 2), dele.Count(n => n.MelhorEmCampo),
                    golsPorJogador.GetValueOrDefault(id), assistPorJogador.GetValueOrDefault(id),
                    dele.Count(n => sofreu.GetValueOrDefault((n.PartidaId, n.TimeId), 1) == 0),
                    registros.GetValueOrDefault(id) ?? Registros.Nenhum);
            })
            .ToDictionary(l => l.PlayerId);

        // Estreantes: nenhuma nota nem escalação em temporada anterior (a liga de base não conta).
        var jaJogaram = (await _db.LigaNotasJogadores.AsNoTracking().SemBase()
                .Where(n => n.Partida.Rodada.Liga.Temporada < temporada)
                .Select(n => n.JogadorId)
                .Union(_db.LigaEscalacoes.AsNoTracking().SemBase()
                    .Where(e => e.Partida.Rodada.Liga.Temporada < temporada)
                    .Select(e => e.JogadorId))
                .Union(_db.LigaEventos.AsNoTracking().SemBase()
                    .Where(e => e.Partida.Rodada.Liga.Temporada < temporada && e.Tipo == TipoEvento.Gol)
                    .Select(e => e.JogadorId))
                .Union(_db.LigaEventos.AsNoTracking().SemBase()
                    .Where(e => e.Partida.Rodada.Liga.Temporada < temporada && e.Tipo == TipoEvento.Gol && e.AssistenteId != null)
                    .Select(e => e.AssistenteId!.Value))
                .Union(_db.JogosAnotados.AsNoTracking()
                    .Where(j => j.Liga.Temporada < temporada && j.Liga.Divisao != Divisao.Base && j.Jogos > 0)
                    .Select(j => j.JogadorId))
                .ToListAsync(ct))
            .ToHashSet();
        var estreantes = linhas.Keys.Where(id => !jaJogaram.Contains(id)).ToHashSet();

        // Base do MIP: a temporada anterior de cada um (com os jogos anotados à mão onde não havia contador).
        var anterior = new Dictionary<int, Base>();
        if (comAnterior)
        {
            var antes = await NumerosAsync(temporada - 1, ct, comAnterior: false);
            var anotados = (await _db.JogosAnotados.AsNoTracking()
                    .Where(j => j.Liga.Temporada == temporada - 1 && j.Liga.Tipo != TipoCompetition.Supercopa && j.Jogos > 0)
                    .Select(j => new { j.JogadorId, j.Jogos })
                    .ToListAsync(ct))
                .GroupBy(j => j.JogadorId)
                .ToDictionary(g => g.Key, g => g.Sum(j => j.Jogos));

            foreach (var id in antes.Jogadores.Keys.Union(anotados.Keys))
            {
                var l = antes.Jogadores.GetValueOrDefault(id);
                anterior[id] = new Base(
                    (l?.Jogos ?? 0) + anotados.GetValueOrDefault(id), l?.Jogos ?? 0, l?.Media ?? 0,
                    (l?.Gols ?? 0) + (l?.Assistencias ?? 0), l?.SemSofrer ?? 0, antes.NotasDaLiga);
            }
        }

        var defesas = sofreu
            .GroupBy(x => x.Key.Time)
            .ToDictionary(g => g.Key, g => (Sofridos: g.Sum(x => x.Value), Jogos: g.Count()));

        var temNotas = notas.Count > 0;
        var maisJogos = linhas.Count == 0 ? 0 : linhas.Values.Max(l => l.Jogos);
        return new Numeros(temporada, linhas, anterior, estreantes, temNotas ? Math.Max(3, (int)Math.Ceiling(maisJogos * 0.4)) : 0, temNotas, defesas,
            notasDaLiga);
    }

    private async Task<IReadOnlyList<PremioCandidato>> SugerirAsync(int temporada, CategoriaPremio categoria, Numeros n, CancellationToken ct)
    {
        var quantos = Sugeridos[categoria];
        if (categoria == CategoriaPremio.COTY)
            return await SugerirTreinadoresAsync(temporada, quantos, ct);
        if (!n.TemNotas)
            return await SugerirSemNotasAsync(temporada, categoria, quantos, n, ct);

        var comJogos = n.Jogadores.Values.Where(l => l.Jogos >= n.MinimoDeJogos).ToList();

        IEnumerable<Linha> escolhidos = categoria switch
        {
            // Nota + o que a posição de cada um soma (PontuacaoDosPremios); e os que mais participaram de gol.
            CategoriaPremio.MVP => comJogos.OrderByDescending(l => l.Pontos).Take(3)
                .Concat(comJogos.OrderByDescending(l => l.Gols + l.Assistencias).ThenByDescending(l => l.Pontos).Take(3))
                .DistinctBy(l => l.PlayerId).Take(quantos),
            CategoriaPremio.ROY => n.Jogadores.Values
                .Where(l => n.Estreantes.Contains(l.PlayerId) && l.Overall <= PremiosTemporada.OverallMaximoRoy && l.Jogos >= n.MinimoDeJogos / 2)
                .OrderByDescending(l => l.Pontos).Take(quantos),
            CategoriaPremio.MIP => SugerirMip(comJogos, n).Take(quantos),
            // Defensor: nota + desarmes, interceptações, afastamentos e jogos sem sofrer gol (gol e assistência contam menos).
            CategoriaPremio.DPOY => comJogos
                .Where(l => (PositionType)l.PositionId is PositionType.Zagueiro or PositionType.LateralEsquerdo or PositionType.LateralDireito)
                .OrderByDescending(l => l.Pontos).ThenByDescending(l => l.SemSofrer).Take(quantos),
            // Goleiro: nota + defesas e jogos sem sofrer gol.
            CategoriaPremio.GKOY => comJogos
                .Where(l => (PositionType)l.PositionId == PositionType.Goleiro)
                .OrderByDescending(l => l.Pontos).ThenByDescending(l => l.SemSofrer).Take(quantos),
            _ => Enumerable.Empty<Linha>()
        };

        return escolhidos.Select(l => new PremioCandidato
        {
            CandidatoId = Guid.NewGuid(),
            Temporada = temporada,
            Categoria = categoria,
            PlayerId = l.PlayerId,
            TimeId = l.TimeId,
            Resumo = Resumo(categoria, l, n),
        }).ToList();
    }

    /// <summary>
    /// Temporada sem notas do PES: ataque pelos gols e assistências; defesa e gol pelos clubes que menos sofreram
    /// gol (os de maior overall da posição no elenco de hoje — confira antes de abrir).
    /// </summary>
    private async Task<IReadOnlyList<PremioCandidato>> SugerirSemNotasAsync(
        int temporada, CategoriaPremio categoria, int quantos, Numeros n, CancellationToken ct)
    {
        PremioCandidato Novo(int playerId, Guid? timeId, string resumo) => new()
        {
            CandidatoId = Guid.NewGuid(), Temporada = temporada, Categoria = categoria,
            PlayerId = playerId, TimeId = timeId, Resumo = resumo,
        };

        static string Ga(Linha l) => $"{l.Gols} G · {l.Assistencias} A";

        switch (categoria)
        {
            case CategoriaPremio.MVP:
                return n.Jogadores.Values.OrderByDescending(l => l.Gols + l.Assistencias).ThenByDescending(l => l.Gols)
                    .Take(quantos).Select(l => Novo(l.PlayerId, l.TimeId, Ga(l))).ToList();
            case CategoriaPremio.ROY:
                return n.Jogadores.Values
                    .Where(l => n.Estreantes.Contains(l.PlayerId) && l.Overall <= PremiosTemporada.OverallMaximoRoy)
                    .OrderByDescending(l => l.Gols + l.Assistencias)
                    .Take(quantos).Select(l => Novo(l.PlayerId, l.TimeId, Ga(l))).ToList();
            case CategoriaPremio.MIP:
                // Sem notas: quem mais aumentou gols + assistências em relação à temporada anterior.
                return n.Jogadores.Values
                    .Where(l => n.Anterior.TryGetValue(l.PlayerId, out var b) && l.Gols + l.Assistencias > b.GolsEAssistencias)
                    .OrderByDescending(l => l.Gols + l.Assistencias - n.Anterior[l.PlayerId].GolsEAssistencias)
                    .Take(quantos)
                    .Select(l => Novo(l.PlayerId, l.TimeId,
                        $"G+A {n.Anterior[l.PlayerId].GolsEAssistencias} em {n.Temporada - 1} → {l.Gols + l.Assistencias} · {Ga(l)}"))
                    .ToList();
        }

        var goleiro = categoria == CategoriaPremio.GKOY;
        var melhoresDefesas = n.Defesas.Where(d => d.Value.Jogos > 0)
            .OrderBy(d => (double)d.Value.Sofridos / d.Value.Jogos)
            .Take(goleiro ? quantos : 6)
            .ToList();
        var clubes = melhoresDefesas.Select(d => d.Key).ToList();

        var posicoes = goleiro
            ? new short[] { (short)PositionType.Goleiro }
            : new short[] { (short)PositionType.Zagueiro, (short)PositionType.LateralEsquerdo, (short)PositionType.LateralDireito };
        var doElenco = await _db.Players.AsNoTracking()
            .Where(p => p.CurrentTeamId != null && clubes.Contains(p.CurrentTeamId.Value) && posicoes.Contains(p.PositionId) && p.AposentadoNaTemporada == null)
            .Select(p => new { p.PlayerId, Time = p.CurrentTeamId!.Value, p.Overall })
            .ToListAsync(ct);

        return melhoresDefesas
            .SelectMany(d => doElenco.Where(p => p.Time == d.Key).OrderByDescending(p => p.Overall).Take(goleiro ? 1 : 2)
                .Select(p => Novo(p.PlayerId, d.Key,
                    $"defesa do clube: {d.Value.Sofridos} gols sofridos em {d.Value.Jogos} jogos")))
            .Take(quantos)
            .ToList();
    }

    /// <summary>Os treinadores dos clubes que melhor terminaram a temporada (Série A primeiro).</summary>
    private async Task<IReadOnlyList<PremioCandidato>> SugerirTreinadoresAsync(int temporada, int quantos, CancellationToken ct)
    {
        var tabela = await _db.LigaClassificacoes.AsNoTracking().SemBase()
            .Where(c => c.Liga.Temporada == temporada && c.Liga.Tipo == TipoCompetition.Liga)
            .Select(c => new { c.TimeId, c.Posicao, c.Pontos, c.Jogos, c.Liga.Tipo, c.Liga.Divisao })
            .ToListAsync(ct);

        var treinadores = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Ate == null && p.Papel == PapelTreinador.Treinador && p.Treinador.Ativo)
            .Select(p => new { p.TimeId, p.TreinadorId })
            .ToListAsync(ct);
        var porClube = treinadores.GroupBy(t => t.TimeId).ToDictionary(g => g.Key, g => g.First().TreinadorId);

        return tabela
            .OrderBy(c => c.Divisao == Divisao.SerieB ? 1 : 0).ThenBy(c => c.Posicao)
            .Where(c => porClube.ContainsKey(c.TimeId))
            .Take(quantos)
            .Select(c => new PremioCandidato
            {
                CandidatoId = Guid.NewGuid(),
                Temporada = temporada,
                Categoria = CategoriaPremio.COTY,
                TreinadorId = porClube[c.TimeId],
                TimeId = c.TimeId,
                Resumo = $"{c.Posicao}º na {LigaLabels.Competicao(c.Tipo, c.Divisao)} · {c.Pontos} pts em {c.Jogos} jogos",
            })
            .ToList();
    }

    /// <summary>
    /// MIP: quem foi mal na temporada passada e melhorou nesta. "Foi mal" = na metade de baixo, entre os que jogaram
    /// as duas, em cada número que a base tem (nota; G+A por jogo, ou jogos sem sofrer gol para goleiro e defensor).
    /// Entre esses, ganha quem mais subiu: nota + taxa por jogo. Overall não conta; sem base fica de fora.
    /// </summary>
    private static IEnumerable<Linha> SugerirMip(IReadOnlyList<Linha> comJogos, Numeros n)
    {
        var comBase = comJogos
            .Select(l => (Linha: l, Evolucao: Evoluiu(l, n)))
            .Where(x => x.Evolucao is not null)
            .ToList();

        var notaMediana = Mediana(comBase.Select(x => x.Evolucao!.NotaAntes));
        var taxaMediana = comBase.GroupBy(x => x.Evolucao!.Defensor)
            .ToDictionary(g => g.Key, g => Mediana(g.Select(x => x.Evolucao!.TaxaAntes)));

        bool FoiMal(Evolucao e) =>
            (e.NotaAntes is not { } nota || nota <= notaMediana)
            && (e.TaxaAntes is not { } taxa || taxa <= taxaMediana.GetValueOrDefault(e.Defensor));

        return comBase
            .Where(x => x.Evolucao is { Pontos: > 0 } e && FoiMal(e))
            .OrderByDescending(x => x.Evolucao!.Pontos).ThenByDescending(x => x.Linha.Media)
            .Select(x => x.Linha);
    }

    private static decimal Mediana(IEnumerable<decimal?> valores)
    {
        var lista = valores.OfType<decimal>().Order().ToList();
        if (lista.Count == 0) return 0;
        var meio = lista.Count / 2;
        return lista.Count % 2 == 1 ? lista[meio] : (lista[meio - 1] + lista[meio]) / 2;
    }

    private static bool Defensor(Linha l) =>
        (PositionType)l.PositionId is PositionType.Goleiro or PositionType.Zagueiro or PositionType.LateralEsquerdo or PositionType.LateralDireito;

    /// <summary>
    /// Melhora em relação à temporada anterior: diferença da nota média + diferença da taxa por jogo (G+A; para
    /// goleiro e defensor, jogos sem sofrer gol). Nota e jogos sem sofrer gol só comparam se a base tem jogos com nota.
    /// Nulo = sem base para comparar.
    /// </summary>
    private static Evolucao? Evoluiu(Linha l, Numeros n)
    {
        if (l.Jogos == 0 || !n.Anterior.TryGetValue(l.PlayerId, out var b) || b.Jogos < JogosMinimosDaBase) return null;

        var comNota = b.JogosComNota >= JogosMinimosDaBase;
        // Nota da liga e nota do PES têm escalas diferentes: a diferença de nota só vale entre as do mesmo tipo.
        var mesmaNota = comNota && b.NotasDaLiga == n.NotasDaLiga;
        decimal? notaAntes = mesmaNota ? b.Media : null;
        decimal? notaAgora = mesmaNota ? l.Media : null;

        var defensor = Defensor(l);
        decimal? taxaAntes, taxaAgora;
        if (defensor)
        {
            taxaAntes = comNota ? (decimal)b.SemSofrer / b.JogosComNota : null;
            taxaAgora = comNota ? (decimal)l.SemSofrer / l.Jogos : null;
        }
        else
        {
            taxaAntes = (decimal)b.GolsEAssistencias / b.Jogos;
            taxaAgora = (decimal)(l.Gols + l.Assistencias) / l.Jogos;
        }

        if (notaAntes is null && taxaAntes is null) return null;
        var pontos = (notaAgora - notaAntes ?? 0) + (taxaAgora - taxaAntes ?? 0);
        return new Evolucao(Math.Round(pontos, 2), notaAntes, notaAgora, taxaAntes, taxaAgora, defensor);
    }

    private static string Resumo(CategoriaPremio categoria, Linha l, Numeros n)
    {
        if (l.Jogos == 0)
            return $"{l.Gols} G · {l.Assistencias} A";

        var nota = $"nota {l.Media.ToString("0.0", Br)} · {l.Jogos} jogos";
        return categoria switch
        {
            CategoriaPremio.MIP => ResumoMip(l, n),
            _ => $"{nota}{DaPosicao(l)}"
        };
    }

    /// <summary>
    /// Os números que contam para a posição (os mesmos da <see cref="PontuacaoDosPremios"/>): " · 30 desarmes · 25
    /// interceptações · 40 afastamentos · 5 sem sofrer gol · 1 G · 0 A". Registros só quando a temporada os tem.
    /// </summary>
    private static string DaPosicao(Linha l)
    {
        var r = l.Registros;
        var partes = new List<string>();
        switch (PontuacaoDosPremios.SetorDe((PositionType)l.PositionId))
        {
            case PontuacaoDosPremios.Setor.Goleiro:
                if (r.JogosNoGol > 0) partes.Add($"{r.Defesas} defesas");
                partes.Add($"{l.SemSofrer} sem sofrer gol");
                break;
            case PontuacaoDosPremios.Setor.Defesa:
                if (r.Jogos > 0)
                    partes.AddRange([$"{r.DesarmesCertos} desarmes", $"{r.Interceptacoes} interceptações", $"{r.Afastamentos} afastamentos"]);
                partes.AddRange([$"{l.SemSofrer} sem sofrer gol", $"{l.Gols} G", $"{l.Assistencias} A"]);
                break;
            case PontuacaoDosPremios.Setor.Meio:
                partes.AddRange([$"{l.Gols} G", $"{l.Assistencias} A"]);
                if (r.Jogos > 0)
                    partes.AddRange([$"{r.PassesCertos} passes certos", $"{r.DesarmesCertos} desarmes", $"{r.Interceptacoes} interceptações"]);
                break;
            default:
                partes.AddRange([$"{l.Gols} G", $"{l.Assistencias} A"]);
                if (r.Jogos > 0) partes.Add($"{r.ChutesAGol} chutes a gol");
                break;
        }
        return " · " + string.Join(" · ", partes);
    }

    /// <summary>Goleiro e defensor também mostram os jogos sem sofrer gol: " · 4 CS".</summary>
    private static string Cs(Linha l) => Defensor(l) ? $" · {l.SemSofrer} CS" : "";

    /// <summary>"nota 5,8 → 6,9 · G+A por jogo 0,20 → 0,75 · 8 jogos · 4 G · 2 A (vs 2009)".</summary>
    private static string ResumoMip(Linha l, Numeros n)
    {
        var anterior = n.Temporada - 1;
        if (Evoluiu(l, n) is not { } e)
            return $"sem base em {anterior} · nota {l.Media.ToString("0.0", Br)} · {l.Jogos} jogos · {l.Gols} G · {l.Assistencias} A{Cs(l)}";

        var partes = new List<string>();
        if (e.NotaAntes is { } na && e.NotaAgora is { } nd)
            partes.Add($"nota {na.ToString("0.0", Br)} → {nd.ToString("0.0", Br)}");
        if (e.TaxaAntes is { } ta && e.TaxaAgora is { } td)
            partes.Add(e.Defensor
                ? $"sem sofrer gol {Math.Round(ta * 100)}% → {Math.Round(td * 100)}%"
                : $"G+A por jogo {ta.ToString("0.00", Br)} → {td.ToString("0.00", Br)}");
        partes.Add($"{l.Jogos} jogos · {l.Gols} G · {l.Assistencias} A{Cs(l)} (vs {anterior})");
        return string.Join(" · ", partes);
    }
}
