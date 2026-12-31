using System.Data;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>CBFV Academy System, fase 1 (regras em <see cref="AcademiasRegras"/>; receitas em <see cref="AcademiaReceitas"/>).</summary>
public class AcademiaService : IAcademiaService
{
    private const string TipoManutencao = "MANUTENCAO";
    private const string TipoImposto = "IMPOSTO";

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public AcademiaService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    private DateTime AgoraUtc => _time.GetUtcNow().UtcDateTime;
    private static string Mi(decimal v) => AcademiaReceitas.Mi(v);

    public async Task<int?> TemporadaAtualAsync(CancellationToken ct) =>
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
                AcademiaLeiloesAoVivo.Avisar();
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

    // ── Leitura ────────────────────────────────────────────────────────────────

    private async Task<Dictionary<Guid, AcademiaConcessaoDto>> ConcessoesAtivasAsync(int? temporada, CancellationToken ct)
    {
        if (temporada is not int t) return new();
        var lista = await ConcessoesQuery(c => c.EncerradaEm == null && c.TemporadaInicio <= t && c.TemporadaFim >= t)
            .ToListAsync(ct);
        return lista.GroupBy(c => c.AcademiaId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Dto.TemporadaInicio).First().Dto);
    }

    private sealed record ConcessaoLinha(Guid AcademiaId, AcademiaConcessaoDto Dto);

    private IQueryable<ConcessaoLinha> ConcessoesQuery(System.Linq.Expressions.Expression<Func<AcademiaConcessao, bool>> filtro) =>
        _db.AcademiaConcessoes.AsNoTracking().Where(filtro).Select(c => new ConcessaoLinha(c.AcademiaId, new AcademiaConcessaoDto(
            c.ConcessaoId, c.AdministradorId, c.Administrador.TeamName, c.ParceiroId, c.Parceiro != null ? c.Parceiro.TeamName : null,
            c.PercentualAdministrador, c.TemporadaInicio, c.TemporadaFim, c.ValorLance, c.ValorPago, c.DescontoPercentual,
            c.EncerradaEm, c.MotivoEncerramento, c.PercentualProposto, c.PropostoPorId)));

    /// <summary>Temporadas seguidas com manutenção em aberto da concessão ATUAL de cada academia (dívida antiga fica com quem devia).</summary>
    private async Task<Dictionary<Guid, int>> TemporadasInadimplentesAsync(Dictionary<Guid, AcademiaConcessaoDto> concessoes, CancellationToken ct)
    {
        var ids = concessoes.Values.Select(c => (Guid?)c.ConcessaoId).ToList();
        var cobrancas = await _db.AcademiaCobrancas.AsNoTracking()
            .Where(c => c.Tipo == TipoManutencao && ids.Contains(c.ConcessaoId))
            .Select(c => new { c.AcademiaId, c.Temporada, c.ValorNaoPago })
            .ToListAsync(ct);
        return cobrancas.GroupBy(c => c.AcademiaId).ToDictionary(g => g.Key, g =>
        {
            // Temporadas seguidas (da mais recente para trás) com manutenção não paga.
            var n = 0;
            foreach (var c in g.OrderByDescending(c => c.Temporada))
            {
                if (c.ValorNaoPago <= 0) break;
                n++;
            }
            return n;
        });
    }

    public async Task<IReadOnlyList<AcademiaResumoDto>> ListarAsync(string? token, bool principal, CancellationToken ct)
    {
        var temporada = await TemporadaAtualAsync(ct);
        var meuTime = await _db.TimeIdPorTokenAsync(token, ct);
        var academias = await _db.Academias.AsNoTracking()
            .OrderByDescending(a => a.Categoria).ThenBy(a => a.Nome)
            .Select(a => new
            {
                a.AcademiaId, a.Nome, a.Categoria, a.TimeBaseId, TimeBase = a.TimeBase.TeamName, a.Vagas, a.Saldo,
                a.TreinadorBaseId, TreinadorBase = a.TreinadorBase == null ? null : a.TreinadorBase.Nome,
                a.AuxiliarBaseId, AuxiliarBase = a.AuxiliarBase == null ? null : a.AuxiliarBase.Nome,
                Atletas = a.Vinculos.Count(v => v.SaidaEm == null && !v.Complemento),
                Complementos = a.Vinculos.Count(v => v.SaidaEm == null && v.Complemento)
            })
            .ToListAsync(ct);
        var concessoes = await ConcessoesAtivasAsync(temporada, ct);
        var leiloes = await _db.AcademiaLeiloes.AsNoTracking()
            .Where(l => l.Status == StatusLeilaoAcademia.Aberto)
            .Select(l => new { l.AcademiaId, Dto = new AcademiaLeilaoResumoDto(l.LeilaoId, l.Temporada, l.Status, l.AbertoEm, l.Lances.Count, l.Resultado) })
            .ToListAsync(ct);
        var inadimplencia = await TemporadasInadimplentesAsync(concessoes, ct);

        return academias.Select(a =>
        {
            var concessao = concessoes.GetValueOrDefault(a.AcademiaId);
            var souDono = meuTime is Guid eu && concessao is not null && (concessao.AdministradorId == eu || concessao.ParceiroId == eu);
            return new AcademiaResumoDto(a.AcademiaId, a.Nome, a.Categoria, a.TimeBaseId, a.TimeBase, a.Vagas, a.Atletas, a.Complementos,
                principal || souDono ? a.Saldo : null, concessao, leiloes.FirstOrDefault(l => l.AcademiaId == a.AcademiaId)?.Dto,
                souDono, inadimplencia.GetValueOrDefault(a.AcademiaId), a.TreinadorBaseId, a.TreinadorBase, a.AuxiliarBaseId, a.AuxiliarBase);
        }).ToList();
    }

    public async Task<AcademiaDetalheDto?> DetalheAsync(Guid academiaId, string? token, bool principal, CancellationToken ct)
    {
        var resumo = (await ListarAsync(token, principal, ct)).FirstOrDefault(a => a.AcademiaId == academiaId);
        if (resumo is null) return null;

        var vinculos = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.AcademiaId == academiaId)
            .OrderBy(v => v.Complemento).ThenByDescending(v => v.Jogador.Overall).ThenBy(v => v.Jogador.Name)
            .Select(v => new AcademiaAtletaDto(v.VinculoId, v.PlayerId, v.Jogador.PlayerGuid, v.Jogador.Name,
                v.Jogador.Position.Name, v.Jogador.Age, v.Jogador.Overall, v.Complemento,
                v.TemporadaEntrada, v.EntradaEm, v.SaidaEm, v.MotivoSaida,
                v.Jogador.CurrentTeamId != null ? _db.Teams.Where(t => t.TeamId == v.Jogador.CurrentTeamId).Select(t => t.TeamName).FirstOrDefault() : null))
            .ToListAsync(ct);

        var podeVerCaixa = resumo.Saldo is not null;
        var extrato = podeVerCaixa
            ? await _db.AcademiaMovimentos.AsNoTracking().Where(m => m.AcademiaId == academiaId)
                .OrderByDescending(m => m.DataUtc).Take(200)
                .Select(m => new AcademiaMovimentoDto(m.DataUtc, m.Valor, m.Origem, m.Descricao)).ToListAsync(ct)
            : null;
        var cobrancas = podeVerCaixa
            ? await _db.AcademiaCobrancas.AsNoTracking().Where(c => c.AcademiaId == academiaId)
                .OrderByDescending(c => c.Temporada).ThenBy(c => c.Tipo)
                .Select(c => new AcademiaCobrancaDto(c.Temporada, c.Tipo, c.Valor, c.PagoPelaAcademia, c.PagoPelosClubes, c.ValorNaoPago, c.CobradaEm,
                    c.ValorQuitado, c.ValorPerdoado, c.QuitadaEm, c.Observacao, c.ConcessaoId))
                .ToListAsync(ct)
            : null;
        var concessoes = (await ConcessoesQuery(c => c.AcademiaId == academiaId).ToListAsync(ct))
            .Select(c => c.Dto).OrderByDescending(c => c.TemporadaInicio).ToList();

        return new AcademiaDetalheDto(resumo,
            vinculos.Where(v => v.SaidaEm is null).ToList(),
            vinculos.Where(v => v.SaidaEm is not null).OrderByDescending(v => v.SaidaEm).ToList(),
            extrato, cobrancas, concessoes);
    }

    public async Task<MinhaAcademiaDto?> MinhaAcademiaAsync(string? token, Guid? academiaId, bool admin, bool principal, CancellationToken ct)
    {
        var id = admin && academiaId is not null
            ? academiaId
            : await _db.TimeIdPorTokenAsync(token, ct) is Guid clube ? await _db.AcademiaDoClubeAsync(clube, ct) : null;
        if (id is null) return null;
        var detalhe = await DetalheAsync(id.Value, token, principal, ct);
        if (detalhe is null) return null;
        var timeBase = detalhe.Resumo.TimeBaseId;

        if (await LigaBaseDoTimeAsync(timeBase, ct) is not { } liga)
            return new MinhaAcademiaDto(detalhe, null, null, Array.Empty<MinhaAcademiaJogoDto>(), new Dictionary<int, MinhaAcademiaNumerosDto>());

        var linha = await TabelaDoTimeAsync(liga.LigaId, timeBase, ct);

        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Rodada.LigaId == liga.LigaId && (p.TimeCasaId == timeBase || p.TimeForaId == timeBase))
            .OrderBy(p => p.Rodada.Numero).ThenBy(p => p.DataHora)
            .Select(p => new MinhaAcademiaJogoDto(p.Rodada.Numero, p.DataHora, p.TimeCasaId == timeBase,
                p.TimeCasaId == timeBase ? p.TimeFora.TeamName : p.TimeCasa.TeamName,
                p.TimeCasaId == timeBase ? p.GolsCasa : p.GolsFora,
                p.TimeCasaId == timeBase ? p.GolsFora : p.GolsCasa,
                p.Status == PartidaStatus.Encerrada))
            .ToListAsync(ct);

        var numeros = await NumerosNaLigaAsync(liga.LigaId, detalhe.Atletas.Select(a => a.PlayerId).ToList(), ct);
        return new MinhaAcademiaDto(detalhe, liga.Nome, linha, jogos, numeros);
    }

    private sealed record LigaBaseLinha(Guid LigaId, string Nome, string? Formacao);

    /// <summary>Liga de Base mais recente em que o time da academia está.</summary>
    private Task<LigaBaseLinha?> LigaBaseDoTimeAsync(Guid timeBase, CancellationToken ct) =>
        _db.Ligas.AsNoTracking()
            .Where(l => l.Divisao == Divisao.Base && l.Tipo == TipoCompetition.Liga
                        && (l.Times.Any(t => t.TimeId == timeBase) || l.Classificacoes.Any(c => c.TimeId == timeBase)))
            .OrderByDescending(l => l.Temporada).ThenByDescending(l => l.CriadoEm)
            .Select(l => new LigaBaseLinha(l.LigaId, l.Nome,
                l.Times.Where(t => t.TimeId == timeBase).Select(t => t.Formacao).FirstOrDefault()))
            .FirstOrDefaultAsync(ct);

    private async Task<MinhaAcademiaTabelaDto?> TabelaDoTimeAsync(Guid ligaId, Guid timeBase, CancellationToken ct)
    {
        var tabela = await _db.LigaClassificacoes.AsNoTracking()
            .Where(c => c.LigaId == ligaId && c.Grupo == null)
            .Select(c => new { c.TimeId, c.Posicao, c.Pontos, c.Jogos, c.Vitorias, c.Empates, c.Derrotas, c.GolsPro, c.GolsContra })
            .ToListAsync(ct);
        var minha = tabela.FirstOrDefault(c => c.TimeId == timeBase);
        return minha is null ? null : new MinhaAcademiaTabelaDto(minha.Posicao, tabela.Count, minha.Pontos, minha.Jogos, minha.Vitorias,
            minha.Empates, minha.Derrotas, minha.GolsPro, minha.GolsContra);
    }

    /// <summary>Jogos, gols, assistências e média de cada jogador nesta Liga de Base.</summary>
    private async Task<Dictionary<int, MinhaAcademiaNumerosDto>> NumerosNaLigaAsync(Guid ligaId, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => ids.Contains(n.JogadorId) && n.Partida.Rodada.LigaId == ligaId && n.Partida.Status == PartidaStatus.Encerrada)
            .GroupBy(n => n.JogadorId)
            .Select(g => new { g.Key, Jogos = g.Count(), Media = g.Average(n => n.Nota) })
            .ToListAsync(ct);
        var stats = await _db.LigaEstatisticasJogadores.AsNoTracking()
            .Where(e => e.JogadorId != null && ids.Contains(e.JogadorId.Value) && e.Partida.Rodada.LigaId == ligaId)
            .GroupBy(e => e.JogadorId!.Value)
            .Select(g => new { g.Key, Gols = g.Sum(e => e.Gols ?? 0), Assist = g.Sum(e => e.Assistencias ?? 0) })
            .ToListAsync(ct);
        return ids.ToDictionary(pid => pid, pid =>
        {
            var n = notas.FirstOrDefault(x => x.Key == pid);
            var s = stats.FirstOrDefault(x => x.Key == pid);
            return new MinhaAcademiaNumerosDto(n?.Jogos ?? 0, s?.Gols ?? 0, s?.Assist ?? 0, n is null ? null : Math.Round(n.Media, 2));
        });
    }

    public Task<Guid?> AcademiaDoTimeAsync(Guid teamId, CancellationToken ct) => AcademiaDoTimeBase.AcademiaDoTimeAsync(_db, teamId, ct);

    public async Task<AcademiaPaginaDto?> PaginaAsync(Guid id, string? token, CancellationToken ct)
    {
        var academiaId = await _db.Academias.AsNoTracking()
            .Where(a => a.AcademiaId == id || a.TimeBaseId == id)
            .Select(a => (Guid?)a.AcademiaId)
            .FirstOrDefaultAsync(ct);
        if (academiaId is null) return null;
        // Sem token e sem principal: caixa, extrato e cobranças nem são lidos.
        var detalhe = await DetalheAsync(academiaId.Value, null, principal: false, ct);
        if (detalhe is null) return null;
        var resumo = detalhe.Resumo;

        var eu = await _db.TimeIdPorTokenAsync(token, ct);
        var donosIds = new[] { resumo.Concessao?.AdministradorId, resumo.Concessao?.ParceiroId }.OfType<Guid>().ToList();
        var tecnicos = await _db.Teams.AsNoTracking().Where(t => donosIds.Contains(t.TeamId))
            .Select(t => new AcademiaPaginaDonoDto(t.TeamId, t.TeamName, t.OwnerName))
            .ToListAsync(ct);
        var donos = donosIds.Select(d => tecnicos.First(t => t.TimeId == d)).ToList();
        var souDono = eu is Guid meu && donosIds.Contains(meu);
        var mercadoAberto = !((await _db.TransferConfigs.AsNoTracking().FirstOrDefaultAsync(ct)) ?? TransferConfig.Default()).MercadoFechado;

        // Sobe e desce valendo: quem subiu continua da academia; quem desceu só joga por ela.
        var cessoes = await _db.CessoesValendo().AsNoTracking()
            .Where(c => c.AcademiaId == resumo.AcademiaId)
            .Select(c => new { c.PlayerId, c.Tipo, Clube = c.Time.TeamName })
            .ToListAsync(ct);
        var vinculos = detalhe.Atletas.ToDictionary(a => a.PlayerId);
        var ids = vinculos.Keys.Concat(cessoes.Select(c => c.PlayerId)).Distinct().ToList();
        var jogadores = await _db.Players.AsNoTracking().Include(p => p.Position)
            .Where(p => ids.Contains(p.PlayerId)).ToListAsync(ct);

        var minhas = eu is Guid comprador
            ? await _db.AcademiaPropostas.AsNoTracking()
                .Where(p => p.CompradorId == comprador && p.AcademiaId == resumo.AcademiaId && p.Status == StatusPropostaAcademia.Pendente)
                .Select(p => new { p.PlayerId, Dto = new AcademiaPaginaPropostaDto(p.PropostaId, p.Valor) })
                .ToListAsync(ct)
            : new();

        var liga = await LigaBaseDoTimeAsync(resumo.TimeBaseId, ct);
        var tabela = liga is null ? null : await TabelaDoTimeAsync(liga.LigaId, resumo.TimeBaseId, ct);
        var numeros = liga is null ? new() : await NumerosNaLigaAsync(liga.LigaId, ids, ct);

        var elenco = jogadores.Select(p =>
        {
            var vinculo = vinculos.GetValueOrDefault(p.PlayerId);
            var cessao = cessoes.FirstOrDefault(c => c.PlayerId == p.PlayerId);
            var valor = AcademiaReceitas.ValorNoSite(_db, p);
            return new AcademiaPaginaJogadorDto(p.PlayerId, p.Name, p.Position.Name, p.PositionId, p.Age, p.Overall,
                vinculo?.Complemento == true,
                cessao?.Tipo == TipoCessaoAcademia.Subida ? cessao.Clube : null,
                cessao?.Tipo == TipoCessaoAcademia.Descida ? cessao.Clube : null,
                valor,
                decimal.Round(valor * AcademiasRegras.PercentualMinimoProposta, 0, MidpointRounding.AwayFromZero),
                AceitaProposta: vinculo is { Complemento: false } && mercadoAberto && valor > 0,
                minhas.FirstOrDefault(m => m.PlayerId == p.PlayerId)?.Dto,
                numeros.GetValueOrDefault(p.PlayerId) ?? new MinhaAcademiaNumerosDto(0, 0, 0, null));
        }).ToList();

        return new AcademiaPaginaDto(resumo.AcademiaId, resumo.Nome, resumo.Categoria, resumo.TimeBaseId, resumo.TimeBase,
            resumo.Vagas, resumo.Atletas, resumo.Complementos, donos, resumo.Concessao?.TemporadaInicio,
            resumo.TreinadorBase, resumo.AuxiliarBase, resumo.LeilaoAberto is not null, mercadoAberto,
            TenhoClube: eu is not null, souDono, elenco.Where(j => j.DesceuDe is null).Sum(j => j.Valor),
            liga?.LigaId, liga?.Nome, liga?.Formacao, tabela, elenco, detalhe.Saidas);
    }

    // ── Admin: cadastro e elenco ─────────────────────────────────────────────────

    public async Task<int> CriarPadraoAsync(CancellationToken ct)
    {
        var base_ = await _db.Teams.Where(t => t.EhBase).Select(t => new { t.TeamId, t.TeamName }).ToListAsync(ct);
        var existentes = await _db.Academias.Select(a => a.TimeBaseId).ToListAsync(ct);
        var criadas = 0;
        foreach (var (nome, categoria, nomesDoTime) in AcademiasRegras.Padrao)
        {
            var time = base_.FirstOrDefault(t => nomesDoTime.Any(n => TextoBusca.Normalizar(n) == TextoBusca.Normalizar(t.TeamName)));
            if (time is null || existentes.Contains(time.TeamId)) continue;
            var regras = AcademiasRegras.Da(categoria);
            _db.Academias.Add(new Academia
            {
                AcademiaId = Guid.NewGuid(), Nome = nome, Categoria = categoria, TimeBaseId = time.TeamId,
                Vagas = regras.Vagas, PdBase = regras.PdBase, CriadaEm = AgoraUtc
            });
            criadas++;
        }
        await _db.SaveChangesAsync(ct);
        return criadas;
    }

    public async Task SalvarAsync(Guid academiaId, string nome, CategoriaAcademia categoria, int vagas, CancellationToken ct)
    {
        var a = await _db.Academias.FirstOrDefaultAsync(x => x.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        if (string.IsNullOrWhiteSpace(nome)) throw new InvalidOperationException("Informe o nome.");
        if (vagas < 1 || vagas > 40) throw new InvalidOperationException("Vagas entre 1 e 40.");
        var ocupadas = await _db.AcademiaVinculos.CountAsync(v => v.AcademiaId == academiaId && v.SaidaEm == null && !v.Complemento, ct);
        if (vagas < ocupadas) throw new InvalidOperationException($"A academia já tem {ocupadas} atletas: tire alguém antes de diminuir as vagas.");
        a.Nome = nome.Trim();
        if (a.Categoria != categoria) a.PdBase = AcademiasRegras.Da(categoria).PdBase;
        a.Categoria = categoria;
        a.Vagas = vagas;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AcademiaCandidatoDto>> CandidatosAsync(Guid academiaId, string? busca, CancellationToken ct)
    {
        var academia = await _db.Academias.AsNoTracking().FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");

        // Elenco do time na Liga de Base mais recente.
        var ligaBase = await _db.LigaBaseJogadores.AsNoTracking()
            .Where(j => j.TimeId == academia.TimeBaseId)
            .OrderByDescending(j => j.Liga.CriadoEm)
            .Select(j => (Guid?)j.LigaId)
            .FirstOrDefaultAsync(ct);
        var doElenco = ligaBase is Guid ligaId
            ? await _db.LigaBaseJogadores.AsNoTracking().Where(j => j.LigaId == ligaId && j.TimeId == academia.TimeBaseId)
                .Select(j => j.PlayerId).ToListAsync(ct)
            : new List<int>();

        var q = _db.Players.AsNoTracking().Where(p => p.CurrentTeamId == null && !p.TeamRosters.Any() && p.InativoEm == null);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            q = q.Where(p => EF.Functions.ILike(EF.Functions.Unaccent(p.Name), EF.Functions.Unaccent(termo)))
                 .Where(p => p.Age >= AcademiasRegras.IdadeMinima && p.Age <= AcademiasRegras.IdadeMaximaComplemento);
        }
        else
        {
            q = q.Where(p => doElenco.Contains(p.PlayerId));
        }

        var jogadores = await q
            .OrderByDescending(p => p.Overall).ThenBy(p => p.Name)
            .Take(60)
            .Select(p => new
            {
                p.PlayerId, p.Name, Posicao = p.Position.Name, p.Age, p.Overall,
                Academia = _db.AcademiaVinculos.Where(v => v.PlayerId == p.PlayerId && v.SaidaEm == null).Select(v => v.Academia.Nome).FirstOrDefault()
            })
            .ToListAsync(ct);

        return jogadores.Select(j => new AcademiaCandidatoDto(j.PlayerId, j.Name, j.Posicao, j.Age, j.Overall, doElenco.Contains(j.PlayerId),
                j.Academia,
                j.Age is >= AcademiasRegras.IdadeMinima and <= AcademiasRegras.IdadeMaxima,
                j.Age is >= AcademiasRegras.IdadeMinimaComplemento and <= AcademiasRegras.IdadeMaximaComplemento))
            .ToList();
    }

    public Task<int> LotarAsync(Guid academiaId, IReadOnlyCollection<int> playerIds, bool complemento, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var temporada = await TemporadaAtualAsync(ct) ?? HorarioDeBrasilia.Agora(_time).Year;
            var abertos = await _db.AcademiaVinculos.Where(v => v.AcademiaId == academiaId && v.SaidaEm == null).ToListAsync(ct);
            var atletas = abertos.Count(v => !v.Complemento);
            var complementos = abertos.Count(v => v.Complemento);

            var ids = playerIds.Distinct().ToList();
            var jogadores = await _db.Players.Where(p => ids.Contains(p.PlayerId))
                .Select(p => new { p.PlayerId, p.Name, p.Age, p.Overall, p.CurrentTeamId, ComClube = p.TeamRosters.Any(), Inativo = p.InativoEm != null })
                .ToListAsync(ct);
            // Potencial dinâmico: calculado na 1ª entrada em academia (complemento não tem).
            var comPotencial = (await _db.AcademiaPotenciais.Where(x => ids.Contains(x.PlayerId)).Select(x => x.PlayerId).ToListAsync(ct))
                .ToHashSet();
            var emOutras = await _db.AcademiaVinculos.Where(v => ids.Contains(v.PlayerId) && v.SaidaEm == null).ToListAsync(ct);
            if (await _db.AcademiaEgressos.AnyAsync(e => ids.Contains(e.PlayerId), ct) && !complemento)
                throw new InvalidOperationException("Um dos jogadores já saiu de academia para um clube; não volta como atleta.");

            var agora = AgoraUtc;
            var lotados = 0;
            foreach (var j in jogadores)
            {
                if (j.Inativo)
                    throw new InvalidOperationException($"{j.Name} está inativo.");
                if (j.CurrentTeamId is not null || j.ComClube)
                    throw new InvalidOperationException($"{j.Name} tem clube: só jogador sem clube vai para a academia.");
                if (j.Age is not int idade)
                    throw new InvalidOperationException($"{j.Name} está sem idade cadastrada.");
                if (complemento && idade is < AcademiasRegras.IdadeMinimaComplemento or > AcademiasRegras.IdadeMaximaComplemento)
                    throw new InvalidOperationException($"{j.Name} tem {idade} anos: complemento é de {AcademiasRegras.IdadeMinimaComplemento} a {AcademiasRegras.IdadeMaximaComplemento}.");
                if (!complemento && idade is < AcademiasRegras.IdadeMinima or > AcademiasRegras.IdadeMaxima)
                    throw new InvalidOperationException($"{j.Name} tem {idade} anos: atleta de academia é de {AcademiasRegras.IdadeMinima} a {AcademiasRegras.IdadeMaxima}.");

                var atual = emOutras.FirstOrDefault(v => v.PlayerId == j.PlayerId);
                if (atual is not null && atual.AcademiaId == academiaId && atual.Complemento == complemento) continue;

                if (complemento && ++complementos > AcademiasRegras.MaxComplementos)
                    throw new InvalidOperationException($"Até {AcademiasRegras.MaxComplementos} complementos por time.");
                if (!complemento && ++atletas > academia.Vagas)
                    throw new InvalidOperationException($"A academia {academia.Nome} tem {academia.Vagas} vagas: não cabe mais ninguém.");

                if (atual is not null)
                {
                    // Muda de academia (ou de atleta para complemento e vice-versa): fecha o vínculo de antes.
                    atual.SaidaEm = agora;
                    atual.MotivoSaida = atual.AcademiaId == academiaId ? "ADMIN" : "TRANSFERIDO";
                    if (atual.AcademiaId == academiaId)
                    {
                        if (atual.Complemento) complementos--; else atletas--;
                    }
                    await _db.SaveChangesAsync(ct); // libera o índice de "um vínculo aberto por jogador"
                }
                _db.AcademiaVinculos.Add(new AcademiaVinculo
                {
                    VinculoId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = j.PlayerId, Complemento = complemento,
                    TemporadaEntrada = temporada, EntradaEm = agora
                });
                if (!complemento && comPotencial.Add(j.PlayerId))
                    _db.AcademiaPotenciais.Add(AcademiaDesenvolvimentoService.NovoPotencial(j.PlayerId, j.Overall, idade, agora));
                lotados++;
            }
            return lotados;
        }, ct);

    public async Task RemoverVinculoAsync(Guid vinculoId, CancellationToken ct)
    {
        var v = await _db.AcademiaVinculos.FirstOrDefaultAsync(x => x.VinculoId == vinculoId && x.SaidaEm == null, ct)
            ?? throw new KeyNotFoundException("Vínculo não encontrado (ou o jogador já saiu).");
        v.SaidaEm = AgoraUtc;
        v.MotivoSaida = "ADMIN";
        await _db.SaveChangesAsync(ct);
    }

    public Task AjustarSaldoAsync(Guid academiaId, decimal valor, string motivo, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new InvalidOperationException("Informe o motivo do ajuste.");
            var a = await _db.Academias.FirstOrDefaultAsync(x => x.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            AcademiaReceitas.Movimentar(_db, a, valor, AcademiaReceitas.OrigemAjuste, $"Ajuste da organização: {motivo.Trim()}",
                AgoraUtc, await TemporadaAtualAsync(ct));
        }, ct);

    // ── Treinador da base ───────────────────────────────────────────────────────

    public async Task<IReadOnlyList<(Guid TreinadorId, string Nome, string? Clube)>> TreinadoresParaBaseAsync(CancellationToken ct) =>
        (await _db.Treinadores.AsNoTracking()
            .Where(t => t.Ativo)
            .OrderBy(t => t.Nome)
            .Select(t => new
            {
                t.TreinadorId, t.Nome,
                Clube = t.Passagens.Where(p => p.Ate == null).Select(p => p.Time.TeamName).FirstOrDefault()
            })
            .ToListAsync(ct))
        .Select(t => (t.TreinadorId, t.Nome, t.Clube)).ToList();

    public async Task DefinirTreinadorDaBaseAsync(Guid academiaId, Guid? treinadorId, Guid? auxiliarId, CancellationToken ct)
    {
        var a = await _db.Academias.FirstOrDefaultAsync(x => x.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        if (treinadorId is not null && treinadorId == auxiliarId)
            throw new InvalidOperationException("O treinador e o auxiliar da base precisam ser pessoas diferentes.");
        foreach (var pessoa in new[] { treinadorId, auxiliarId })
            if (pessoa is Guid id && !await _db.Treinadores.AnyAsync(t => t.TreinadorId == id && t.Ativo, ct))
                throw new InvalidOperationException("Treinador não encontrado ou fora da liga.");
        a.TreinadorBaseId = treinadorId;
        a.AuxiliarBaseId = auxiliarId;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<AcademiaVitrineDto> VitrineAsync(CancellationToken ct)
    {
        var mercadoAberto = !((await _db.TransferConfigs.AsNoTracking().FirstOrDefaultAsync(ct)) ?? TransferConfig.Default()).MercadoFechado;
        var academias = await _db.Academias.AsNoTracking()
            .Select(a => new
            {
                a.AcademiaId, a.Nome, a.TimeBaseId,
                TemDono = _db.AcademiaConcessoes.Any(c => c.AcademiaId == a.AcademiaId && c.EncerradaEm == null)
            })
            .ToListAsync(ct);
        var porAcademia = academias.ToDictionary(a => a.AcademiaId);
        var vinculos = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.SaidaEm == null)
            .Select(v => new { v.PlayerId, v.AcademiaId, v.Complemento })
            .ToListAsync(ct);

        var porJogador = new Dictionary<int, AcademiaVitrineAtletaDto>();
        foreach (var v in vinculos)
        {
            if (!porAcademia.TryGetValue(v.AcademiaId, out var a)) continue;
            porJogador[v.PlayerId] = new AcademiaVitrineAtletaDto(a.AcademiaId, a.Nome, v.Complemento,
                !v.Complemento && mercadoAberto);
        }
        return new AcademiaVitrineDto(mercadoAberto,
            academias.ToDictionary(a => a.TimeBaseId, a => new AcademiaVitrineTimeDto(a.AcademiaId, a.Nome, a.TemDono)),
            porJogador);
    }

    public Task<IReadOnlyList<(Guid TimeBaseId, string TimeBase, string Academia, bool Auxiliar)>> BasesQueTreinoAsync(string? token, CancellationToken ct) =>
        _db.BasesQueOTokenTreinaAsync(token, ct);

    // ── Influência ─────────────────────────────────────────────────────────────

    /// <summary>Clubes do site que contam: os que têm elenco (os mesmos do Power Ranking), sem os da base.</summary>
    private async Task<List<(Guid TeamId, string Nome, decimal Caixa)>> ClubesAsync(CancellationToken ct) =>
        (await _db.Teams.AsNoTracking().SemBase()
            .Where(t => t.Roster.Any())
            .OrderBy(t => t.TeamName)
            .Select(t => new { t.TeamId, t.TeamName, t.Budget })
            .ToListAsync(ct))
        .Select(t => (t.TeamId, t.TeamName, t.Budget)).ToList();

    public async Task<IReadOnlyList<AcademiaInfluenciaDto>> InfluenciasAsync(int temporada, bool principal, CancellationToken ct) =>
        (await _db.AcademiaInfluencias.AsNoTracking()
            .Where(i => i.Temporada == temporada)
            .Select(i => new { i, Time = i.Team.TeamName })
            .ToListAsync(ct))
        .OrderByDescending(x => x.i.Influencia).ThenBy(x => x.Time)
        .Select(x => new AcademiaInfluenciaDto(x.i.TeamId, x.Time, x.i.Influencia, AcademiasRegras.Desconto(x.i.Influencia),
            principal ? x.i.Caixa : null, x.i.IndiceCaixa, x.i.Reputacao, x.i.IndiceReputacao))
        .ToList();

    public async Task<IReadOnlyList<AcademiaInfluenciaDto>> CalcularInfluenciaAsync(int temporada, CancellationToken ct)
    {
        await EmTransacaoAsync(async () =>
        {
            if (await _db.AcademiaLances.AnyAsync(l => l.Leilao.Temporada == temporada, ct))
                throw new InvalidOperationException($"Já há lances na temporada {temporada}: a influência está congelada.");

            var clubes = await ClubesAsync(ct);
            // PR acumulados na temporada anterior (Art. 14).
            var pr = await _db.AcademiaReputacoes.AsNoTracking()
                .Where(r => r.Temporada == temporada - 1)
                .GroupBy(r => r.TeamId)
                .Select(g => new { TeamId = g.Key, Pontos = g.Sum(r => r.Pontos) })
                .ToDictionaryAsync(x => x.TeamId, x => x.Pontos, ct);
            var calculo = AcademiasRegras.Influencia(clubes
                .Select(c => new AcademiasRegras.InfluenciaEntrada(c.TeamId, c.Caixa, pr.GetValueOrDefault(c.TeamId)))
                .ToList());

            await _db.AcademiaInfluencias.Where(i => i.Temporada == temporada).ExecuteDeleteAsync(ct);
            var agora = AgoraUtc;
            foreach (var r in calculo)
            {
                var clube = clubes.First(c => c.TeamId == r.TeamId);
                _db.AcademiaInfluencias.Add(new AcademiaInfluencia
                {
                    Id = Guid.NewGuid(), Temporada = temporada, TeamId = r.TeamId, Influencia = r.Influencia,
                    Caixa = clube.Caixa, IndiceCaixa = r.IndiceCaixa, Reputacao = pr.GetValueOrDefault(r.TeamId),
                    IndiceReputacao = r.IndiceReputacao,
                    CalculadaEm = agora
                });
            }
        }, ct);
        return await InfluenciasAsync(temporada, principal: true, ct);
    }

    // ── Leilão da concessão (admin) ─────────────────────────────────────────────

    public Task AbrirLeilaoAsync(Guid academiaId, DateTime? fechaEmUtc, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var temporada = await TemporadaObrigatoriaAsync(ct);
            var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            if (await _db.AcademiaLeiloes.AnyAsync(l => l.AcademiaId == academiaId && l.Status == StatusLeilaoAcademia.Aberto, ct))
                throw new InvalidOperationException("Já há um leilão aberto para esta academia.");
            if (await AcademiaReceitas.ConcessaoAtivaAsync(_db, academiaId, temporada, ct) is { } c)
                throw new InvalidOperationException($"A academia {academia.Nome} já tem dono ({AcademiasRegras.Ate(c.TemporadaFim)}): ela só muda de mãos numa revenda.");
            _db.AcademiaLeiloes.Add(new AcademiaLeilao
            {
                LeilaoId = Guid.NewGuid(), AcademiaId = academiaId, Temporada = temporada,
                Status = StatusLeilaoAcademia.Aberto, AbertoEm = AgoraUtc,
                FechaEm = fechaEmUtc is DateTime f && f > AgoraUtc ? f : fechaEmUtc is null ? null
                    : throw new InvalidOperationException("A hora de fechar já passou.")
            });
        }, ct);

    public Task<int> DefinirFechamentoAsync(DateTime fechaEmUtc, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (fechaEmUtc <= AgoraUtc) throw new InvalidOperationException("A hora de fechar já passou.");
            var abertos = await _db.AcademiaLeiloes.Where(l => l.Status == StatusLeilaoAcademia.Aberto).ToListAsync(ct);
            foreach (var l in abertos) l.FechaEm = fechaEmUtc;
            return abertos.Count;
        }, ct);

    public async Task<IReadOnlyList<string>> EncerrarVencidosAsync(CancellationToken ct)
    {
        var agora = AgoraUtc;
        var vencidos = await _db.AcademiaLeiloes.AsNoTracking()
            .Where(l => l.Status == StatusLeilaoAcademia.Aberto && l.FechaEm != null && l.FechaEm <= agora)
            .Select(l => new { l.LeilaoId, l.Academia.Nome }).ToListAsync(ct);
        var resumos = new List<string>();
        foreach (var v in vencidos)
        {
            // Empate exato (mesmo valor e influência) não sai mais com o leilão aberto; se sobrar algum antigo, sorteia.
            try { resumos.Add($"{v.Nome}: " + await EncerrarLeilaoAsync(v.LeilaoId, sortearEmpate: true, ct)); }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { resumos.Add($"{v.Nome}: {ex.Message}"); }
        }
        return resumos;
    }

    /// <summary>O relógio do leilão já acabou (falta só o encerramento automático rodar).</summary>
    private bool RelogioAcabou(AcademiaLeilao l) => l.FechaEm is DateTime f && f <= AgoraUtc;

    public async Task CancelarLeilaoAsync(Guid leilaoId, CancellationToken ct)
    {
        var l = await _db.AcademiaLeiloes.FirstOrDefaultAsync(x => x.LeilaoId == leilaoId && x.Status == StatusLeilaoAcademia.Aberto, ct)
            ?? throw new KeyNotFoundException("Leilão aberto não encontrado.");
        l.Status = StatusLeilaoAcademia.Cancelado;
        l.EncerradoEm = AgoraUtc;
        l.Resultado = "Cancelado pela organização.";
        await _db.SaveChangesAsync(ct);
        AcademiaLeiloesAoVivo.Avisar();
    }

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<Guid>>> DonosDosAtletasAsync(IReadOnlyCollection<int> playerIds, CancellationToken ct)
    {
        var resultado = new Dictionary<int, IReadOnlyList<Guid>>();
        if (playerIds.Count == 0) return resultado;
        // Só quem tem vínculo aberto com academia: o resto nem consulta.
        var naAcademia = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => playerIds.Contains(v.PlayerId) && !v.Complemento && v.SaidaEm == null)
            .Select(v => v.PlayerId).Distinct().ToListAsync(ct);
        foreach (var id in naAcademia)
            if (await AcademiaReceitas.DonosDaAcademiaDoAtletaAsync(_db, id, ct) is { Count: > 0 } donos)
                resultado[id] = donos;
        return resultado;
    }

    public Task<int> ApagarLancesAbertosAsync(CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var lances = await _db.AcademiaLances.Include(l => l.Leilao).ThenInclude(l => l.Academia)
                .Where(l => l.Leilao.Status == StatusLeilaoAcademia.Aberto).ToListAsync(ct);
            var agora = AgoraUtc;
            foreach (var grupo in lances
                         .SelectMany(l => new[] { (l.AdministradorId, l.Leilao.Academia.Nome), (l.ParceiroId ?? Guid.Empty, l.Leilao.Academia.Nome) })
                         .Where(x => x.Item1 != Guid.Empty)
                         .GroupBy(x => x.Item1, x => x.Item2))
                AvisosDoTime.Criar(_db, grupo.Key, AvisosDoTime.Academia,
                    $"A organização apagou os lances dos leilões de concessão ({string.Join(", ", grupo.Distinct())}) por causa da mudança nas regras da dupla. Os leilões continuam abertos: dê o lance de novo.",
                    "/academias", agora);
            _db.AcademiaLances.RemoveRange(lances);
            return lances.Count;
        }, ct);

    private async Task<List<AcademiaLanceDto>> LancesDtoAsync(Func<IQueryable<AcademiaLance>, IQueryable<AcademiaLance>> filtro, CancellationToken ct)
    {
        var lances = await filtro(_db.AcademiaLances.AsNoTracking())
            .Select(l => new
            {
                l.LanceId, l.AdministradorId, Administrador = l.Administrador.TeamName, l.ParceiroId,
                Parceiro = l.Parceiro != null ? l.Parceiro.TeamName : null, l.PercentualAdministrador, l.ParceiroConfirmadoEm,
                l.Valor, l.Influencia, l.AtualizadoEm, l.Leilao.Academia.Categoria
            })
            .ToListAsync(ct);
        return lances
            .OrderByDescending(l => l.Valor).ThenByDescending(l => l.Influencia).ThenBy(l => l.AtualizadoEm)
            .Select(l => new AcademiaLanceDto(l.LanceId, l.AdministradorId, l.Administrador, l.ParceiroId, l.Parceiro, l.PercentualAdministrador,
                l.ParceiroConfirmadoEm is not null, l.Valor, l.Influencia, AcademiasRegras.ValorComDesconto(l.Valor, l.Influencia),
                AcademiasRegras.SaldoExigido(l.Categoria, l.Valor, l.Influencia), l.AtualizadoEm))
            .ToList();
    }

    public async Task<IReadOnlyList<AcademiaLanceDto>> LancesAsync(Guid leilaoId, CancellationToken ct) =>
        await LancesDtoAsync(q => q.Where(l => l.LeilaoId == leilaoId), ct);

    /// <summary>Por que o lance não vale agora (nulo = vale).</summary>
    private async Task<string?> ProblemaDoLanceAsync(AcademiaLance lance, CategoriaAcademia categoria, int temporada, CancellationToken ct)
    {
        if (lance.ParceiroId is not null && lance.ParceiroConfirmadoEm is null)
            return "o parceiro não confirmou";
        if (await JaTemAcademiaAsync(lance.AdministradorId, temporada, ct))
            return "o clube já administra outra academia";
        if (lance.ParceiroId is Guid parceiro && await JaTemAcademiaAsync(parceiro, temporada, ct))
            return "o parceiro já administra outra academia";

        var exigido = AcademiasRegras.SaldoExigido(categoria, lance.Valor, lance.Influencia);
        var (doAdmin, doParceiro) = AcademiasRegras.Dividir(exigido, lance.PercentualAdministrador, lance.ParceiroId is not null);
        if (await DisponivelAsync(lance.AdministradorId, ct) < doAdmin)
            return $"o administrador não tem {Mi(doAdmin)} no caixa";
        if (lance.ParceiroId is Guid p && await DisponivelAsync(p, ct) < doParceiro)
            return $"o parceiro não tem {Mi(doParceiro)} no caixa";
        return null;
    }

    /// <summary>Os dois clubes da dupla administram juntos; cada clube está em uma academia só por vez.</summary>
    private Task<bool> JaTemAcademiaAsync(Guid teamId, int temporada, CancellationToken ct) =>
        _db.AcademiaConcessoes.AnyAsync(c => (c.AdministradorId == teamId || c.ParceiroId == teamId) && c.EncerradaEm == null
            && c.TemporadaInicio <= temporada && c.TemporadaFim >= temporada, ct);

    /// <summary>Influência de um clube na temporada (nula se ainda não calculada).</summary>
    private Task<int?> InfluenciaDoClubeAsync(Guid teamId, int temporada, CancellationToken ct) =>
        _db.AcademiaInfluencias.Where(i => i.Temporada == temporada && i.TeamId == teamId).Select(i => (int?)i.Influencia).FirstOrDefaultAsync(ct);

    private async Task<decimal> DisponivelAsync(Guid teamId, CancellationToken ct) =>
        await _db.Teams.Where(t => t.TeamId == teamId).Select(t => t.Budget - t.BudgetBlocked).FirstOrDefaultAsync(ct);

    public Task<string> EncerrarLeilaoAsync(Guid leilaoId, bool sortearEmpate, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var leilao = await _db.AcademiaLeiloes.Include(l => l.Academia).Include(l => l.Lances).ThenInclude(x => x.Administrador)
                .FirstOrDefaultAsync(l => l.LeilaoId == leilaoId && l.Status == StatusLeilaoAcademia.Aberto, ct)
                ?? throw new KeyNotFoundException("Leilão aberto não encontrado.");
            var academia = leilao.Academia;
            var agora = AgoraUtc;
            leilao.Status = StatusLeilaoAcademia.Encerrado;
            leilao.EncerradoEm = agora;

            // Maior lance nominal válido; empate → mais influência; ainda empatado → rodada final (os empatados mudam o
            // lance e o admin encerra de novo) e, se continuar, sorteio (Art. 7).
            var pulados = new List<string>();
            var empatados = new List<AcademiaLance>();
            foreach (var lance in leilao.Lances.OrderByDescending(l => l.Valor).ThenByDescending(l => l.Influencia).ThenBy(l => l.AtualizadoEm))
            {
                if (empatados.Count > 0 && (lance.Valor != empatados[0].Valor || lance.Influencia != empatados[0].Influencia)) break;
                var problema = await ProblemaDoLanceAsync(lance, academia.Categoria, leilao.Temporada, ct);
                if (problema is null) empatados.Add(lance);
                else pulados.Add($"{lance.Administrador.TeamName} ({Mi(lance.Valor)}): {problema}");
            }
            var sorteio = "";
            if (empatados.Count > 1 && !sortearEmpate)
                throw new InvalidOperationException(
                    $"Empate em {Mi(empatados[0].Valor)} e influência {empatados[0].Influencia} entre "
                    + string.Join(", ", empatados.Select(l => l.Administrador.TeamName))
                    + ". Rodada final: os empatados podem mudar o lance e você encerra de novo; se continuar empatado, use o sorteio.");
            if (empatados.Count > 1)
                sorteio = $" Sorteio entre {string.Join(", ", empatados.Select(l => l.Administrador.TeamName))}.";
            var vencedor = empatados.Count == 0 ? null : empatados[Random.Shared.Next(empatados.Count)];

            if (vencedor is null)
            {
                leilao.Resultado = leilao.Lances.Count == 0
                    ? "Sem lances."
                    : "Nenhum lance válido. " + string.Join("; ", pulados);
                return leilao.Resultado;
            }

            var desconto = AcademiasRegras.Desconto(vencedor.Influencia);
            var preco = AcademiasRegras.ValorComDesconto(vencedor.Valor, vencedor.Influencia);
            var (doAdmin, doParceiro) = AcademiasRegras.Dividir(preco, vencedor.PercentualAdministrador, vencedor.ParceiroId is not null);
            var concessao = new AcademiaConcessao
            {
                ConcessaoId = Guid.NewGuid(), AcademiaId = academia.AcademiaId, AdministradorId = vencedor.AdministradorId,
                ParceiroId = vencedor.ParceiroId,
                PercentualAdministrador = vencedor.ParceiroId is null ? 100 : AcademiasRegras.PercentualInicialDaDupla,
                TemporadaInicio = leilao.Temporada, TemporadaFim = AcademiasRegras.ConcessaoSemFim,
                ValorLance = vencedor.Valor, ValorPago = preco, DescontoPercentual = desconto, LeilaoId = leilao.LeilaoId, CriadaEm = agora
            };
            _db.AcademiaConcessoes.Add(concessao);
            leilao.ConcessaoId = concessao.ConcessaoId;

            var texto = $"Concessão da academia {academia.Nome} ({AcademiasRegras.Periodo(concessao.TemporadaInicio, concessao.TemporadaFim)}): lance de {Mi(vencedor.Valor)} com {desconto:P0} de desconto pela influência".Replace(" %", "%");
            foreach (var (teamId, parte) in new[] { (vencedor.AdministradorId, doAdmin), (vencedor.ParceiroId ?? Guid.Empty, doParceiro) })
            {
                if (teamId == Guid.Empty || parte <= 0) continue;
                var time = await _db.Teams.FirstAsync(t => t.TeamId == teamId, ct);
                time.Budget = decimal.Round(time.Budget - parte, 2, MidpointRounding.AwayFromZero);
                ExtratoCaixa.Lancar(_db, teamId, -parte, ExtratoCaixa.AcademiaConcessao, texto, agora);
                AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia,
                    $"Você levou a concessão da academia {academia.Nome}: {Mi(parte)} saíram do caixa (e a 1ª manutenção, se a academia não tiver saldo).",
                    "/academias", agora);
            }
            foreach (var outro in leilao.Lances.Where(l => l != vencedor))
                AvisosDoTime.Criar(_db, outro.AdministradorId, AvisosDoTime.Academia,
                    $"O leilão da academia {academia.Nome} acabou: a concessão ficou com o {vencedor.Administrador.TeamName}.", "/academias", agora);

            // 1ª manutenção: sai do caixa da academia; o que faltar, dos clubes.
            await _db.SaveChangesAsync(ct);
            await CobrarManutencaoDaAcademiaAsync(academia, concessao, leilao.Temporada, ct);

            var nomes = vencedor.ParceiroId is Guid parc
                ? $"{vencedor.Administrador.TeamName} + {await _db.Teams.Where(t => t.TeamId == parc).Select(t => t.TeamName).FirstAsync(ct)}"
                : vencedor.Administrador.TeamName;
            leilao.Resultado = $"Vencedor: {nomes}, lance de {Mi(vencedor.Valor)}, pago {Mi(preco)} ({desconto:P0} de desconto).{sorteio}".Replace(" %", "%")
                               + (pulados.Count > 0 ? " Pulados: " + string.Join("; ", pulados) : "");
            return leilao.Resultado;
        }, ct);

    async Task<IReadOnlyList<(Guid TeamId, string Nome)>> IAcademiaService.ClubesAsync(CancellationToken ct) =>
        (await ClubesAsync(ct)).Select(c => (c.TeamId, c.Nome)).ToList();

    public async Task EncerrarConcessaoAsync(Guid concessaoId, string motivo, CancellationToken ct)
    {
        var c = await _db.AcademiaConcessoes.FirstOrDefaultAsync(x => x.ConcessaoId == concessaoId && x.EncerradaEm == null, ct)
            ?? throw new KeyNotFoundException("Concessão ativa não encontrada.");
        c.EncerradaEm = AgoraUtc;
        c.MotivoEncerramento = string.IsNullOrWhiteSpace(motivo) ? "Encerrada pela organização." : motivo.Trim();
        await _db.SaveChangesAsync(ct);
    }

    // ── Clubes ─────────────────────────────────────────────────────────────────

    public async Task<AcademiaPainelDoClubeDto?> PainelDoClubeAsync(string? token, CancellationToken ct)
    {
        if (await _db.TimeIdPorTokenAsync(token, ct) is not Guid eu) return null;
        var temporada = await TemporadaAtualAsync(ct);
        if (temporada is not int t) return null;

        var time = await _db.Teams.AsNoTracking().Where(x => x.TeamId == eu).Select(x => new { x.TeamName, x.Budget, x.BudgetBlocked }).FirstAsync(ct);
        var influencia = await _db.AcademiaInfluencias.AsNoTracking()
            .Where(i => i.Temporada == t && i.TeamId == eu).Select(i => (int?)i.Influencia).FirstOrDefaultAsync(ct);
        var clubes = (await ClubesAsync(ct)).Where(c => c.TeamId != eu).Select(c => (c.TeamId, c.Nome)).ToList();
        return new AcademiaPainelDoClubeDto(eu, time.TeamName, t, influencia, influencia is int i ? AcademiasRegras.Desconto(i) : null,
            time.Budget - time.BudgetBlocked, await LeiloesAsync(eu, ct), clubes);
    }

    public Task<IReadOnlyList<AcademiaLeilaoDoClubeDto>> LeiloesAbertosAsync(CancellationToken ct) => LeiloesAsync(null, ct);

    /// <summary>Leilões abertos com todos os lances e o relógio; com <paramref name="eu"/>, também o meu lance e meus convites.</summary>
    private async Task<IReadOnlyList<AcademiaLeilaoDoClubeDto>> LeiloesAsync(Guid? eu, CancellationToken ct)
    {
        var leiloes = await _db.AcademiaLeiloes.AsNoTracking()
            .Where(l => l.Status == StatusLeilaoAcademia.Aberto)
            .OrderByDescending(l => l.Academia.Categoria).ThenBy(l => l.Academia.Nome)
            .Select(l => new { l.LeilaoId, l.AcademiaId, l.Academia.Nome, l.Academia.Categoria, l.Temporada, l.FechaEm })
            .ToListAsync(ct);
        var ids = leiloes.Select(l => l.LeilaoId).ToList();
        var meus = await LancesDtoAsync(q => q.Where(l => ids.Contains(l.LeilaoId) && (l.AdministradorId == eu || l.ParceiroId == eu)), ct);
        var leilaoDoLance = await _db.AcademiaLances.AsNoTracking().Where(l => ids.Contains(l.LeilaoId))
            .ToDictionaryAsync(l => l.LanceId, l => l.LeilaoId, ct);
        // Leilão aberto: todo mundo vê todos os lances.
        var todos = await LancesDtoAsync(q => q.Where(l => ids.Contains(l.LeilaoId)), ct);

        return leiloes.Select(l =>
            {
                var r = AcademiasRegras.Da(l.Categoria);
                var doLeilao = meus.Where(x => leilaoDoLance[x.LanceId] == l.LeilaoId).ToList();
                var lances = OrdemDosLances(todos.Where(x => leilaoDoLance[x.LanceId] == l.LeilaoId)).ToList();
                var maiorDosOutros = lances.Where(x => x.AdministradorId != eu).Select(x => (decimal?)x.Valor).FirstOrDefault();
                return new AcademiaLeilaoDoClubeDto(l.LeilaoId, l.AcademiaId, l.Nome, l.Categoria, l.Temporada, r.ValorBase, r.TetoLance, r.Manutencao,
                    doLeilao.FirstOrDefault(x => x.AdministradorId == eu), doLeilao.Where(x => x.ParceiroId == eu).ToList(),
                    lances, AcademiasRegras.LanceMinimo(r.ValorBase, r.TetoLance, maiorDosOutros), l.FechaEm);
            }).ToList();
    }

    /// <summary>Quem está na frente: maior lance; empate (só no teto) → maior influência → quem chegou primeiro.</summary>
    private static IEnumerable<AcademiaLanceDto> OrdemDosLances(IEnumerable<AcademiaLanceDto> lances) =>
        lances.OrderByDescending(x => x.Valor).ThenByDescending(x => x.Influencia).ThenBy(x => x.AtualizadoEm);

    /// <summary>Academia de outro leilão aberto em que o clube tem lance (como quem deu ou como parceiro confirmado).</summary>
    private Task<string?> OutroLeilaoAsync(Guid clube, Guid leilaoAtual, CancellationToken ct) =>
        _db.AcademiaLances.AsNoTracking()
            .Where(l => l.LeilaoId != leilaoAtual && l.Leilao.Status == StatusLeilaoAcademia.Aberto
                        && (l.AdministradorId == clube || (l.ParceiroId == clube && l.ParceiroConfirmadoEm != null)))
            .Select(l => l.Leilao.Academia.Nome).FirstOrDefaultAsync(ct);

    public Task DarLanceAsync(string? token, Guid leilaoId, decimal valor, Guid? parceiroId, int percentualAdministrador, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var leilao = await _db.AcademiaLeiloes.Include(l => l.Academia)
                .FirstOrDefaultAsync(l => l.LeilaoId == leilaoId && l.Status == StatusLeilaoAcademia.Aberto, ct)
                ?? throw new InvalidOperationException("Este leilão não está aberto.");
            if (RelogioAcabou(leilao)) throw new InvalidOperationException("O tempo deste leilão acabou.");
            var regras = AcademiasRegras.Da(leilao.Academia.Categoria);
            valor = decimal.Round(valor, 0, MidpointRounding.AwayFromZero);
            if (valor < regras.ValorBase || valor > regras.TetoLance)
                throw new InvalidOperationException($"O lance vai de {Mi(regras.ValorBase)} a {Mi(regras.TetoLance)}.");
            if (parceiroId == eu) throw new InvalidOperationException("O parceiro tem que ser outro clube.");
            if (parceiroId is not null && percentualAdministrador is < 0 or > 100)
                throw new InvalidOperationException("A parte de cada clube vai de 0% a 100%.");
            if (parceiroId is Guid p && !await _db.Teams.SemBase().AnyAsync(x => x.TeamId == p, ct))
                throw new InvalidOperationException("Parceiro não encontrado.");
            var pct = parceiroId is null ? 100 : percentualAdministrador;

            // Um leilão por vez: quem já tem lance (ou parceria confirmada) em outra academia aberta não entra em mais uma.
            if (await OutroLeilaoAsync(eu, leilaoId, ct) is string outra)
                throw new InvalidOperationException($"Você já está no leilão da academia {outra}: só dá para disputar uma por vez. Para trocar, retire aquele lance (quem está na frente não pode retirar).");
            if (parceiroId is Guid par && await OutroLeilaoAsync(par, leilaoId, ct) is string outraDoParceiro)
                throw new InvalidOperationException($"O parceiro escolhido já está no leilão da academia {outraDoParceiro}.");

            var influencia = await InfluenciaDoClubeAsync(eu, leilao.Temporada, ct)
                ?? throw new InvalidOperationException("A influência desta temporada ainda não foi calculada: aguarde a organização.");
            // Na dupla vale a maior influência dos dois (desconto e desempate).
            if (parceiroId is Guid comQuem && await InfluenciaDoClubeAsync(comQuem, leilao.Temporada, ct) is int doParceiro)
                influencia = Math.Max(influencia, doParceiro);

            var lance = await _db.AcademiaLances.FirstOrDefaultAsync(l => l.LeilaoId == leilaoId && l.AdministradorId == eu, ct);

            // Leilão aberto: para mexer no lance, passa à frente de quem lidera — o mesmo valor com influência maior,
            // ou pelo menos 0,5 mi a mais. Mudar só o parceiro ou a divisão, sem mexer no valor nem na influência, pode sempre.
            var outros = await _db.AcademiaLances.Where(l => l.LeilaoId == leilaoId && l.AdministradorId != eu).ToListAsync(ct);
            var lider = outros.OrderByDescending(l => l.Valor).ThenByDescending(l => l.Influencia).ThenBy(l => l.AtualizadoEm).FirstOrDefault();
            // Mesma ordem da lista: valor, depois influência, depois quem chegou primeiro.
            var euLiderava = lance is not null && (lider is null
                || lance.Valor > lider.Valor
                || (lance.Valor == lider.Valor && (lance.Influencia > lider.Influencia
                    || (lance.Influencia == lider.Influencia && lance.AtualizadoEm <= lider.AtualizadoEm))));
            var soDivisao = lance is not null && valor == lance.Valor && influencia == lance.Influencia;
            if (lider is not null && !soDivisao && !AcademiasRegras.PassaAFrente(valor, influencia, lider.Valor, lider.Influencia, regras.TetoLance))
            {
                var minimo = AcademiasRegras.LanceMinimo(regras.ValorBase, regras.TetoLance, lider.Valor);
                throw new InvalidOperationException(minimo > lider.Valor
                    ? $"Quem está na frente tem {Mi(lider.Valor)} e influência {lider.Influencia}: dê pelo menos {Mi(minimo)}, ou os mesmos {Mi(lider.Valor)} se a sua influência for maior (a sua é {influencia})."
                    : $"O lance está no teto ({Mi(lider.Valor)}) com influência {lider.Influencia}: só passa à frente quem iguala com influência maior (a sua é {influencia}).");
            }

            var agora = AgoraUtc;
            if (lance is null)
            {
                lance = new AcademiaLance { LanceId = Guid.NewGuid(), LeilaoId = leilaoId, AdministradorId = eu, CriadoEm = agora };
                _db.AcademiaLances.Add(lance);
            }
            var mudouParceria = lance.ParceiroId != parceiroId || lance.PercentualAdministrador != pct || lance.Valor != valor;
            lance.ParceiroId = parceiroId;
            lance.PercentualAdministrador = pct;
            lance.Valor = valor;
            lance.Influencia = influencia;
            lance.AtualizadoEm = agora;
            if (mudouParceria) lance.ParceiroConfirmadoEm = null;

            var problema = await ProblemaDoLanceAsync(lance, leilao.Academia.Categoria, leilao.Temporada, ct);
            // Falta de confirmação e caixa do parceiro só contam no encerramento.
            if (problema is not null && !problema.StartsWith("o parceiro"))
                throw new InvalidOperationException($"Lance não aceito: {problema}.");

            // Passou à frente agora: nos últimos 15 minutos, o fechamento anda 15 minutos (igual ao leilão de jogador).
            var passouAgora = !euLiderava && (lider is null || AcademiasRegras.PassaAFrente(valor, influencia, lider.Valor, lider.Influencia, regras.TetoLance));
            if (passouAgora && leilao.FechaEm is DateTime fecha && fecha - agora <= AcademiasRegras.JanelaProrrogacao)
                leilao.FechaEm = fecha + AcademiasRegras.ProrrogacaoLeilao;

            // Quem estava na frente e ficou para trás recebe aviso.
            if (lider is not null && passouAgora)
            {
                var meuNomeAviso = await _db.Teams.Where(x => x.TeamId == eu).Select(x => x.TeamName).FirstAsync(ct);
                foreach (var teamId in new[] { lider.AdministradorId, lider.ParceiroId ?? Guid.Empty }.Where(x => x != Guid.Empty && x != eu && x != parceiroId))
                    AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia,
                        $"Seu lance de {Mi(lider.Valor)} pela academia {leilao.Academia.Nome} foi superado: o {meuNomeAviso} deu {Mi(valor)}"
                        + (valor == lider.Valor ? $" com influência {influencia}." : ".")
                        + (leilao.FechaEm is DateTime f2 ? $" Fecha às {TimeZoneInfo.ConvertTimeFromUtc(f2, HorarioDeBrasilia.Fuso):HH\\:mm} de {TimeZoneInfo.ConvertTimeFromUtc(f2, HorarioDeBrasilia.Fuso):dd/MM}." : ""),
                        "/academias", agora);
            }

            if (parceiroId is Guid parceiro && mudouParceria)
            {
                var meuNome = await _db.Teams.Where(x => x.TeamId == eu).Select(x => x.TeamName).FirstAsync(ct);
                AvisosDoTime.Criar(_db, parceiro, AvisosDoTime.Academia,
                    $"O {meuNome} convidou você para ser parceiro na academia {leilao.Academia.Nome} (lance de {Mi(valor)}, {100 - pct}% para você). Confirme em Academias.",
                    "/academias", agora);
            }
        }, ct);

    public Task RetirarLanceAsync(string? token, Guid leilaoId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var aberto = await _db.AcademiaLeiloes.FirstOrDefaultAsync(l => l.LeilaoId == leilaoId && l.Status == StatusLeilaoAcademia.Aberto, ct)
                ?? throw new InvalidOperationException("Este leilão não está aberto.");
            if (RelogioAcabou(aberto)) throw new InvalidOperationException("O tempo deste leilão acabou.");
            var lance = await _db.AcademiaLances.FirstOrDefaultAsync(l => l.LeilaoId == leilaoId && l.AdministradorId == eu, ct)
                ?? throw new InvalidOperationException("Você não tem lance neste leilão.");
            // Leilão aberto: quem está na frente não retira (senão o lance de cima some e quem superou fica no escuro).
            var maiorDosOutros = await _db.AcademiaLances.Where(l => l.LeilaoId == leilaoId && l.AdministradorId != eu)
                .Select(l => (decimal?)l.Valor).MaxAsync(ct);
            if (maiorDosOutros is null || lance.Valor >= maiorDosOutros)
                throw new InvalidOperationException("Você está com o maior lance: ele não pode ser retirado.");
            _db.AcademiaLances.Remove(lance);
        }, ct);

    public Task ResponderParceriaAsync(string? token, Guid lanceId, bool aceita, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var lance = await _db.AcademiaLances.Include(l => l.Leilao).ThenInclude(l => l.Academia)
                .FirstOrDefaultAsync(l => l.LanceId == lanceId && l.ParceiroId == eu, ct)
                ?? throw new KeyNotFoundException("Convite não encontrado.");
            if (lance.Leilao.Status != StatusLeilaoAcademia.Aberto || RelogioAcabou(lance.Leilao))
                throw new InvalidOperationException("Este leilão não está mais aberto.");
            var meuNome = await _db.Teams.Where(x => x.TeamId == eu).Select(x => x.TeamName).FirstAsync(ct);
            var agora = AgoraUtc;
            if (aceita)
            {
                if (await JaTemAcademiaAsync(eu, lance.Leilao.Temporada, ct))
                    throw new InvalidOperationException("Você já administra outra academia.");
                if (await OutroLeilaoAsync(eu, lance.LeilaoId, ct) is string outra)
                    throw new InvalidOperationException($"Você já está no leilão da academia {outra}: só dá para disputar uma por vez.");
                var exigido = AcademiasRegras.SaldoExigido(lance.Leilao.Academia.Categoria, lance.Valor, lance.Influencia);
                var (_, minhaParte) = AcademiasRegras.Dividir(exigido, lance.PercentualAdministrador, true);
                if (await DisponivelAsync(eu, ct) < minhaParte)
                    throw new InvalidOperationException($"Sua parte exige {Mi(minhaParte)} no caixa (valor com desconto + 1ª manutenção).");
                lance.ParceiroConfirmadoEm = agora;
            }
            else
            {
                lance.ParceiroId = null;
                lance.ParceiroConfirmadoEm = null;
                lance.PercentualAdministrador = 100;
                lance.AtualizadoEm = agora;
                // Sem o parceiro, volta a valer só a influência de quem deu o lance.
                lance.Influencia = await InfluenciaDoClubeAsync(lance.AdministradorId, lance.Leilao.Temporada, ct) ?? lance.Influencia;
            }
            AvisosDoTime.Criar(_db, lance.AdministradorId, AvisosDoTime.Academia,
                aceita
                    ? $"O {meuNome} confirmou a parceria no lance pela academia {lance.Leilao.Academia.Nome}."
                    : $"O {meuNome} recusou a parceria pela academia {lance.Leilao.Academia.Nome}: seu lance ficou solo (o caixa exigido é todo seu e vale só a sua influência).",
                "/academias", agora);
        }, ct);

    // ── Cobranças e virada ─────────────────────────────────────────────────────

    /// <summary>Divide o que falta entre os clubes da concessão pela contribuição e debita até o disponível. Retorna (pago, não pago).</summary>
    private async Task<(decimal Pago, decimal NaoPago)> CobrarDosClubesAsync(AcademiaConcessao c, decimal falta, string texto, bool simular,
        Dictionary<Guid, decimal>? comprometido, CancellationToken ct)
    {
        // Na prévia o caixa não muda: desconta o que o clube já comprometeu nas academias anteriores da lista.
        async Task<(Team? Time, decimal Disponivel)> DisponivelAsync(Guid? teamId)
        {
            if (teamId is not Guid id) return (null, 0m);
            var time = await _db.Teams.FirstAsync(t => t.TeamId == id, ct);
            var jaComprometido = simular ? comprometido?.GetValueOrDefault(id) ?? 0m : 0m;
            return (time, Math.Max(0m, time.Budget - time.BudgetBlocked - jaComprometido));
        }
        var (adm, dispAdm) = await DisponivelAsync(c.AdministradorId);
        var (par, dispPar) = await DisponivelAsync(c.ParceiroId);
        // Cada um paga a sua parte; o que um não tiver, o outro cobre (se tiver). O resto vira dívida.
        var (doAdmin, doParceiro, naoPago) = AcademiasRegras.DividirComAjuda(falta, c.PercentualAdministrador, c.ParceiroId is not null, dispAdm, dispPar);
        foreach (var (time, paga) in new[] { (adm, doAdmin), (par, doParceiro) })
        {
            if (time is null || paga <= 0) continue;
            if (simular && comprometido is not null) comprometido[time.TeamId] = comprometido.GetValueOrDefault(time.TeamId) + paga;
            if (simular) continue;
            time.Budget = decimal.Round(time.Budget - paga, 2, MidpointRounding.AwayFromZero);
            ExtratoCaixa.Lancar(_db, time.TeamId, -paga, ExtratoCaixa.AcademiaManutencao, texto, AgoraUtc);
        }
        return (doAdmin + doParceiro, naoPago);
    }

    private async Task<AcademiaCobrancaPreviaDto> ManutencaoDaAcademiaAsync(Academia a, AcademiaConcessao c, int temporada, bool simular,
        CancellationToken ct, Dictionary<Guid, decimal>? comprometido = null)
    {
        var valor = AcademiasRegras.Da(a.Categoria).Manutencao;
        var daAcademia = Math.Min(valor, Math.Max(0m, a.Saldo));
        var texto = $"Manutenção {temporada} da academia {a.Nome}";
        var (dosClubes, naoPago) = await CobrarDosClubesAsync(c, valor - daAcademia, texto + " (o caixa da academia não cobriu)", simular, comprometido, ct);
        var donos = await _db.Teams.AsNoTracking().Where(t => t.TeamId == c.AdministradorId || t.TeamId == c.ParceiroId)
            .Select(t => t.TeamName).ToListAsync(ct);

        if (!simular)
        {
            AcademiaReceitas.Movimentar(_db, a, -daAcademia, AcademiaReceitas.OrigemManutencao,
                $"{texto}: {Mi(valor)}" + (daAcademia < valor ? $" (clubes completaram {Mi(dosClubes)})" : ""), AgoraUtc, temporada);
            _db.AcademiaCobrancas.Add(new AcademiaCobranca
            {
                CobrancaId = Guid.NewGuid(), AcademiaId = a.AcademiaId, Temporada = temporada, Tipo = TipoManutencao, Valor = valor,
                PagoPelaAcademia = daAcademia, PagoPelosClubes = dosClubes, ValorNaoPago = naoPago, ConcessaoId = c.ConcessaoId, CobradaEm = AgoraUtc
            });
            if (naoPago > 0)
            {
                var anterior = await _db.AcademiaCobrancas.AnyAsync(x => x.AcademiaId == a.AcademiaId && x.Tipo == TipoManutencao
                    && x.ConcessaoId == c.ConcessaoId && x.Temporada == temporada - 1 && x.ValorNaoPago > 0, ct);
                var aviso = anterior
                    ? $"Academia {a.Nome}: 2ª temporada seguida sem pagar a manutenção ({Mi(naoPago)} em aberto). A concessão pode ser perdida."
                    : $"Academia {a.Nome}: advertência — faltaram {Mi(naoPago)} da manutenção de {temporada}.";
                foreach (var teamId in new[] { c.AdministradorId, c.ParceiroId ?? Guid.Empty }.Where(x => x != Guid.Empty))
                    AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia, aviso, "/academias", AgoraUtc);
            }
        }
        return new AcademiaCobrancaPreviaDto(a.AcademiaId, a.Nome, a.Categoria, a.Saldo, valor, daAcademia, dosClubes, naoPago,
            string.Join(" + ", donos), false);
    }

    private async Task CobrarManutencaoDaAcademiaAsync(Academia a, AcademiaConcessao c, int temporada, CancellationToken ct)
    {
        if (await _db.AcademiaCobrancas.AnyAsync(x => x.AcademiaId == a.AcademiaId && x.Tipo == TipoManutencao && x.Temporada == temporada, ct))
            return;
        await ManutencaoDaAcademiaAsync(a, c, temporada, simular: false, ct);
    }

    private async Task<List<AcademiaCobrancaPreviaDto>> ManutencaoAsync(int temporada, bool simular, CancellationToken ct)
    {
        var academias = await _db.Academias.OrderByDescending(a => a.Categoria).ThenBy(a => a.Nome).ToListAsync(ct);
        var cobradas = await _db.AcademiaCobrancas.Where(x => x.Tipo == TipoManutencao && x.Temporada == temporada)
            .Select(x => x.AcademiaId).ToListAsync(ct);
        var linhas = new List<AcademiaCobrancaPreviaDto>();
        var comprometido = new Dictionary<Guid, decimal>();
        foreach (var a in academias)
        {
            var c = await AcademiaReceitas.ConcessaoAtivaAsync(_db, a.AcademiaId, temporada, ct);
            if (c is null) continue;
            if (cobradas.Contains(a.AcademiaId))
            {
                var feita = await _db.AcademiaCobrancas.AsNoTracking().FirstAsync(x => x.AcademiaId == a.AcademiaId && x.Tipo == TipoManutencao && x.Temporada == temporada, ct);
                linhas.Add(new AcademiaCobrancaPreviaDto(a.AcademiaId, a.Nome, a.Categoria, a.Saldo, feita.Valor, feita.PagoPelaAcademia,
                    feita.PagoPelosClubes, feita.ValorNaoPago, null, true));
                continue;
            }
            linhas.Add(await ManutencaoDaAcademiaAsync(a, c, temporada, simular, ct, comprometido));
        }
        return linhas;
    }

    public async Task<IReadOnlyList<AcademiaCobrancaPreviaDto>> PreviaManutencaoAsync(int temporada, CancellationToken ct)
    {
        var r = await ManutencaoAsync(temporada, simular: true, ct);
        _db.ChangeTracker.Clear();
        return r;
    }

    public Task<int> CobrarManutencaoAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () => (await ManutencaoAsync(temporada, simular: false, ct)).Count(l => !l.JaCobrada), ct);

    private async Task<List<AcademiaCobrancaPreviaDto>> ImpostoAsync(int temporada, bool aplicar, CancellationToken ct)
    {
        var academias = await _db.Academias.OrderByDescending(a => a.Categoria).ThenBy(a => a.Nome).ToListAsync(ct);
        var feitas = await _db.AcademiaCobrancas.AsNoTracking().Where(x => x.Tipo == TipoImposto && x.Temporada == temporada)
            .ToDictionaryAsync(x => x.AcademiaId, ct);
        var linhas = new List<AcademiaCobrancaPreviaDto>();
        foreach (var a in academias)
        {
            var pct = AcademiasRegras.Da(a.Categoria).Imposto;
            if (feitas.TryGetValue(a.AcademiaId, out var feita))
            {
                linhas.Add(new AcademiaCobrancaPreviaDto(a.AcademiaId, a.Nome, a.Categoria, a.Saldo, feita.Valor, feita.Valor, 0, 0, null, true));
                continue;
            }
            var imposto = decimal.Round(Math.Max(0m, a.Saldo) * pct, 2, MidpointRounding.AwayFromZero);
            linhas.Add(new AcademiaCobrancaPreviaDto(a.AcademiaId, a.Nome, a.Categoria, a.Saldo, imposto, imposto, 0, 0, null, false));
            if (!aplicar) continue;
            AcademiaReceitas.Movimentar(_db, a, -imposto, AcademiaReceitas.OrigemImposto,
                $"Imposto da virada {temporada}: {pct:P0} sobre o saldo parado de {Mi(a.Saldo)}".Replace(" %", "%"), AgoraUtc, temporada);
            _db.AcademiaCobrancas.Add(new AcademiaCobranca
            {
                CobrancaId = Guid.NewGuid(), AcademiaId = a.AcademiaId, Temporada = temporada, Tipo = TipoImposto, Valor = imposto,
                PagoPelaAcademia = imposto, CobradaEm = AgoraUtc
            });
        }
        return linhas;
    }

    public async Task<IReadOnlyList<AcademiaCobrancaPreviaDto>> PreviaImpostoAsync(int temporada, CancellationToken ct)
    {
        var r = await ImpostoAsync(temporada, aplicar: false, ct);
        _db.ChangeTracker.Clear();
        return r;
    }

    public Task<int> CobrarImpostoAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () => (await ImpostoAsync(temporada, aplicar: true, ct)).Count(l => !l.JaCobrada && l.Valor > 0), ct);

    private IQueryable<AcademiaVinculo> PassaramDaIdade() =>
        _db.AcademiaVinculos.Where(v => v.SaidaEm == null && v.Jogador.Age != null
            && (v.Complemento ? v.Jogador.Age > AcademiasRegras.IdadeMaximaComplemento : v.Jogador.Age > AcademiasRegras.IdadeMaxima));

    public async Task<IReadOnlyList<AcademiaSaidaPorIdadeDto>> SaidasPorIdadeAsync(CancellationToken ct) =>
        await PassaramDaIdade().AsNoTracking()
            .OrderBy(v => v.Academia.Nome).ThenBy(v => v.Jogador.Name)
            .Select(v => new AcademiaSaidaPorIdadeDto(v.VinculoId, v.Academia.Nome, v.Jogador.Name, v.Jogador.Age, v.Complemento))
            .ToListAsync(ct);

    public async Task<int> TirarPorIdadeAsync(CancellationToken ct)
    {
        var vinculos = await PassaramDaIdade().ToListAsync(ct);
        foreach (var v in vinculos)
        {
            v.SaidaEm = AgoraUtc;
            v.MotivoSaida = "IDADE";
        }
        await _db.SaveChangesAsync(ct);
        return vinculos.Count;
    }
}
