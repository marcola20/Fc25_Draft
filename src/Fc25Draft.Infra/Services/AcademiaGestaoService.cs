using System.Data;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// CBFV Academy System, fase 3: scout, indicação de atletas, premiação da Liga de Base, dívidas e revenda da concessão
/// (regras em <see cref="AcademiasDesenvolvimento"/> e <see cref="AcademiasRegras"/>).
/// </summary>
public class AcademiaGestaoService : IAcademiaGestaoService
{
    private const string TipoManutencao = "MANUTENCAO";

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public AcademiaGestaoService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    private DateTime AgoraUtc => _time.GetUtcNow().UtcDateTime;
    private static string Mi(decimal v) => AcademiaReceitas.Mi(v);

    private async Task<int?> TemporadaAtualAsync(CancellationToken ct) =>
        (await ComissaoService.TemporadaAtualAsync(_db, HorarioDeBrasilia.Agora(_time), ct)).Temporada;

    private async Task<int> TemporadaObrigatoriaAsync(CancellationToken ct) =>
        await TemporadaAtualAsync(ct) ?? throw new InvalidOperationException("Nenhuma temporada em andamento (Série A/B com data de início).");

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

    private static string Curto(string? texto, int max)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        texto = texto.Trim();
        return texto.Length > max ? texto[..(max - 3)] + "..." : texto;
    }

    /// <summary>Concessão ativa que o clube administra, sozinho ou em dupla (uma por clube).</summary>
    private Task<AcademiaConcessao?> ConcessaoQueAdministroAsync(Guid eu, int temporada, CancellationToken ct) =>
        _db.AcademiaConcessoes.Include(c => c.Academia)
            .Where(c => (c.AdministradorId == eu || c.ParceiroId == eu) && c.EncerradaEm == null && c.TemporadaInicio <= temporada && c.TemporadaFim >= temporada)
            .OrderByDescending(c => c.TemporadaInicio)
            .FirstOrDefaultAsync(ct);

    private void Avisar(AcademiaConcessao? c, string texto, DateTime agora)
    {
        if (c is null) return;
        foreach (var teamId in new[] { c.AdministradorId, c.ParceiroId ?? Guid.Empty }.Where(x => x != Guid.Empty))
            AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia, texto, "/academias", agora);
    }

    // ── Scout ──────────────────────────────────────────────────────────────────

    private async Task<int> NivelDoScoutAsync(Guid academiaId, CancellationToken ct) =>
        await _db.AcademiaDepartamentos.Where(d => d.AcademiaId == academiaId && d.Tipo == DepartamentoAcademia.ObservacaoECaptacao)
            .Select(d => (int?)d.Nivel).FirstOrDefaultAsync(ct) ?? 0;

    /// <summary>A academia foi a campeã da Liga de Base da temporada anterior (oportunidade extra de scout, Art. 52).</summary>
    private Task<bool> ExtraDeCampeaAsync(Guid academiaId, int temporada, CancellationToken ct) =>
        _db.AcademiaPremiacoes.AnyAsync(p => p.Temporada == temporada - 1 && p.CampeaAcademiaId == academiaId, ct);

    private async Task<(int Nivel, int Total, int Usados, bool Extra)> CotaAsync(Guid academiaId, int temporada, CancellationToken ct)
    {
        var nivel = await NivelDoScoutAsync(academiaId, ct);
        var extra = await ExtraDeCampeaAsync(academiaId, temporada, ct);
        var total = AcademiasDesenvolvimento.RelatoriosDeScout(nivel) + (extra ? AcademiasDesenvolvimento.RelatoriosExtrasDaCampea : 0);
        var usados = await _db.AcademiaScoutRelatorios.CountAsync(r => r.AcademiaId == academiaId && r.Temporada == temporada, ct);
        return (nivel, total, usados, extra);
    }

    private async Task<List<AcademiaScoutRelatorioDto>> RelatoriosDtoAsync(IQueryable<AcademiaScoutRelatorio> q, CancellationToken ct)
    {
        var linhas = await q.OrderByDescending(r => r.CriadoEm)
            .Select(r => new
            {
                r.Id, r.Temporada, Academia = r.Academia.Nome, Time = r.Team.TeamName, r.PlayerId, Jogador = r.Jogador.Name,
                Posicao = r.Jogador.Position.Name, r.Jogador.Age, r.Jogador.Overall, r.Exato, r.Potencial, r.Faixa, r.Origem, r.CriadoEm,
                AcademiaDoAtleta = _db.AcademiaVinculos.Where(v => v.PlayerId == r.PlayerId && v.SaidaEm == null).Select(v => v.Academia.Nome).FirstOrDefault()
            })
            .ToListAsync(ct);
        return linhas.Select(r => new AcademiaScoutRelatorioDto(r.Id, r.Temporada, r.Academia, r.Time, r.PlayerId, r.Jogador, r.Posicao, r.Age,
            r.Overall, r.AcademiaDoAtleta, r.Exato, r.Exato ? r.Potencial.ToString() : r.Faixa, r.Origem, r.CriadoEm)).ToList();
    }

    public async Task<AcademiaGestaoDoClubeDto?> GestaoDoClubeAsync(string? token, CancellationToken ct)
    {
        if (await _db.TimeIdPorTokenAsync(token, ct) is not Guid eu) return null;
        if (await TemporadaAtualAsync(ct) is not int t) return null;

        var concessao = await ConcessaoQueAdministroAsync(eu, t, ct);
        // A dupla vê o que os dois fizeram pela academia de agora.
        var academiaAtual = concessao?.AcademiaId;
        var relatorios = await RelatoriosDtoAsync(_db.AcademiaScoutRelatorios.AsNoTracking()
            .Where(r => r.TeamId == eu || (academiaAtual != null && r.AcademiaId == academiaAtual && r.Temporada == t)), ct);
        var indicacoes = await IndicacoesDtoAsync(_db.AcademiaIndicacoes.AsNoTracking()
            .Where(i => i.TeamId == eu || (academiaAtual != null && i.AcademiaId == academiaAtual))
            .OrderByDescending(i => i.Status == AcademiasDesenvolvimento.IndicacaoPendente).ThenByDescending(i => i.CriadaEm).Take(30), ct);

        // Dívidas de concessões em que sou administrador ou parceiro (a de agora ou de antes).
        var dividas = await _db.AcademiaCobrancas.AsNoTracking()
            .Where(c => c.Tipo == TipoManutencao && c.ValorNaoPago > 0 && c.ConcessaoId != null
                        && _db.AcademiaConcessoes.Any(x => x.ConcessaoId == c.ConcessaoId && (x.AdministradorId == eu || x.ParceiroId == eu)))
            .OrderBy(c => c.Temporada)
            .Select(c => new AcademiaDividaDto(c.CobrancaId, c.AcademiaId, c.Academia.Nome, c.Temporada, c.Valor, c.ValorNaoPago,
                true))
            .ToListAsync(ct);

        if (concessao is null && relatorios.Count == 0 && indicacoes.Count == 0 && dividas.Count == 0) return null;

        var (nivel, total, usados, extra) = concessao is null ? (0, 0, 0, false) : await CotaAsync(concessao.AcademiaId, t, ct);
        var pendentes = concessao is null ? 0
            : await _db.AcademiaIndicacoes.CountAsync(i => i.AcademiaId == concessao.AcademiaId && i.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct);
        return new AcademiaGestaoDoClubeDto(eu, t, concessao?.AcademiaId, concessao?.Academia.Nome, nivel, total, usados, extra,
            AcademiasDesenvolvimento.ScoutExato(nivel), pendentes, relatorios, indicacoes, dividas);
    }

    public async Task<IReadOnlyList<AcademiaScoutAlvoDto>> AlvosDoScoutAsync(string? token, string? busca, CancellationToken ct)
    {
        if (await _db.TimeIdPorTokenAsync(token, ct) is not Guid eu) return [];
        var q = _db.Players.AsNoTracking().Where(p =>
            _db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.SaidaEm == null && !v.Complemento)
            || _db.AcademiaIndicacoes.Any(i => i.PlayerId == p.PlayerId && i.TeamId == eu && i.Status == AcademiasDesenvolvimento.IndicacaoPendente));
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            q = q.Where(p => EF.Functions.ILike(EF.Functions.Unaccent(p.Name), EF.Functions.Unaccent(termo)));
        }
        var jogadores = await q.OrderByDescending(p => p.Overall).ThenBy(p => p.Name).Take(60)
            .Select(p => new
            {
                p.PlayerId, p.Name, Posicao = p.Position.Name, p.Age, p.Overall,
                Academia = _db.AcademiaVinculos.Where(v => v.PlayerId == p.PlayerId && v.SaidaEm == null).Select(v => v.Academia.Nome).FirstOrDefault()
            })
            .ToListAsync(ct);
        var ids = jogadores.Select(j => j.PlayerId).ToList();
        var meus = (await _db.AcademiaScoutRelatorios.AsNoTracking().Where(r => r.TeamId == eu && ids.Contains(r.PlayerId))
                .OrderByDescending(r => r.CriadoEm).Select(r => new { r.PlayerId, r.Exato, r.Potencial, r.Faixa, r.Temporada }).ToListAsync(ct))
            .GroupBy(r => r.PlayerId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Exato).First());
        return jogadores.Select(j => new AcademiaScoutAlvoDto(j.PlayerId, j.Name, j.Posicao, j.Age, j.Overall, j.Academia, j.Academia is null,
                meus.TryGetValue(j.PlayerId, out var r) ? $"{(r.Exato ? r.Potencial.ToString() : r.Faixa)} ({r.Temporada})" : null))
            .ToList();
    }

    public async Task<AcademiaScoutRelatorioDto> UsarScoutAsync(string? token, int playerId, CancellationToken ct)
    {
        var id = await EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var t = await TemporadaObrigatoriaAsync(ct);
            var concessao = await ConcessaoQueAdministroAsync(eu, t, ct)
                ?? throw new UnauthorizedAccessException("Só os clubes que administram uma academia usam o scout dela.");
            var academiaId = concessao.AcademiaId;
            var (nivel, total, usados, _) = await CotaAsync(academiaId, t, ct);
            if (total == 0)
                throw new InvalidOperationException("A academia não tem relatórios de scout: compre o departamento de Observação e Captação.");
            if (usados >= total)
                throw new InvalidOperationException($"Os {total} relatório(s) de {t} já foram usados.");

            var jogador = await _db.Players.Where(p => p.PlayerId == playerId)
                .Select(p => new { p.PlayerId, p.Name, p.Age, p.Overall }).FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Jogador não encontrado.");
            var naAcademia = await _db.AcademiaVinculos.AnyAsync(v => v.PlayerId == playerId && v.SaidaEm == null && !v.Complemento, ct);
            var indicado = await _db.AcademiaIndicacoes.AnyAsync(i => i.PlayerId == playerId && i.TeamId == eu
                && i.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct);
            if (!naAcademia && !indicado)
                throw new InvalidOperationException($"{jogador.Name} não é atleta de academia nem indicado por você.");

            var exato = AcademiasDesenvolvimento.ScoutExato(nivel);
            if (await _db.AcademiaScoutRelatorios.AnyAsync(r => r.TeamId == eu && r.PlayerId == playerId && r.Temporada == t && (r.Exato || !exato), ct))
                throw new InvalidOperationException($"Você já tem um relatório de {jogador.Name} nesta temporada.");

            var agora = AgoraUtc;
            var pot = await _db.AcademiaPotenciais.FirstOrDefaultAsync(p => p.PlayerId == playerId, ct);
            if (pot is null)
            {
                // Indicado ainda fora da base: o potencial é o mesmo que ele terá ao entrar (Art. 38).
                if (jogador.Age is not int idade) throw new InvalidOperationException($"{jogador.Name} está sem idade cadastrada.");
                pot = AcademiaDesenvolvimentoService.NovoPotencial(jogador.PlayerId, jogador.Overall, idade, agora);
                _db.AcademiaPotenciais.Add(pot);
            }

            var doDepartamento = AcademiasDesenvolvimento.RelatoriosDeScout(nivel);
            var r = new AcademiaScoutRelatorio
            {
                Id = Guid.NewGuid(), Temporada = t, AcademiaId = academiaId, TeamId = eu, PlayerId = playerId, Exato = exato,
                Potencial = pot.Potencial, Faixa = AcademiasDesenvolvimento.Faixa(pot.Potencial),
                Origem = usados < doDepartamento ? AcademiasDesenvolvimento.ScoutDepartamento : AcademiasDesenvolvimento.ScoutCampea,
                CriadoEm = agora
            };
            _db.AcademiaScoutRelatorios.Add(r);
            return r.Id;
        }, ct);
        return (await RelatoriosDtoAsync(_db.AcademiaScoutRelatorios.AsNoTracking().Where(r => r.Id == id), ct)).Single();
    }

    public async Task<IReadOnlyList<AcademiaScoutRelatorioDto>> RelatoriosAsync(Guid academiaId, CancellationToken ct) =>
        await RelatoriosDtoAsync(_db.AcademiaScoutRelatorios.AsNoTracking().Where(r => r.AcademiaId == academiaId), ct);

    // ── Indicação (Art. 58–59) ─────────────────────────────────────────────────

    /// <summary>Sem clube, 15–23 anos, fora das academias, nunca saiu de academia para clube e sem indicação pendente.</summary>
    private IQueryable<Player> Indicaveis() =>
        _db.Players.Where(p => p.CurrentTeamId == null && !p.TeamRosters.Any() && p.InativoEm == null
                               && p.Age >= AcademiasRegras.IdadeMinima && p.Age <= AcademiasRegras.IdadeMaxima
                               && !_db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.SaidaEm == null)
                               && !_db.AcademiaEgressos.Any(e => e.PlayerId == p.PlayerId)
                               && !_db.AcademiaIndicacoes.Any(i => i.PlayerId == p.PlayerId && i.Status == AcademiasDesenvolvimento.IndicacaoPendente));

    public async Task<IReadOnlyList<AcademiaIndicavelDto>> IndicaveisAsync(string? busca, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(busca) || busca.Trim().Length < 3) return [];
        var termo = $"%{busca.Trim()}%";
        return await Indicaveis().AsNoTracking()
            .Where(p => EF.Functions.ILike(EF.Functions.Unaccent(p.Name), EF.Functions.Unaccent(termo)))
            .OrderByDescending(p => p.Overall).ThenBy(p => p.Name).Take(30)
            .Select(p => new AcademiaIndicavelDto(p.PlayerId, p.Name, p.Position.Name, p.Age, p.Overall))
            .ToListAsync(ct);
    }

    public Task IndicarAsync(string? token, int playerId, string? observacao, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var t = await TemporadaObrigatoriaAsync(ct);
            var concessao = await ConcessaoQueAdministroAsync(eu, t, ct)
                ?? throw new UnauthorizedAccessException("Só os clubes que administram uma academia indicam atletas (Art. 58).");
            var pendentes = await _db.AcademiaIndicacoes.CountAsync(i => i.AcademiaId == concessao.AcademiaId
                && i.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct);
            if (pendentes >= AcademiasDesenvolvimento.MaxIndicacoesPendentes)
                throw new InvalidOperationException($"A academia já tem {pendentes} indicações esperando a CBFV (máximo {AcademiasDesenvolvimento.MaxIndicacoesPendentes}).");
            _ = await Indicaveis().Where(p => p.PlayerId == playerId).Select(p => p.Name).FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Este jogador não pode ser indicado (tem clube, está fora de 15–23 anos, já é de academia ou já foi indicado).");
            _db.AcademiaIndicacoes.Add(new AcademiaIndicacao
            {
                Id = Guid.NewGuid(), AcademiaId = concessao.AcademiaId, TeamId = eu, PlayerId = playerId,
                Observacao = string.IsNullOrWhiteSpace(observacao) ? null : Curto(observacao, 300),
                Status = AcademiasDesenvolvimento.IndicacaoPendente, CriadaEm = AgoraUtc
            });
        }, ct);

    public Task CancelarIndicacaoAsync(string? token, Guid indicacaoId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var i = await _db.AcademiaIndicacoes.FirstOrDefaultAsync(x => x.Id == indicacaoId && x.TeamId == eu
                && x.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct)
                ?? throw new KeyNotFoundException("Indicação pendente não encontrada.");
            i.Status = AcademiasDesenvolvimento.IndicacaoCancelada;
            i.DecididaEm = AgoraUtc;
        }, ct);

    private async Task<List<AcademiaIndicacaoDto>> IndicacoesDtoAsync(IQueryable<AcademiaIndicacao> q, CancellationToken ct) =>
        await q.Select(i => new AcademiaIndicacaoDto(i.Id, i.AcademiaId, i.Academia.Nome, i.Team.TeamName, i.PlayerId, i.Jogador.Name,
                i.Jogador.Position.Name, i.Jogador.Age, i.Jogador.Overall, i.Observacao, i.Status, i.CriadaEm, i.DecididaEm,
                _db.Academias.Where(a => a.AcademiaId == i.AcademiaDestinoId).Select(a => a.Nome).FirstOrDefault(), i.Resposta))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AcademiaIndicacaoDto>> IndicacoesAsync(CancellationToken ct)
    {
        var pendentes = await IndicacoesDtoAsync(_db.AcademiaIndicacoes.AsNoTracking()
            .Where(i => i.Status == AcademiasDesenvolvimento.IndicacaoPendente).OrderBy(i => i.CriadaEm), ct);
        var decididas = await IndicacoesDtoAsync(_db.AcademiaIndicacoes.AsNoTracking()
            .Where(i => i.Status != AcademiasDesenvolvimento.IndicacaoPendente).OrderByDescending(i => i.DecididaEm).Take(20), ct);
        return pendentes.Concat(decididas).ToList();
    }

    public Task<string> AprovarIndicacaoAsync(Guid indicacaoId, Guid academiaDestinoId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var i = await _db.AcademiaIndicacoes.Include(x => x.Jogador)
                .FirstOrDefaultAsync(x => x.Id == indicacaoId && x.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct)
                ?? throw new KeyNotFoundException("Indicação pendente não encontrada.");
            var destino = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaDestinoId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var j = i.Jogador;

            // Art. 59: idade, elegibilidade e duplicidade conferidas de novo na hora.
            if (j.CurrentTeamId is not null || await _db.TeamRosters.AnyAsync(r => r.PlayerId == j.PlayerId, ct))
                throw new InvalidOperationException($"{j.Name} tem clube agora: recuse a indicação.");
            if (j.Age is not int idade || idade < AcademiasRegras.IdadeMinima || idade > AcademiasRegras.IdadeMaxima)
                throw new InvalidOperationException($"{j.Name} tem {j.Age?.ToString() ?? "?"} anos: atleta de academia é de {AcademiasRegras.IdadeMinima} a {AcademiasRegras.IdadeMaxima}.");
            if (await _db.AcademiaVinculos.AnyAsync(v => v.PlayerId == j.PlayerId && v.SaidaEm == null, ct))
                throw new InvalidOperationException($"{j.Name} já está numa academia.");
            if (await _db.AcademiaEgressos.AnyAsync(e => e.PlayerId == j.PlayerId, ct))
                throw new InvalidOperationException($"{j.Name} já saiu de academia para um clube; não volta como atleta.");
            var ocupadas = await _db.AcademiaVinculos.CountAsync(v => v.AcademiaId == destino.AcademiaId && v.SaidaEm == null && !v.Complemento, ct);
            if (ocupadas >= destino.Vagas)
                throw new InvalidOperationException($"A academia {destino.Nome} está cheia ({ocupadas}/{destino.Vagas}): escolha outra ou abra vaga.");

            var agora = AgoraUtc;
            var temporada = await TemporadaAtualAsync(ct) ?? HorarioDeBrasilia.Agora(_time).Year;
            _db.AcademiaVinculos.Add(new AcademiaVinculo
            {
                VinculoId = Guid.NewGuid(), AcademiaId = destino.AcademiaId, PlayerId = j.PlayerId, Complemento = false,
                TemporadaEntrada = temporada, EntradaEm = agora
            });
            if (!await _db.AcademiaPotenciais.AnyAsync(p => p.PlayerId == j.PlayerId, ct))
                _db.AcademiaPotenciais.Add(AcademiaDesenvolvimentoService.NovoPotencial(j.PlayerId, j.Overall, idade, agora));

            i.Status = AcademiasDesenvolvimento.IndicacaoAprovada;
            i.DecididaEm = agora;
            i.AcademiaDestinoId = destino.AcademiaId;
            AvisosDoTime.Criar(_db, i.TeamId, AvisosDoTime.Academia,
                $"A CBFV aprovou sua indicação: {j.Name} entrou na academia {destino.Nome}.", "/academias", agora);
            return $"{j.Name} entrou na academia {destino.Nome}.";
        }, ct);

    public Task RecusarIndicacaoAsync(Guid indicacaoId, string? resposta, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var i = await _db.AcademiaIndicacoes.Include(x => x.Jogador)
                .FirstOrDefaultAsync(x => x.Id == indicacaoId && x.Status == AcademiasDesenvolvimento.IndicacaoPendente, ct)
                ?? throw new KeyNotFoundException("Indicação pendente não encontrada.");
            var agora = AgoraUtc;
            i.Status = AcademiasDesenvolvimento.IndicacaoRecusada;
            i.DecididaEm = agora;
            i.Resposta = string.IsNullOrWhiteSpace(resposta) ? null : Curto(resposta, 300);
            AvisosDoTime.Criar(_db, i.TeamId, AvisosDoTime.Academia,
                $"A CBFV recusou a indicação de {i.Jogador.Name}" + (i.Resposta is null ? "." : $": {i.Resposta}"), "/academias", agora);
        }, ct);

    // ── Premiação da Liga de Base (Art. 52 + PR de campeã e vice) ─────────────────

    private sealed record Resultado(Liga? Liga, string? Problema, Guid? CampeaTime, string? Campea, Guid? ViceTime, string? Vice);

    private async Task<Resultado> ResultadoDaBaseAsync(int temporada, CancellationToken ct)
    {
        var liga = await LigaDeBaseAsync(temporada, ct);
        if (liga is null) return new Resultado(null, $"Não há Liga de Base em {temporada}.", null, null, null, null);

        var tabela = await _db.LigaClassificacoes.AsNoTracking().Where(c => c.LigaId == liga.LigaId)
            .OrderBy(c => c.Posicao).Select(c => new { c.TimeId, c.Time.TeamName, c.Posicao }).ToListAsync(ct);
        var campeaId = liga.CampeaoTimeId ?? tabela.FirstOrDefault()?.TimeId;
        var campea = tabela.FirstOrDefault(c => c.TimeId == campeaId);
        var vice = tabela.FirstOrDefault(c => c.TimeId != campeaId);
        var problema = liga.Status != LigaStatus.Encerrada ? $"A {liga.Nome} ainda não acabou." : campea is null ? "A tabela está vazia." : null;
        return new Resultado(liga, problema, campea?.TimeId, campea?.TeamName, vice?.TimeId, vice?.TeamName);
    }

    public async Task<AcademiaPremiacaoPreviaDto> PreviaPremiacaoAsync(int temporada, CancellationToken ct)
    {
        var feita = await _db.AcademiaPremiacoes.AsNoTracking().FirstOrDefaultAsync(p => p.Temporada == temporada, ct);
        var r = await ResultadoDaBaseAsync(temporada, ct);
        async Task<(string? Academia, string? Admin)> DonoAsync(Guid? timeId)
        {
            if (timeId is null) return (null, null);
            var a = await _db.Academias.AsNoTracking().Where(x => x.TimeBaseId == timeId).Select(x => new { x.AcademiaId, x.Nome }).FirstOrDefaultAsync(ct);
            if (a is null) return (null, null);
            var c = await AcademiaReceitas.ConcessaoAtivaAsync(_db, a.AcademiaId, temporada, ct);
            var admin = c is null ? null : await _db.Teams.Where(t => t.TeamId == c.AdministradorId).Select(t => t.TeamName).FirstOrDefaultAsync(ct);
            return (a.Nome, admin);
        }
        var (campeaAcademia, campeaAdmin) = await DonoAsync(r.CampeaTime);
        var (viceAcademia, viceAdmin) = await DonoAsync(r.ViceTime);
        return new AcademiaPremiacaoPreviaDto(temporada, r.Liga?.Nome, feita is null ? r.Problema : null, r.Campea, campeaAcademia, campeaAdmin,
            r.Vice, viceAcademia, viceAdmin, AcademiasDesenvolvimento.PremioCampea, feita?.PagaEm, feita?.Resumo);
    }

    public Task<string> PagarPremiacaoAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (await _db.AcademiaPremiacoes.AnyAsync(p => p.Temporada == temporada, ct))
                throw new InvalidOperationException($"A premiação da Liga de Base {temporada} já foi paga.");
            var r = await ResultadoDaBaseAsync(temporada, ct);
            if (r.Problema is not null) throw new InvalidOperationException(r.Problema);

            var agora = AgoraUtc;
            var partes = new List<string>();
            var campea = await _db.Academias.FirstOrDefaultAsync(a => a.TimeBaseId == r.CampeaTime, ct);
            var vice = r.ViceTime is null ? null : await _db.Academias.FirstOrDefaultAsync(a => a.TimeBaseId == r.ViceTime, ct);
            var premio = AcademiasDesenvolvimento.PremioCampea;

            if (campea is not null)
            {
                AcademiaReceitas.Movimentar(_db, campea, premio, AcademiaReceitas.OrigemPremio,
                    $"Campeã da Liga de Base {temporada}", agora, temporada);
                partes.Add($"{Mi(premio)} no caixa da academia {campea.Nome}");
                partes.Add(await PrDaBaseAsync(campea, AcademiasDesenvolvimento.ReputacaoCampea, temporada, agora, ct));
                var c = await AcademiaReceitas.ConcessaoAtivaAsync(_db, campea.AcademiaId, temporada, ct);
                Avisar(c, $"A academia {campea.Nome} foi campeã da Liga de Base {temporada}: {Mi(premio)} no caixa dela e um relatório de scout extra em {temporada + 1}.", agora);
            }
            else partes.Add($"o campeão ({r.Campea}) não é academia: sem prêmio");

            if (vice is not null)
            {
                partes.Add(await PrDaBaseAsync(vice, AcademiasDesenvolvimento.ReputacaoVice, temporada, agora, ct));
                var c = await AcademiaReceitas.ConcessaoAtivaAsync(_db, vice.AcademiaId, temporada, ct);
                Avisar(c, $"A academia {vice.Nome} foi vice-campeã da Liga de Base {temporada}.", agora);
            }

            partes.Add(await PrDaSelecaoAsync(temporada, r.Liga!, agora, ct));
            var resumo = Curto($"Campeã: {r.Campea}; vice: {r.Vice ?? "—"}. " + string.Join("; ", partes) + ".", 400);
            _db.AcademiaPremiacoes.Add(new AcademiaPremiacao
            {
                Temporada = temporada, LigaId = r.Liga!.LigaId, CampeaTimeId = r.CampeaTime!.Value, CampeaAcademiaId = campea?.AcademiaId,
                ViceTimeId = r.ViceTime, ViceAcademiaId = vice?.AcademiaId, Premio = campea is null ? 0 : premio, PagaEm = agora, Resumo = resumo
            });
            return resumo;
        }, ct);

    /// <summary>PR de campeã/vice aos clubes da concessão na temporada; não repete o que o admin já deu à mão.</summary>
    private async Task<string> PrDaBaseAsync(Academia academia, string tipo, int temporada, DateTime agora, CancellationToken ct)
    {
        var regra = AcademiasDesenvolvimento.RegraReputacao(tipo);
        if (await _db.AcademiaReputacoes.AnyAsync(x => x.Tipo == tipo && x.Temporada == temporada, ct))
            return $"PR de {regra.Nome.ToLowerInvariant()} já tinha sido dado";
        var c = await AcademiaReceitas.ConcessaoAtivaAsync(_db, academia.AcademiaId, temporada, ct);
        if (c is null) return $"{academia.Nome} sem concessão: PR para ninguém";
        AcademiaReputacoes.Dar(_db, c, academia.AcademiaId, temporada, null, tipo, regra.Pontos, $"{regra.Nome} {temporada}: {academia.Nome}", agora);
        var donos = AcademiaReputacoes.Donos(c).ToList();
        var nomes = await _db.Teams.Where(t => donos.Contains(t.TeamId)).Select(t => t.TeamName).ToListAsync(ct);
        return $"+{regra.Pontos} PR para {string.Join(" e ", nomes)}";
    }

    // ── Seleção da temporada da Liga de Base (PR +5, Art. 16) ─────────────────────

    private sealed record Selecionado(int PlayerId, string Nome, SelecaoDaRodada.Setor Linha, int PositionId, Guid TimeId, string Time, int Jogos, decimal Media);

    /// <summary>
    /// A mesma regra da seleção da rodada (<see cref="SelecaoDaRodada.Montar"/>), com a média da temporada no lugar da nota:
    /// entra quem jogou 5+ partidas encerradas; a posição é a que ele mais fez nos jogos (sem registro, a do cadastro).
    /// </summary>
    private async Task<(string? Problema, string? Formacao, List<Selecionado> Lista)> MontarSelecaoAsync(Liga liga, CancellationToken ct)
    {
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => n.Partida.Rodada.LigaId == liga.LigaId && n.Partida.Status == PartidaStatus.Encerrada)
            .Select(n => new { n.PartidaId, n.JogadorId, n.Jogador.Name, n.Jogador.PositionId, n.TimeId, Time = n.Time.TeamName, n.Nota })
            .ToListAsync(ct);
        var partidas = notas.Select(n => n.PartidaId).Distinct().ToList();
        var jogadas = (await _db.LigaEstatisticasJogadores.AsNoTracking()
                .Where(x => partidas.Contains(x.PartidaId) && x.JogadorId != null)
                .Select(x => new { x.PartidaId, JogadorId = x.JogadorId!.Value, x.Posicao, x.Ordem })
                .ToListAsync(ct))
            .GroupBy(x => (x.PartidaId, x.JogadorId))
            .ToDictionary(g => g.Key, g => SelecaoDaRodada.PosicaoDoPes(g.OrderBy(x => x.Ordem).First().Posicao));

        var medias = notas
            .GroupBy(n => n.JogadorId)
            .Select(g =>
            {
                var jogos = g.Select(n => n.PartidaId).Distinct().Count();
                var posicao = g.Select(n => jogadas.GetValueOrDefault((n.PartidaId, n.JogadorId)) ?? n.PositionId)
                    .GroupBy(p => p).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key;
                var time = g.GroupBy(n => (n.TimeId, n.Time)).OrderByDescending(x => x.Count()).First().Key;
                return new Selecionado(g.Key, g.First().Name, default, posicao, time.TimeId, time.Time, jogos,
                    decimal.Round(g.Average(n => n.Nota), 2, MidpointRounding.AwayFromZero));
            })
            .Where(x => x.Jogos >= AcademiasDesenvolvimento.JogosMinimos)
            .ToList();
        if (medias.Count == 0)
            return ($"Ninguém jogou {AcademiasDesenvolvimento.JogosMinimos}+ partidas com nota na {liga.Nome}.", null, []);

        var escolhidos = SelecaoDaRodada.Montar(medias.Select(m => new NotaDoJogo(m.PlayerId, m.Nome, m.PositionId, m.TimeId, m.Time, m.Media, false)));
        var porId = medias.ToDictionary(m => m.PlayerId);
        var lista = escolhidos.Select(e => porId[e.Jogador.JogadorId] with { Linha = e.Linha }).ToList();
        return (null, SelecaoDaRodada.NomeDaFormacao(escolhidos.Select(e => e.Linha)), lista);
    }

    /// <summary>Academia de cada selecionado: a do time da base, se ele teve vínculo de atleta (não complemento) com ela.</summary>
    private async Task<Dictionary<int, (Guid AcademiaId, string Nome)>> AcademiasDosSelecionadosAsync(List<Selecionado> lista, CancellationToken ct)
    {
        var ids = lista.Select(x => x.PlayerId).ToList();
        var vinculos = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => ids.Contains(v.PlayerId) && !v.Complemento)
            .Select(v => new { v.PlayerId, v.AcademiaId, v.Academia.Nome, v.Academia.TimeBaseId, v.EntradaEm })
            .ToListAsync(ct);
        var r = new Dictionary<int, (Guid, string)>();
        foreach (var s in lista)
            if (vinculos.Where(v => v.PlayerId == s.PlayerId && v.TimeBaseId == s.TimeId).OrderByDescending(v => v.EntradaEm).FirstOrDefault() is { } v)
                r[s.PlayerId] = (v.AcademiaId, v.Nome);
        return r;
    }

    /// <summary>A Liga de Base da temporada: a edição mais nova (2011 teve duas).</summary>
    private async Task<Liga?> LigaDeBaseAsync(int temporada, CancellationToken ct) =>
        await _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base && l.Temporada == temporada && l.Tipo == TipoCompetition.Liga)
            .OrderByDescending(l => l.CriadoEm)
            .FirstOrDefaultAsync(ct);

    public async Task<AcademiaSelecaoBaseDto> SelecaoDaBaseAsync(int temporada, CancellationToken ct)
    {
        var liga = await LigaDeBaseAsync(temporada, ct);
        if (liga is null) return new AcademiaSelecaoBaseDto(temporada, null, $"Não há Liga de Base em {temporada}.", null, []);
        return await SelecaoDaLigaAsync(temporada, liga, ct);
    }

    private async Task<AcademiaSelecaoBaseDto> SelecaoDaLigaAsync(int temporada, Liga liga, CancellationToken ct)
    {
        var (problema, formacao, lista) = await MontarSelecaoAsync(liga, ct);
        if (liga.Status != LigaStatus.Encerrada) problema ??= $"A {liga.Nome} ainda não acabou: a seleção abaixo é parcial.";
        var academias = await AcademiasDosSelecionadosAsync(lista, ct);
        var ids = lista.Select(x => x.PlayerId).ToList();
        var comPr = (await _db.AcademiaReputacoes.AsNoTracking()
            .Where(r => r.Tipo == AcademiasDesenvolvimento.ReputacaoSelecao && r.Temporada == temporada && r.PlayerId != null && ids.Contains(r.PlayerId!.Value))
            .Select(r => r.PlayerId!.Value).ToListAsync(ct)).ToHashSet();
        var posicoes = await _db.Positions.AsNoTracking().ToDictionaryAsync(p => (int)p.PositionId, p => p.Name, ct);
        return new AcademiaSelecaoBaseDto(temporada, liga.Nome, problema, formacao, lista.Select(x => new AcademiaSelecionadoDto(
            x.PlayerId, x.Nome, x.Linha.ToString(), posicoes.GetValueOrDefault(x.PositionId), x.Time,
            academias.TryGetValue(x.PlayerId, out var a) ? a.Nome : null, x.Jogos, x.Media, academias.ContainsKey(x.PlayerId),
            comPr.Contains(x.PlayerId))).ToList());
    }

    public async Task<AcademiaSelecaoBaseDto?> UltimaSelecaoDaBaseAsync(CancellationToken ct)
    {
        // A última edição que acabou (a temporada pode ter duas; a 2ª em andamento não tira a 1ª da vitrine).
        var liga = await _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base && l.Tipo == TipoCompetition.Liga && l.Status == LigaStatus.Encerrada && l.Temporada != null)
            .OrderByDescending(l => l.Temporada).ThenByDescending(l => l.CriadoEm)
            .FirstOrDefaultAsync(ct);
        return liga is null ? null : await SelecaoDaLigaAsync(liga.Temporada!.Value, liga, ct);
    }

    public Task<string> DarPrDaSelecaoAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var liga = await LigaDeBaseAsync(temporada, ct) ?? throw new InvalidOperationException($"Não há Liga de Base em {temporada}.");
            if (liga.Status != LigaStatus.Encerrada) throw new InvalidOperationException($"A {liga.Nome} ainda não acabou.");
            return await PrDaSelecaoAsync(temporada, liga, AgoraUtc, ct);
        }, ct);

    /// <summary>Dá o PR que falta (uma vez por atleta e temporada). Não salva.</summary>
    private async Task<string> PrDaSelecaoAsync(int temporada, Liga liga, DateTime agora, CancellationToken ct)
    {
        var (problema, formacao, lista) = await MontarSelecaoAsync(liga, ct);
        if (problema is not null) return "sem seleção da temporada (" + problema.TrimEnd('.') + ")";
        var academias = await AcademiasDosSelecionadosAsync(lista, ct);
        var antes = _db.AcademiaReputacoes.Local.ToHashSet();
        foreach (var s in lista)
            if (academias.TryGetValue(s.PlayerId, out var a))
                await AcademiaReputacoes.MarcoAsync(_db, AcademiasDesenvolvimento.ReputacaoSelecao, s.PlayerId, a.AcademiaId, temporada,
                    $"{s.Nome} na seleção da {liga.Nome} ({a.Nome})", agora, ct);
        var dados = AcademiaReputacoes.NovosEventos(_db, antes);
        return $"seleção da temporada ({formacao}): {academias.Count} de {lista.Count} são de academia, {dados} PR de +5 dado(s) agora";
    }

    // ── Dívidas (Art. 21 e 63) ─────────────────────────────────────────────────

    // ── Sobe e desce ───────────────────────────────────────────────────────────────────────────

    /// <summary>Fecha as cessões abertas que deixaram de valer (vendido/emprestado, saiu da academia, deixou de ser dono).</summary>
    private async Task FecharCessoesVencidasAsync(CancellationToken ct)
    {
        var valendo = _db.CessoesValendo().Select(c => c.CessaoId);
        var vencidas = await _db.AcademiaCessoes.Where(c => c.FimEm == null && !valendo.Contains(c.CessaoId)).ToListAsync(ct);
        foreach (var c in vencidas) { c.FimEm = AgoraUtc; c.MotivoFim = "SAIU"; }
        if (vencidas.Count > 0) await _db.SaveChangesAsync(ct);
    }

    /// <summary>Rodada em andamento com o clube ou o time da base travado: ninguém sobe nem desce até o jogo acabar.</summary>
    private async Task<string?> TravadoAsync(Guid clube, Guid timeBase, CancellationToken ct)
    {
        var travados = await EscalacoesTravadas.ValendoAsync(_db, new[] { clube, timeBase }, null, ct);
        return travados.Count == 0 ? null
            : "Rodada em andamento: a escalação do clube ou do time da base está travada. Sobe e desce só depois do jogo.";
    }

    private async Task<(Academia Academia, Guid Eu, AcademiaConcessao Concessao)> SocioAsync(Guid academiaId, string? token, CancellationToken ct)
    {
        var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
        var conc = await _db.AcademiaConcessoes.FirstOrDefaultAsync(c => c.AcademiaId == academiaId && c.EncerradaEm == null
            && (c.AdministradorId == eu || c.ParceiroId == eu), ct)
            ?? throw new UnauthorizedAccessException("Só os donos da academia sobem e descem jogadores.");
        return (academia, eu, conc);
    }

    private void AvisarOutroSocio(AcademiaConcessao conc, Guid eu, string texto, DateTime agora)
    {
        var outro = conc.AdministradorId == eu ? conc.ParceiroId : conc.AdministradorId;
        if (outro is Guid o) AvisosDoTime.Criar(_db, o, AvisosDoTime.Academia, texto, "/minha-academia", agora);
    }

    public async Task<AcademiaSobeDesceDto> SobeDesceAsync(Guid academiaId, string? token, CancellationToken ct)
    {
        var academia = await _db.Academias.AsNoTracking().FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        var eu = await _db.TimeIdPorTokenAsync(token, ct);
        var souDono = eu is Guid e && await _db.AcademiaConcessoes.AnyAsync(c => c.AcademiaId == academiaId && c.EncerradaEm == null
            && (c.AdministradorId == e || c.ParceiroId == e), ct);

        var valendo = await _db.CessoesValendo().AsNoTracking()
            .Where(c => c.AcademiaId == academiaId)
            .OrderBy(c => c.Tipo).ThenBy(c => c.Jogador.Name)
            .Select(c => new AcademiaCessaoDto(c.CessaoId, c.PlayerId, c.Jogador.Name, c.Jogador.Position.Name, c.Jogador.Age,
                c.Jogador.Overall, c.Tipo, c.TimeId, c.Time.TeamName, c.InicioEm, souDono && c.TimeId == eu))
            .ToListAsync(ct);
        if (!souDono)
            return new AcademiaSobeDesceDto(valendo, Array.Empty<AcademiaCessaoOpcaoDto>(), Array.Empty<AcademiaCessaoOpcaoDto>(), 0, 0, false, null);

        var meu = eu!.Value;
        var cedidos = _db.CessoesValendo().Select(c => c.PlayerId);
        var emprestados = _db.Emprestimos.Where(x => x.Status == EmprestimoStatus.Ativo).Select(x => x.PlayerId);
        var podeDescer = await _db.TeamRosters.AsNoTracking()
            .Where(r => r.TeamId == meu && r.Player.Age != null && r.Player.Age <= AcademiasRegras.IdadeMaximaDescida
                && r.Player.Overall <= AcademiasRegras.OverallMaximoDescida
                && !cedidos.Contains(r.PlayerId) && !emprestados.Contains(r.PlayerId))
            .OrderByDescending(r => r.Player.Overall).ThenBy(r => r.Player.Name)
            .Select(r => new AcademiaCessaoOpcaoDto(r.PlayerId, r.Player.Name, r.Player.Position.Name, r.Player.Age, r.Player.Overall))
            .ToListAsync(ct);
        var podeSubir = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.AcademiaId == academiaId && v.SaidaEm == null && !v.Complemento && !cedidos.Contains(v.PlayerId))
            .OrderByDescending(v => v.Jogador.Overall).ThenBy(v => v.Jogador.Name)
            .Select(v => new AcademiaCessaoOpcaoDto(v.PlayerId, v.Jogador.Name, v.Jogador.Position.Name, v.Jogador.Age, v.Jogador.Overall))
            .ToListAsync(ct);
        var descidas = valendo.Count(c => c.TimeId == meu && c.Tipo == TipoCessaoAcademia.Descida);
        var subidas = valendo.Count(c => c.TimeId == meu && c.Tipo == TipoCessaoAcademia.Subida);
        return new AcademiaSobeDesceDto(valendo, podeDescer, podeSubir,
            Math.Max(0, AcademiasRegras.DescidasPorSocio - descidas), Math.Max(0, AcademiasRegras.SubidasPorSocio - subidas),
            true, await TravadoAsync(meu, academia.TimeBaseId, ct));
    }

    public Task<string> DescerAsync(Guid academiaId, string? token, int playerId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            await FecharCessoesVencidasAsync(ct);
            var (academia, eu, conc) = await SocioAsync(academiaId, token, ct);
            if (await TravadoAsync(eu, academia.TimeBaseId, ct) is { } trava) throw new InvalidOperationException(trava);
            var j = await _db.TeamRosters.AsNoTracking().Where(r => r.TeamId == eu && r.PlayerId == playerId)
                .Select(r => new { r.Player.Name, r.Player.Age, r.Player.Overall }).FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Só desce jogador do elenco do seu clube.");
            if (j.Age is not int idade || idade > AcademiasRegras.IdadeMaximaDescida)
                throw new InvalidOperationException($"{j.Name}: só desce quem tem até {AcademiasRegras.IdadeMaximaDescida} anos.");
            if (j.Overall > AcademiasRegras.OverallMaximoDescida)
                throw new InvalidOperationException($"{j.Name}: só desce quem tem overall até {AcademiasRegras.OverallMaximoDescida}.");
            if (await _db.Emprestimos.AnyAsync(x => x.PlayerId == playerId && x.Status == EmprestimoStatus.Ativo, ct))
                throw new InvalidOperationException($"{j.Name} está emprestado: não desce.");
            if (await _db.AcademiaCessoes.AnyAsync(c => c.PlayerId == playerId && c.FimEm == null, ct))
                throw new InvalidOperationException($"{j.Name} já está no sobe e desce.");
            var minhas = await _db.CessoesValendo().CountAsync(c => c.TimeId == eu && c.Tipo == TipoCessaoAcademia.Descida, ct);
            if (minhas >= AcademiasRegras.DescidasPorSocio)
                throw new InvalidOperationException($"Cada sócio desce até {AcademiasRegras.DescidasPorSocio} jogadores: devolva um antes.");
            var agora = AgoraUtc;
            _db.AcademiaCessoes.Add(new AcademiaCessao
            {
                CessaoId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = playerId, TimeId = eu,
                Tipo = TipoCessaoAcademia.Descida, Temporada = await TemporadaAtualAsync(ct) ?? 0, InicioEm = agora
            });
            var clube = await _db.Teams.AsNoTracking().Where(t => t.TeamId == eu).Select(t => t.TeamName).FirstAsync(ct);
            AvisarOutroSocio(conc, eu, $"O {clube} desceu {j.Name} para a base da academia {academia.Nome}.", agora);
            return $"{j.Name} desceu para a base. Continua do {clube}; volta quando você quiser e, na virada, sozinho.";
        }, ct);

    public Task<string> SubirAsync(Guid academiaId, string? token, int playerId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            await FecharCessoesVencidasAsync(ct);
            var (academia, eu, conc) = await SocioAsync(academiaId, token, ct);
            if (await TravadoAsync(eu, academia.TimeBaseId, ct) is { } trava) throw new InvalidOperationException(trava);
            var v = await _db.AcademiaVinculos.AsNoTracking().Where(x => x.AcademiaId == academiaId && x.PlayerId == playerId && x.SaidaEm == null)
                .Select(x => new { x.Complemento, x.Jogador.Name }).FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Só sobe atleta desta academia.");
            if (v.Complemento) throw new InvalidOperationException($"{v.Name} é complemento: não sobe.");
            if (await _db.AcademiaCessoes.AnyAsync(c => c.PlayerId == playerId && c.FimEm == null, ct))
                throw new InvalidOperationException($"{v.Name} já está no sobe e desce.");
            var minhas = await _db.CessoesValendo().CountAsync(c => c.TimeId == eu && c.Tipo == TipoCessaoAcademia.Subida, ct);
            if (minhas >= AcademiasRegras.SubidasPorSocio)
                throw new InvalidOperationException($"Cada sócio sobe até {AcademiasRegras.SubidasPorSocio} atleta: devolva o que subiu antes.");
            var agora = AgoraUtc;
            _db.AcademiaCessoes.Add(new AcademiaCessao
            {
                CessaoId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = playerId, TimeId = eu,
                Tipo = TipoCessaoAcademia.Subida, Temporada = await TemporadaAtualAsync(ct) ?? 0, InicioEm = agora
            });
            var clube = await _db.Teams.AsNoTracking().Where(t => t.TeamId == eu).Select(t => t.TeamName).FirstAsync(ct);
            AvisarOutroSocio(conc, eu, $"O {clube} subiu {v.Name} da academia {academia.Nome} para o clube.", agora);
            return $"{v.Name} subiu para o {clube}: pode ser escalado em qualquer competição. Continua da academia; volta quando você quiser e, na virada, sozinho.";
        }, ct);

    public Task<string> DevolverAsync(Guid cessaoId, string? token, bool admin, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var c = await _db.AcademiaCessoes.Include(x => x.Jogador).Include(x => x.Academia)
                .FirstOrDefaultAsync(x => x.CessaoId == cessaoId && x.FimEm == null, ct)
                ?? throw new InvalidOperationException("Esse jogador já voltou.");
            if (!admin)
            {
                var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
                if (eu != c.TimeId) throw new UnauthorizedAccessException("Só o clube que subiu/desceu o jogador devolve.");
                if (await TravadoAsync(c.TimeId, c.Academia.TimeBaseId, ct) is { } trava) throw new InvalidOperationException(trava);
            }
            c.FimEm = AgoraUtc;
            c.MotivoFim = admin ? "ADMIN" : "VOLTOU";
            return c.Tipo == TipoCessaoAcademia.Descida
                ? $"{c.Jogador.Name} voltou da base para o clube."
                : $"{c.Jogador.Name} voltou para a academia {c.Academia.Nome}.";
        }, ct);

    // ── Divisão dos custos da dupla ─────────────────────────────────────────────────────────────

    private async Task<(Academia Academia, AcademiaConcessao Concessao)> DuplaAsync(Guid academiaId, CancellationToken ct)
    {
        var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        var conc = await _db.AcademiaConcessoes.FirstOrDefaultAsync(c => c.AcademiaId == academiaId && c.EncerradaEm == null, ct)
            ?? throw new InvalidOperationException("A academia não tem donos.");
        if (conc.ParceiroId is null) throw new InvalidOperationException("Sem parceiro: os custos são todos do administrador.");
        return (academia, conc);
    }

    private static string TextoDivisao(int pctAdmin, string adm, string par) => $"{adm} {pctAdmin}% · {par} {100 - pctAdmin}%";

    public Task<string> MudarDivisaoAsync(Guid academiaId, string? token, bool admin, int percentualAdministrador, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (percentualAdministrador is < 0 or > 100) throw new InvalidOperationException("A divisão vai de 0% a 100%.");
            var (academia, conc) = await DuplaAsync(academiaId, ct);
            var nomes = await _db.Teams.AsNoTracking().Where(t => t.TeamId == conc.AdministradorId || t.TeamId == conc.ParceiroId)
                .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
            var adm = nomes[conc.AdministradorId];
            var par = nomes[conc.ParceiroId!.Value];
            var nova = TextoDivisao(percentualAdministrador, adm, par);
            var agora = AgoraUtc;

            if (percentualAdministrador == conc.PercentualAdministrador)
            {
                conc.PercentualProposto = null; conc.PropostoPorId = null; conc.PropostoEm = null;
                return $"A divisão já é {nova}.";
            }

            Guid? eu = null;
            if (!admin)
            {
                eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
                if (eu != conc.AdministradorId && eu != conc.ParceiroId)
                    throw new UnauthorizedAccessException("Só os donos da academia mudam a divisão.");
            }
            // O outro sócio só passa a pagar mais se aceitar.
            var outroPagaMais = eu == conc.AdministradorId
                ? percentualAdministrador < conc.PercentualAdministrador
                : eu == conc.ParceiroId && percentualAdministrador > conc.PercentualAdministrador;

            if (outroPagaMais)
            {
                var outro = eu == conc.AdministradorId ? conc.ParceiroId!.Value : conc.AdministradorId;
                conc.PercentualProposto = percentualAdministrador;
                conc.PropostoPorId = eu;
                conc.PropostoEm = agora;
                AvisosDoTime.Criar(_db, outro, AvisosDoTime.Academia,
                    $"O {nomes[eu!.Value]} propôs mudar a divisão dos custos da academia {academia.Nome} para {nova}. Aceite ou recuse na Minha Academia.",
                    "/minha-academia", agora);
                return $"Proposta enviada: {nova}. Vale quando o {nomes[outro]} aceitar.";
            }

            conc.PercentualAdministrador = percentualAdministrador;
            conc.PercentualProposto = null; conc.PropostoPorId = null; conc.PropostoEm = null;
            foreach (var time in new[] { conc.AdministradorId, conc.ParceiroId!.Value }.Where(t => t != eu))
                AvisosDoTime.Criar(_db, time, AvisosDoTime.Academia,
                    $"A divisão dos custos da academia {academia.Nome} mudou para {nova}" + (admin ? " (CBFV)." : "."), "/minha-academia", agora);
            return $"Divisão mudada: {nova}.";
        }, ct);

    public Task<string> ResponderDivisaoAsync(Guid academiaId, string? token, bool aceita, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var (academia, conc) = await DuplaAsync(academiaId, ct);
            if (conc.PercentualProposto is not int proposta || conc.PropostoPorId is not Guid quem)
                throw new InvalidOperationException("Não há proposta de divisão.");
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            if (eu == quem || (eu != conc.AdministradorId && eu != conc.ParceiroId))
                throw new UnauthorizedAccessException("Quem responde é o outro sócio.");
            var nomes = await _db.Teams.AsNoTracking().Where(t => t.TeamId == conc.AdministradorId || t.TeamId == conc.ParceiroId)
                .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
            var nova = TextoDivisao(proposta, nomes[conc.AdministradorId], nomes[conc.ParceiroId!.Value]);
            if (aceita) conc.PercentualAdministrador = proposta;
            conc.PercentualProposto = null; conc.PropostoPorId = null; conc.PropostoEm = null;
            AvisosDoTime.Criar(_db, quem, AvisosDoTime.Academia,
                $"O {nomes[eu]} {(aceita ? "aceitou" : "recusou")} a divisão {nova} da academia {academia.Nome}.", "/minha-academia", AgoraUtc);
            return aceita ? $"Divisão aceita: {nova}." : "Proposta recusada: a divisão continua como estava.";
        }, ct);

    public Task<string> QuitarDividaAsync(Guid academiaId, string? token, bool admin, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var cobrancas = await _db.AcademiaCobrancas
                .Where(c => c.AcademiaId == academiaId && c.Tipo == TipoManutencao && c.ValorNaoPago > 0)
                .OrderBy(c => c.Temporada).ToListAsync(ct);
            var cids = cobrancas.Where(x => x.ConcessaoId != null).Select(x => x.ConcessaoId!.Value).Distinct().ToList();
            var concessoes = await _db.AcademiaConcessoes.Where(c => cids.Contains(c.ConcessaoId)).ToDictionaryAsync(c => c.ConcessaoId, ct);
            if (cobrancas.Count == 0) throw new InvalidOperationException("Não há manutenção em aberto.");
            if (!admin)
            {
                var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
                cobrancas = cobrancas.Where(c => c.ConcessaoId is Guid id && concessoes.TryGetValue(id, out var x)
                    && (x.AdministradorId == eu || x.ParceiroId == eu)).ToList();
                if (cobrancas.Count == 0) throw new UnauthorizedAccessException("Só os clubes da concessão que deve quitam a dívida.");
            }

            // Plano: caixa da academia primeiro; o resto, os clubes da concessão que deve, pela contribuição. Tudo ou nada.
            // Dívida de concessão que já não vale fica com quem devia: o caixa da academia (que sustenta os donos de agora) não entra.
            var ativa = await TemporadaAtualAsync(ct) is int temporadaAtual
                ? await AcademiaReceitas.ConcessaoAtivaAsync(_db, academiaId, temporadaAtual, ct)
                : null;
            var saldo = Math.Max(0m, academia.Saldo);
            var plano = new List<(AcademiaCobranca Cobranca, decimal DaAcademia, List<(Guid TeamId, decimal Parte)> Clubes)>();
            var porClube = new Dictionary<Guid, decimal>();
            var caixaDosClubes = new Dictionary<Guid, decimal>();
            async Task<decimal> DisponivelAsync(Guid teamId)
            {
                if (!caixaDosClubes.TryGetValue(teamId, out var v))
                {
                    var t = await _db.Teams.AsNoTracking().FirstAsync(x => x.TeamId == teamId, ct);
                    caixaDosClubes[teamId] = v = Math.Max(0m, t.Budget - t.BudgetBlocked);
                }
                return v;
            }
            foreach (var c in cobrancas)
            {
                var daConcessaoAtual = c.ConcessaoId is null || c.ConcessaoId == ativa?.ConcessaoId;
                var daAcademia = daConcessaoAtual ? Math.Min(c.ValorNaoPago, saldo) : 0m;
                saldo -= daAcademia;
                var falta = c.ValorNaoPago - daAcademia;
                var clubes = new List<(Guid, decimal)>();
                if (falta > 0)
                {
                    if (c.ConcessaoId is not Guid cid || !concessoes.TryGetValue(cid, out var conc))
                        throw new InvalidOperationException(daConcessaoAtual
                            ? $"A manutenção de {c.Temporada} não tem clubes para completar e o caixa da academia não cobre."
                            : $"A manutenção de {c.Temporada} é de uma concessão antiga sem clubes registrados: perdoe ou ajuste à mão.");
                    // Cada dono paga a sua parte; o que um não tiver, o outro cobre (se tiver).
                    var dispA = await DisponivelAsync(conc.AdministradorId) - porClube.GetValueOrDefault(conc.AdministradorId);
                    var dispP = conc.ParceiroId is Guid pp ? await DisponivelAsync(pp) - porClube.GetValueOrDefault(pp) : 0m;
                    var (doAdmin, doParceiro, naoPago) = AcademiasRegras.DividirComAjuda(falta, conc.PercentualAdministrador, conc.ParceiroId is not null, dispA, dispP);
                    if (naoPago > 0)
                        throw new InvalidOperationException($"Os donos juntos não têm {Mi(falta)} disponíveis para a manutenção de {c.Temporada}.");
                    if (doAdmin > 0) clubes.Add((conc.AdministradorId, doAdmin));
                    if (conc.ParceiroId is Guid p && doParceiro > 0) clubes.Add((p, doParceiro));
                    foreach (var (time, parte) in clubes) porClube[time] = porClube.GetValueOrDefault(time) + parte;
                }
                plano.Add((c, daAcademia, clubes));
            }
            var idsClubes = porClube.Keys.ToList();
            var times = await _db.Teams.Where(t => idsClubes.Contains(t.TeamId)).ToDictionaryAsync(t => t.TeamId, ct);
            foreach (var (teamId, parte) in porClube)
            {
                var time = times[teamId];
                if (time.Budget - time.BudgetBlocked < parte)
                    throw new InvalidOperationException($"O {time.TeamName} não tem {Mi(parte)} disponíveis para a parte dele da dívida.");
            }

            var agora = AgoraUtc;
            var total = 0m;
            foreach (var (c, daAcademia, clubes) in plano)
            {
                var texto = $"Quitação da manutenção {c.Temporada} da academia {academia.Nome}";
                AcademiaReceitas.Movimentar(_db, academia, -daAcademia, AcademiaReceitas.OrigemManutencao, $"{texto}: {Mi(c.ValorNaoPago)}", agora, c.Temporada);
                foreach (var (teamId, parte) in clubes)
                {
                    var time = times[teamId];
                    time.Budget = decimal.Round(time.Budget - parte, 2, MidpointRounding.AwayFromZero);
                    ExtratoCaixa.Lancar(_db, teamId, -parte, ExtratoCaixa.AcademiaManutencao, texto, agora);
                }
                c.PagoPelaAcademia += daAcademia;
                c.PagoPelosClubes += clubes.Sum(x => x.Parte);
                c.ValorQuitado += c.ValorNaoPago;
                total += c.ValorNaoPago;
                c.ValorNaoPago = 0;
                c.QuitadaEm = agora;
                if (c.ConcessaoId is Guid cid && concessoes.TryGetValue(cid, out var conc))
                    Avisar(conc, $"Academia {academia.Nome}: manutenção de {c.Temporada} quitada ({Mi(c.ValorQuitado)}).", agora);
            }
            var daAcademiaTotal = plano.Sum(p => p.DaAcademia);
            return $"Dívida de {Mi(total)} quitada: {Mi(daAcademiaTotal)} do caixa da academia" + (total > daAcademiaTotal ? $", {Mi(total - daAcademiaTotal)} dos clubes." : ".");
        }, ct);

    public Task PerdoarDividaAsync(Guid academiaId, string motivo, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new InvalidOperationException("Diga o motivo do perdão.");
            var academia = await _db.Academias.AsNoTracking().FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var cobrancas = await _db.AcademiaCobrancas
                .Where(c => c.AcademiaId == academiaId && c.Tipo == TipoManutencao && c.ValorNaoPago > 0).ToListAsync(ct);
            if (cobrancas.Count == 0) throw new InvalidOperationException("Não há manutenção em aberto.");
            var agora = AgoraUtc;
            foreach (var c in cobrancas)
            {
                c.ValorPerdoado += c.ValorNaoPago;
                c.ValorNaoPago = 0;
                c.QuitadaEm = agora;
                c.Observacao = Curto($"Perdoada pela CBFV: {motivo}", 300);
                var conc = c.ConcessaoId is Guid id ? await _db.AcademiaConcessoes.AsNoTracking().FirstOrDefaultAsync(x => x.ConcessaoId == id, ct) : null;
                Avisar(conc, $"Academia {academia.Nome}: a CBFV perdoou a manutenção de {c.Temporada} em aberto ({Mi(c.ValorPerdoado)}).", agora);
            }
        }, ct);

    // ── Revenda da concessão (Art. 65) ──────────────────────────────────────────

    public Task<string> TransferirConcessaoAsync(Guid concessaoId, Guid novoAdministradorId, Guid? novoParceiroId, int percentualAdministrador,
        decimal preco, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var t = await TemporadaObrigatoriaAsync(ct);
            var antiga = await _db.AcademiaConcessoes.Include(c => c.Academia).Include(c => c.Administrador).Include(c => c.Parceiro)
                .FirstOrDefaultAsync(c => c.ConcessaoId == concessaoId && c.EncerradaEm == null, ct)
                ?? throw new KeyNotFoundException("Concessão ativa não encontrada.");
            if (antiga.TemporadaFim < t) throw new InvalidOperationException("Esta concessão já terminou.");
            preco = decimal.Round(preco, 0, MidpointRounding.AwayFromZero);
            if (preco < 0) throw new InvalidOperationException("O preço não pode ser negativo.");
            if (novoParceiroId == novoAdministradorId) throw new InvalidOperationException("O parceiro tem que ser outro clube.");
            if (novoParceiroId is not null && percentualAdministrador is < 0 or > 100)
                throw new InvalidOperationException("A parte de cada clube vai de 0% a 100%.");
            var pct = novoParceiroId is null ? 100 : percentualAdministrador;
            if (antiga.AdministradorId == novoAdministradorId && antiga.ParceiroId == novoParceiroId && antiga.PercentualAdministrador == pct)
                throw new InvalidOperationException("Os donos novos são os mesmos de agora.");

            var novos = await _db.Teams.SemBase().Where(x => x.TeamId == novoAdministradorId || x.TeamId == novoParceiroId).ToDictionaryAsync(x => x.TeamId, ct);
            if (!novos.ContainsKey(novoAdministradorId) || (novoParceiroId is Guid np && !novos.ContainsKey(np)))
                throw new InvalidOperationException("Clube não encontrado.");

            // Os dois clubes da dupla administram: cada clube está em uma academia só por vez.
            bool Ativa(AcademiaConcessao c) => c.EncerradaEm == null && c.TemporadaInicio <= t && c.TemporadaFim >= t && c.ConcessaoId != antiga.ConcessaoId;
            var outras = (await _db.AcademiaConcessoes.AsNoTracking()
                .Where(c => c.EncerradaEm == null && c.TemporadaFim >= t && c.ConcessaoId != antiga.ConcessaoId).ToListAsync(ct)).Where(Ativa).ToList();
            if (outras.Any(c => c.AdministradorId == novoAdministradorId || c.ParceiroId == novoAdministradorId))
                throw new InvalidOperationException($"O {novos[novoAdministradorId].TeamName} já administra outra academia.");
            if (novoParceiroId is Guid parc && outras.Any(c => c.AdministradorId == parc || c.ParceiroId == parc))
                throw new InvalidOperationException($"O {novos[parc].TeamName} já administra outra academia.");

            // Capacidade financeira (Art. 65): o preço + uma manutenção da categoria, cada um na sua parte.
            var manutencao = AcademiasRegras.Da(antiga.Academia.Categoria).Manutencao;
            var (precoAdmin, precoParceiro) = AcademiasRegras.Dividir(preco, pct, novoParceiroId is not null);
            var (manAdmin, manParceiro) = AcademiasRegras.Dividir(manutencao, pct, novoParceiroId is not null);
            foreach (var (teamId, paga, exigido) in new[] { (novoAdministradorId, precoAdmin, precoAdmin + manAdmin),
                         (novoParceiroId ?? Guid.Empty, precoParceiro, precoParceiro + manParceiro) })
            {
                if (teamId == Guid.Empty) continue;
                var time = novos[teamId];
                if (time.Budget - time.BudgetBlocked < exigido)
                    throw new InvalidOperationException($"O {time.TeamName} precisa de {Mi(exigido)} disponíveis (parte do preço + parte de uma manutenção) e não tem.");
            }

            var agora = AgoraUtc;
            var nomesNovos = novoParceiroId is Guid p2 ? $"{novos[novoAdministradorId].TeamName} + {novos[p2].TeamName}" : novos[novoAdministradorId].TeamName;
            var nomesAntigos = antiga.Parceiro is null ? antiga.Administrador.TeamName : $"{antiga.Administrador.TeamName} + {antiga.Parceiro.TeamName}";
            var texto = $"Revenda da concessão da academia {antiga.Academia.Nome} ({nomesAntigos} → {nomesNovos})";
            if (preco > 0)
            {
                foreach (var (teamId, parte) in new[] { (novoAdministradorId, precoAdmin), (novoParceiroId ?? Guid.Empty, precoParceiro) })
                {
                    if (teamId == Guid.Empty || parte <= 0) continue;
                    novos[teamId].Budget = decimal.Round(novos[teamId].Budget - parte, 2, MidpointRounding.AwayFromZero);
                    ExtratoCaixa.Lancar(_db, teamId, -parte, ExtratoCaixa.AcademiaRevenda, texto, agora);
                }
                var (recAdmin, recParceiro) = AcademiasRegras.Dividir(preco, antiga.PercentualAdministrador, antiga.ParceiroId is not null);
                foreach (var (teamId, parte) in new[] { (antiga.AdministradorId, recAdmin), (antiga.ParceiroId ?? Guid.Empty, recParceiro) })
                {
                    if (teamId == Guid.Empty || parte <= 0) continue;
                    var time = novos.TryGetValue(teamId, out var ja) ? ja : await _db.Teams.FirstAsync(x => x.TeamId == teamId, ct);
                    time.Budget = decimal.Round(time.Budget + parte, 2, MidpointRounding.AwayFromZero);
                    ExtratoCaixa.Lancar(_db, teamId, parte, ExtratoCaixa.AcademiaRevenda, texto, agora);
                }
            }

            antiga.EncerradaEm = agora;
            antiga.MotivoEncerramento = Curto($"Revendida a {nomesNovos} por {Mi(preco)} (Art. 65)", 200);
            var nova = new AcademiaConcessao
            {
                ConcessaoId = Guid.NewGuid(), AcademiaId = antiga.AcademiaId, AdministradorId = novoAdministradorId, ParceiroId = novoParceiroId,
                PercentualAdministrador = pct, TemporadaInicio = t, TemporadaFim = antiga.TemporadaFim,
                ValorLance = preco, ValorPago = preco, DescontoPercentual = 0, LeilaoId = null, CriadaEm = agora, RevendaDeId = antiga.ConcessaoId
            };
            _db.AcademiaConcessoes.Add(nova);

            Avisar(antiga, $"A concessão da academia {antiga.Academia.Nome} foi revendida a {nomesNovos}" + (preco > 0 ? $" por {Mi(preco)}." : "."), agora);
            Avisar(nova, $"Você assumiu a academia {antiga.Academia.Nome} ({AcademiasRegras.Ate(nova.TemporadaFim)})" + (preco > 0 ? $" ({Mi(preco)} pagos a {nomesAntigos})." : "."), agora);
            return $"Concessão da academia {antiga.Academia.Nome} passou para {nomesNovos} ({AcademiasRegras.Ate(nova.TemporadaFim)})"
                   + (preco > 0 ? $"; {Mi(preco)} foram de {nomesNovos} para {nomesAntigos}." : ".");
        }, ct);
}
