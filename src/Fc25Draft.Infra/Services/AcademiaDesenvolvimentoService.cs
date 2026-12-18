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
/// CBFV Academy System, fase 2: departamentos, potencial dinâmico, PD da temporada e Pontos de Reputação
/// (regras em <see cref="AcademiasDesenvolvimento"/>).
/// </summary>
public class AcademiaDesenvolvimentoService : IAcademiaDesenvolvimentoService
{
    private const string TipoManutencao = "MANUTENCAO";

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public AcademiaDesenvolvimentoService(DraftDbContext db, TimeProvider? time = null)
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

    /// <summary>Potencial inicial (Art. 38) de quem entra em academia pela primeira vez.</summary>
    internal static AcademiaPotencial NovoPotencial(int playerId, int overall, int idade, DateTime agoraUtc) => new()
    {
        PlayerId = playerId,
        Potencial = AcademiasDesenvolvimento.PotencialInicial(overall, idade),
        PotencialInicial = AcademiasDesenvolvimento.PotencialInicial(overall, idade),
        IdadeInicial = idade,
        OverallInicial = overall,
        CalculadoEm = agoraUtc,
        AtualizadoEm = agoraUtc
    };

    /// <summary>Cria o potencial de quem está em academia (atleta) e ainda não tem (lotados antes da fase 2).</summary>
    private async Task PreencherPotenciaisAsync(CancellationToken ct)
    {
        var faltam = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.SaidaEm == null && !v.Complemento && !_db.AcademiaPotenciais.Any(p => p.PlayerId == v.PlayerId))
            .Select(v => new { v.PlayerId, v.Jogador.Overall, v.Jogador.Age })
            .ToListAsync(ct);
        if (faltam.Count == 0) return;
        var agora = AgoraUtc;
        foreach (var f in faltam)
            _db.AcademiaPotenciais.Add(NovoPotencial(f.PlayerId, f.Overall, f.Age ?? AcademiasRegras.IdadeMaxima, agora));
        await _db.SaveChangesAsync(ct);
    }

    // ── Departamentos ──────────────────────────────────────────────────────────

    /// <summary>A concessão atual tem manutenção em aberto (dívida de concessão anterior fica com os clubes de antes).</summary>
    private async Task<bool> InadimplenteAsync(Guid academiaId, AcademiaConcessao? concessao, CancellationToken ct) =>
        concessao is not null && await _db.AcademiaCobrancas.AnyAsync(c => c.AcademiaId == academiaId && c.Tipo == TipoManutencao
            && c.ConcessaoId == concessao.ConcessaoId && c.ValorNaoPago > 0, ct);

    public async Task<AcademiaDepartamentosDto?> DepartamentosAsync(Guid academiaId, string? token, bool admin, bool principal, CancellationToken ct)
    {
        var academia = await _db.Academias.AsNoTracking().Include(a => a.Departamentos)
            .FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct);
        if (academia is null) return null;

        var temporada = await TemporadaAtualAsync(ct);
        var concessao = temporada is int t ? await AcademiaReceitas.ConcessaoAtivaAsync(_db, academiaId, t, ct) : null;
        var meuTime = await _db.TimeIdPorTokenAsync(token, ct);
        // Os dois clubes da dupla administram a academia.
        var souDono = meuTime is Guid eu && (concessao?.AdministradorId == eu || concessao?.ParceiroId == eu);
        if (!admin && !souDono) return null;

        string? bloqueio = null;
        if (await InadimplenteAsync(academiaId, concessao, ct)) bloqueio = "Manutenção em aberto: novos investimentos suspensos até quitar.";
        else if (concessao is null && !admin) bloqueio = "Sem concessão ativa.";

        var itens = AcademiasDesenvolvimento.Departamentos.Select(r =>
        {
            var d = academia.Departamentos.FirstOrDefault(x => x.Tipo == r.Tipo);
            var nivel = d?.Nivel ?? 0;
            decimal? proximo = nivel >= 3 ? null : AcademiasDesenvolvimento.CustoPara(r.Tipo, nivel < 2 ? 2 : 3, d?.TotalPago ?? 0);
            return new AcademiaDepartamentoDto(r.Tipo, r.Nome, r.Efeito, nivel, d?.TotalPago ?? 0, r.NivelII, r.NivelIII, proximo);
        }).ToList();

        return new AcademiaDepartamentosDto(academia.AcademiaId, academia.Nome, principal || souDono ? academia.Saldo : null,
            admin || souDono, bloqueio, itens);
    }

    public Task<string> ComprarDepartamentoAsync(Guid academiaId, DepartamentoAcademia tipo, int nivel, string? token, bool admin, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            if (nivel is not (2 or 3)) throw new InvalidOperationException("Nível inválido (II ou III).");
            var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var temporada = await TemporadaObrigatoriaAsync(ct);
            var concessao = await AcademiaReceitas.ConcessaoAtivaAsync(_db, academiaId, temporada, ct);
            if (!admin)
            {
                var meuTime = await _db.TimeIdPorTokenAsync(token, ct);
                if (meuTime is null || (concessao?.AdministradorId != meuTime && concessao?.ParceiroId != meuTime))
                    throw new UnauthorizedAccessException("Só os clubes que administram a academia compram departamentos.");
            }
            if (await InadimplenteAsync(academiaId, concessao, ct))
                throw new InvalidOperationException("A academia tem manutenção em aberto: novos investimentos estão suspensos.");

            var regra = AcademiasDesenvolvimento.Departamento(tipo);
            var dep = await _db.AcademiaDepartamentos.FirstOrDefaultAsync(d => d.AcademiaId == academiaId && d.Tipo == tipo, ct);
            if (dep is not null && dep.Nivel >= nivel)
                throw new InvalidOperationException($"{regra.Nome} já está no Nível {(dep.Nivel >= 3 ? "III" : "II")}.");
            var custo = AcademiasDesenvolvimento.CustoPara(tipo, nivel, dep?.TotalPago ?? 0);
            var nomeNivel = nivel >= 3 ? "III" : "II";
            var agora = AgoraUtc;

            var daAcademia = Math.Min(custo, Math.Max(0m, academia.Saldo));
            var falta = custo - daAcademia;
            var texto = $"{regra.Nome} Nível {nomeNivel} da academia {academia.Nome}";
            if (falta > 0)
            {
                if (concessao is null)
                    throw new InvalidOperationException($"O caixa da academia ({Mi(academia.Saldo)}) não cobre {Mi(custo)} e não há clubes donos para completar.");
                // Cada dono paga a sua parte pela divisão da dupla; o que um não tiver, o outro cobre (se tiver).
                var adm = await _db.Teams.FirstAsync(x => x.TeamId == concessao.AdministradorId, ct);
                var par = concessao.ParceiroId is Guid pid ? await _db.Teams.FirstAsync(x => x.TeamId == pid, ct) : null;
                var (doAdmin, doParceiro, naoPago) = AcademiasRegras.DividirComAjuda(falta, concessao.PercentualAdministrador, par is not null,
                    adm.Budget - adm.BudgetBlocked, par is null ? 0m : par.Budget - par.BudgetBlocked);
                if (naoPago > 0)
                    throw new InvalidOperationException(
                        $"O caixa da academia cobre {Mi(daAcademia)} e os donos juntos não têm os {Mi(falta)} que faltam para completar.");
                var times = new[] { (Time: adm, Parte: doAdmin), (Time: par!, Parte: doParceiro) }
                    .Where(x => x.Time is not null && x.Parte > 0).ToList();
                foreach (var (time, parte) in times)
                {
                    time.Budget = decimal.Round(time.Budget - parte, 2, MidpointRounding.AwayFromZero);
                    ExtratoCaixa.Lancar(_db, time.TeamId, -parte, ExtratoCaixa.AcademiaDepartamento,
                        $"{texto} (o caixa da academia não cobriu)", agora);
                }
            }
            AcademiaReceitas.Movimentar(_db, academia, -daAcademia, AcademiaReceitas.OrigemDepartamento,
                $"{texto}: {Mi(custo)}" + (falta > 0 ? $" (clubes completaram {Mi(falta)})" : ""), agora, temporada);

            if (dep is null)
            {
                dep = new AcademiaDepartamento { Id = Guid.NewGuid(), AcademiaId = academiaId, Tipo = tipo, CompradoEm = agora };
                _db.AcademiaDepartamentos.Add(dep);
            }
            dep.Nivel = nivel;
            dep.TotalPago += custo;
            dep.AtualizadoEm = agora;

            if (concessao is not null)
                foreach (var teamId in new[] { concessao.AdministradorId, concessao.ParceiroId ?? Guid.Empty }.Where(x => x != Guid.Empty))
                    AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia, $"Academia {academia.Nome}: {regra.Nome} no Nível {nomeNivel} ({Mi(custo)}).",
                        "/academias", agora);

            return $"{regra.Nome} Nível {nomeNivel}: {Mi(custo)} ({Mi(daAcademia)} do caixa da academia"
                   + (falta > 0 ? $", {Mi(falta)} dos clubes" : "") + ").";
        }, ct);

    public async Task RemoverDepartamentoAsync(Guid academiaId, DepartamentoAcademia tipo, CancellationToken ct)
    {
        await _db.AcademiaDepartamentos.Where(d => d.AcademiaId == academiaId && d.Tipo == tipo).ExecuteDeleteAsync(ct);
    }

    // ── Potencial ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<AcademiaPotencialDto>> PotenciaisAsync(Guid academiaId, CancellationToken ct)
    {
        await PreencherPotenciaisAsync(ct);
        return (await _db.AcademiaVinculos.AsNoTracking()
                .Where(v => v.AcademiaId == academiaId && v.SaidaEm == null && !v.Complemento)
                .Join(_db.AcademiaPotenciais, v => v.PlayerId, p => p.PlayerId, (v, p) => new AcademiaPotencialDto(
                    p.PlayerId, v.Jogador.Name, p.Potencial, p.PotencialInicial, p.TemporadasSemPd, p.PerdaARecuperar, p.UltimaTemporada))
                .ToListAsync(ct))
            .OrderByDescending(p => p.Potencial).ThenBy(p => p.Nome)
            .ToList();
    }

    public async Task AjustarPotencialAsync(int playerId, int potencial, CancellationToken ct)
    {
        var p = await _db.AcademiaPotenciais.FirstOrDefaultAsync(x => x.PlayerId == playerId, ct)
            ?? throw new KeyNotFoundException("Jogador sem potencial (não está em academia).");
        p.Potencial = Math.Clamp(potencial, AcademiasDesenvolvimento.PotencialMinimo, AcademiasDesenvolvimento.PotencialMaximo);
        p.AtualizadoEm = AgoraUtc;
        await _db.SaveChangesAsync(ct);
    }

    // ── PD da temporada ────────────────────────────────────────────────────────

    private sealed record Atleta(int PlayerId, string Nome, string? Posicao, Guid AcademiaId, string Academia, CategoriaAcademia Categoria,
        int PdBase, int Idade, int Overall, PlayerAtributos? Atributos);

    /// <summary>
    /// Jogos e média de cada atleta na temporada (partidas encerradas): a Liga de Base e, para quem subiu para o clube
    /// de um sócio (sobe e desce), os jogos por ele em qualquer competição — atleta de academia não joga por clube de
    /// outro jeito.
    /// </summary>
    private async Task<Dictionary<int, (int Jogos, double? Media)>> JogosNaBaseAsync(int temporada, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var partidas = _db.LigaPartidas
            .Where(p => p.Rodada.Liga.Temporada == temporada && p.Status == PartidaStatus.Encerrada)
            .Select(p => p.PartidaId);
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => partidas.Contains(n.PartidaId) && ids.Contains(n.JogadorId))
            .Select(n => new { n.JogadorId, n.PartidaId, n.Nota })
            .ToListAsync(ct);
        var escalados = await _db.LigaEscalacoes.AsNoTracking()
            .Where(e => partidas.Contains(e.PartidaId) && ids.Contains(e.JogadorId) && e.Titular)
            .Select(e => new { e.JogadorId, e.PartidaId })
            .ToListAsync(ct);

        var resultado = new Dictionary<int, (int, double?)>();
        foreach (var id in ids)
        {
            var dele = notas.Where(n => n.JogadorId == id).ToList();
            var jogos = dele.Select(n => n.PartidaId).Concat(escalados.Where(e => e.JogadorId == id).Select(e => e.PartidaId)).Distinct().Count();
            double? media = dele.Count > 0 ? Math.Round((double)dele.Average(n => n.Nota), 2) : null;
            resultado[id] = (jogos, media);
        }
        return resultado;
    }

    /// <summary>Recalcula o rascunho da temporada (quem está em academia agora), preservando as distribuições válidas.</summary>
    private async Task<(List<AcademiaPdAtleta> Linhas, Dictionary<int, Atleta> Atletas, Dictionary<int, AcademiaPotencial> Potenciais,
        Dictionary<Guid, Dictionary<DepartamentoAcademia, int>> Departamentos)> RecalcularRascunhoAsync(int temporada, CancellationToken ct)
    {
        await PreencherPotenciaisAsync(ct);
        var aniversariosDepois = await _db.EnvelhecimentosTemporada.AsNoTracking().CountAsync(e => e.Temporada > temporada, ct);

        var atletas = (await _db.AcademiaVinculos.AsNoTracking()
                .Where(v => v.SaidaEm == null && !v.Complemento && v.Jogador.Age != null)
                .Select(v => new
                {
                    v.PlayerId, v.Jogador.Name, Posicao = v.Jogador.Position.Name, v.AcademiaId, Academia = v.Academia.Nome,
                    v.Academia.Categoria, v.Academia.PdBase, Idade = v.Jogador.Age!.Value - aniversariosDepois, v.Jogador.Overall,
                    v.Jogador.Atributos
                })
                .ToListAsync(ct))
            .Where(a => a.Idade is >= AcademiasRegras.IdadeMinima and <= AcademiasRegras.IdadeMaxima)
            .ToDictionary(a => a.PlayerId, a => new Atleta(a.PlayerId, a.Name, a.Posicao, a.AcademiaId, a.Academia, a.Categoria, a.PdBase,
                a.Idade, a.Overall, a.Atributos));

        var ids = atletas.Keys.ToList();
        var jogos = await JogosNaBaseAsync(temporada, ids, ct);
        var potenciais = await _db.AcademiaPotenciais.Where(p => ids.Contains(p.PlayerId)).ToDictionaryAsync(p => p.PlayerId, ct);
        var departamentos = (await _db.AcademiaDepartamentos.AsNoTracking().ToListAsync(ct))
            .GroupBy(d => d.AcademiaId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(d => d.Tipo, d => d.Nivel));

        var linhas = await _db.AcademiaPdAtletas.Where(l => l.Temporada == temporada).ToListAsync(ct);
        foreach (var sobra in linhas.Where(l => !atletas.ContainsKey(l.PlayerId)).ToList())
        {
            _db.AcademiaPdAtletas.Remove(sobra);
            linhas.Remove(sobra);
        }

        var agora = AgoraUtc;
        foreach (var a in atletas.Values)
        {
            var linha = linhas.FirstOrDefault(l => l.PlayerId == a.PlayerId);
            if (linha is null)
            {
                linha = new AcademiaPdAtleta { Id = Guid.NewGuid(), Temporada = temporada, PlayerId = a.PlayerId };
                _db.AcademiaPdAtletas.Add(linha);
                linhas.Add(linha);
            }
            var (j, media) = jogos.GetValueOrDefault(a.PlayerId);
            linha.AcademiaId = a.AcademiaId;
            linha.Idade = a.Idade;
            linha.Jogos = j;
            linha.Media = media;
            linha.PotencialAntes = potenciais.TryGetValue(a.PlayerId, out var pot) ? pot.Potencial : AcademiasDesenvolvimento.PotencialMinimo;
            linha.AtualizadoEm = agora;
            Contar(linha, a.PdBase, departamentos.GetValueOrDefault(a.AcademiaId));

            // Distribuição que não bate mais com a conta volta a ficar em branco.
            var livres = AcademiasDesenvolvimento.LerLivres(linha.Livres);
            var conta = Conta(linha);
            var valores = a.Atributos is null ? null : OverallPes.Valores(AtributosPes.ParaDto(a.Atributos));
            if (linha.Livres is not null && (valores is null
                    || livres.Sum() > conta.Livres
                    || AcademiasDesenvolvimento.Validar(valores, livres, livres.Sum(), linha.Especial, conta.EspecialEfetivo,
                        conta.EspecialEfetivo > 0 ? linha.AtributoEspecial : null) is not null))
            {
                linha.Livres = null;
                linha.AtributoEspecial = null;
            }
            if (conta.EspecialEfetivo == 0) linha.AtributoEspecial = null;
        }
        await _db.SaveChangesAsync(ct);
        return (linhas, atletas, potenciais, departamentos);
    }

    private static AcademiasDesenvolvimento.PdConta Conta(AcademiaPdAtleta l) =>
        new(l.PdBase, l.PdIdade, l.PdPotencial, l.PdDesempenho, l.PdCentro, l.PdEspecial, l.PdAnalise, l.Total);

    /// <summary>Preenche a conta da linha. Com Técnico e Físico, vale o escolhido (padrão: o de nível mais alto; empate → Técnico).</summary>
    private static void Contar(AcademiaPdAtleta linha, int pdBase, Dictionary<DepartamentoAcademia, int>? deps)
    {
        int Nivel(DepartamentoAcademia d) => deps?.GetValueOrDefault(d) ?? 0;
        var especial = EspeciaisQueValem(deps, linha.Jogos) is { Count: > 0 } validos
            ? linha.Especial is DepartamentoAcademia escolhido && validos.Contains(escolhido) ? escolhido : validos[0]
            : (DepartamentoAcademia?)null;
        var nivelEspecial = especial is DepartamentoAcademia e ? Nivel(e) : 0;
        var c = AcademiasDesenvolvimento.Calcular(pdBase, linha.Idade, linha.PotencialAntes, linha.Jogos, linha.Media,
            Nivel(DepartamentoAcademia.CentroDeTreinamento), nivelEspecial, Nivel(DepartamentoAcademia.AnaliseDeDesempenho));
        linha.PdBase = c.Base;
        linha.PdIdade = c.Idade;
        linha.PdPotencial = c.Potencial;
        linha.PdDesempenho = c.Desempenho;
        linha.PdCentro = c.Centro;
        linha.PdEspecial = c.Especial;
        linha.PdAnalise = c.Analise;
        linha.Total = c.Total;
        linha.Especial = c.Especial > 0 ? especial : null;
    }

    /// <summary>Técnico/Físico que dão o PD a este atleta (nível e jogos), do de nível mais alto para o mais baixo; empate → Técnico.</summary>
    private static List<DepartamentoAcademia> EspeciaisQueValem(Dictionary<DepartamentoAcademia, int>? deps, int jogos) =>
        new[] { DepartamentoAcademia.DesenvolvimentoTecnico, DepartamentoAcademia.PreparacaoFisica }
            .Select(d => (d, Nivel: deps?.GetValueOrDefault(d) ?? 0))
            .Where(x => x.Nivel >= 2 && AcademiasDesenvolvimento.DepartamentoValePara(x.Nivel, jogos))
            .OrderByDescending(x => x.Nivel)
            .Select(x => x.d)
            .ToList();

    private static string? Problema(AcademiaPdAtleta l, int[]? valores)
    {
        if (l.AplicadoEm is not null) return l.OverallAntes is null && l.Total > 0 ? "Sem atributos do jogo: nada aplicado." : null;
        if (valores is null) return "Sem atributos do jogo: não recebe PD (cadastre no Editor PES antes de aplicar).";
        var conta = Conta(l);
        if (conta.Total == 0) return null;
        var livres = AcademiasDesenvolvimento.LerLivres(l.Livres);
        if (livres.Sum() < conta.Livres) return $"Faltam {conta.Livres - livres.Sum()} PD para distribuir.";
        if (conta.EspecialEfetivo > 0 && l.AtributoEspecial is null) return "Falta o atributo do PD do departamento.";
        return AcademiasDesenvolvimento.Validar(valores, livres, conta.Livres, l.Especial, conta.EspecialEfetivo, l.AtributoEspecial);
    }

    public async Task<AcademiaPdPreviaDto> PreviaPdAsync(int temporada, CancellationToken ct)
    {
        var fechamento = await _db.AcademiaPdFechamentos.AsNoTracking().FirstOrDefaultAsync(f => f.Temporada == temporada, ct);
        if (fechamento is null)
        {
            var (linhas, atletas, potenciais, deps) = await RecalcularRascunhoAsync(temporada, ct);
            return new AcademiaPdPreviaDto(temporada, null, linhas
                .Select(l => Dto(l, atletas[l.PlayerId], potenciais.GetValueOrDefault(l.PlayerId), deps.GetValueOrDefault(l.AcademiaId)))
                .OrderBy(l => l.Academia).ThenByDescending(l => l.Total).ThenBy(l => l.Nome)
                .ToList());
        }

        var aplicadas = await _db.AcademiaPdAtletas.AsNoTracking()
            .Where(l => l.Temporada == temporada)
            .Select(l => new
            {
                Linha = l, l.Jogador.Name, Posicao = l.Jogador.Position.Name, Academia = l.Academia.Nome, l.Academia.Categoria,
                l.Jogador.Overall
            })
            .ToListAsync(ct);
        return new AcademiaPdPreviaDto(temporada, fechamento.AplicadoEm, aplicadas
            .Select(x => Dto(x.Linha, new Atleta(x.Linha.PlayerId, x.Name, x.Posicao, x.Linha.AcademiaId, x.Academia, x.Categoria,
                x.Linha.PdBase, x.Linha.Idade, x.Overall, null), null, null))
            .OrderBy(l => l.Academia).ThenByDescending(l => l.Total).ThenBy(l => l.Nome)
            .ToList());
    }

    private static AcademiaPdLinhaDto Dto(AcademiaPdAtleta l, Atleta a, AcademiaPotencial? pot, Dictionary<DepartamentoAcademia, int>? deps)
    {
        var valores = a.Atributos is null ? null : OverallPes.Valores(AtributosPes.ParaDto(a.Atributos));
        var conta = Conta(l);
        var podeTrocar = l.AplicadoEm is null && EspeciaisQueValem(deps, l.Jogos).Count == 2;
        var previsto = l.AplicadoEm is not null
            ? new AcademiasDesenvolvimento.PotencialMudanca(l.PotencialDepois ?? l.PotencialAntes, 0, 0, l.PotencialMotivo ?? "")
            : valores is null
                ? new AcademiasDesenvolvimento.PotencialMudanca(l.PotencialAntes, 0, 0, "Sem atributos: sem mudança")
                : AcademiasDesenvolvimento.EvoluirPotencial(l.PotencialAntes, l.Jogos, conta.Total, pot?.TemporadasSemPd ?? 0, pot?.PerdaARecuperar ?? 0);
        return new AcademiaPdLinhaDto(l.Id, l.PlayerId, a.Nome, a.Posicao, l.AcademiaId, a.Academia, a.Categoria, l.Idade,
            l.OverallAntes ?? a.Overall, l.Jogos, l.Media, l.PotencialAntes, l.PdBase, l.PdIdade, l.PdPotencial, l.PdDesempenho,
            l.PdCentro, l.PdEspecial, l.PdAnalise, l.Total, conta.Livres, l.Especial, podeTrocar,
            AcademiasDesenvolvimento.LerLivres(l.Livres), l.AtributoEspecial, valores, Problema(l, valores), previsto.Novo, previsto.Motivo,
            l.AplicadoEm, l.OverallAntes, l.OverallDepois);
    }

    private async Task GarantirAbertaAsync(int temporada, CancellationToken ct)
    {
        if (await _db.AcademiaPdFechamentos.AnyAsync(f => f.Temporada == temporada, ct))
            throw new InvalidOperationException($"Os PD de {temporada} já foram aplicados.");
    }

    public async Task SalvarDistribuicaoAsync(Guid linhaId, IReadOnlyList<int> livres, int? atributoEspecial, DepartamentoAcademia? especial,
        CancellationToken ct)
    {
        var linha = await _db.AcademiaPdAtletas.Include(l => l.Academia).ThenInclude(a => a.Departamentos)
                        .Include(l => l.Jogador).ThenInclude(j => j.Atributos)
                        .FirstOrDefaultAsync(l => l.Id == linhaId, ct)
                    ?? throw new KeyNotFoundException("Atleta não encontrado na conta de PD.");
        await GarantirAbertaAsync(linha.Temporada, ct);
        if (linha.Jogador.Atributos is null) throw new InvalidOperationException("Atleta sem atributos do jogo.");

        var deps = linha.Academia.Departamentos.ToDictionary(d => d.Tipo, d => d.Nivel);
        if (especial is DepartamentoAcademia e && e != linha.Especial)
        {
            if (!EspeciaisQueValem(deps, linha.Jogos).Contains(e))
                throw new InvalidOperationException(
                    $"{AcademiasDesenvolvimento.Departamento(e).Nome} não dá PD a este atleta (Nível II só vale com {AcademiasDesenvolvimento.JogosMinimos}+ jogos).");
            linha.Especial = e;
        }
        Contar(linha, linha.Academia.PdBase, deps);
        var conta = Conta(linha);

        var valores = OverallPes.Valores(AtributosPes.ParaDto(linha.Jogador.Atributos));
        if (livres.Sum() > conta.Livres) throw new InvalidOperationException($"São só {conta.Livres} PD livres.");
        var esp = conta.EspecialEfetivo > 0 ? atributoEspecial : null;
        var problema = AcademiasDesenvolvimento.Validar(valores, livres, livres.Sum(), linha.Especial, esp is null ? 0 : conta.EspecialEfetivo, esp);
        if (problema is not null) throw new InvalidOperationException(problema);

        linha.Livres = AcademiasDesenvolvimento.EscreverLivres(livres);
        linha.AtributoEspecial = esp;
        linha.AtualizadoEm = AgoraUtc;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> SugerirAsync(int temporada, bool refazerTodas, CancellationToken ct)
    {
        await GarantirAbertaAsync(temporada, ct);
        var (linhas, atletas, _, departamentos) = await RecalcularRascunhoAsync(temporada, ct);
        var n = 0;
        foreach (var l in linhas)
        {
            var a = atletas[l.PlayerId];
            if (a.Atributos?.PosicaoPes is not int pos) continue;
            var dto = AtributosPes.ParaDto(a.Atributos);
            var valores = OverallPes.Valores(dto);
            if (!refazerTodas && Problema(l, valores) is null) continue;

            // Com Técnico e Físico, a sugestão fica com o grupo que mais pesa no overall da posição (goleiro, zagueiro...).
            var deps = departamentos.GetValueOrDefault(l.AcademiaId);
            if (l.Especial is not null && EspeciaisQueValem(deps, l.Jogos).Count == 2)
            {
                var pesos = OverallPes.Pesos(pos, valores, dto.PeFracoUso, dto.PeFracoPrecisao);
                var melhor = AcademiasDesenvolvimento.AtributosTecnico.Max(i => pesos[i]) >= AcademiasDesenvolvimento.AtributosFisico.Max(i => pesos[i])
                    ? DepartamentoAcademia.DesenvolvimentoTecnico
                    : DepartamentoAcademia.PreparacaoFisica;
                if (melhor != l.Especial)
                {
                    l.Especial = melhor;
                    Contar(l, a.PdBase, deps);
                }
            }
            var conta = Conta(l);
            var (livres, especial) = AcademiasDesenvolvimento.Sugerir(valores, pos, dto.PeFracoUso, dto.PeFracoPrecisao, conta.Livres,
                l.Especial, conta.EspecialEfetivo);
            l.Livres = AcademiasDesenvolvimento.EscreverLivres(livres);
            l.AtributoEspecial = conta.EspecialEfetivo > 0 ? especial : null;
            l.AtualizadoEm = AgoraUtc;
            n++;
        }
        await _db.SaveChangesAsync(ct);
        return n;
    }

    public Task<string> AplicarPdAsync(int temporada, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            await GarantirAbertaAsync(temporada, ct);
            var (linhas, atletas, potenciais, _) = await RecalcularRascunhoAsync(temporada, ct);
            if (linhas.Count == 0) throw new InvalidOperationException("Nenhum atleta de academia para receber PD.");

            var pendentes = linhas
                .Where(l => atletas[l.PlayerId].Atributos is not null)
                .Select(l => (l, Problema: Problema(l, OverallPes.Valores(AtributosPes.ParaDto(atletas[l.PlayerId].Atributos!)))))
                .Where(x => x.Problema is not null)
                .ToList();
            if (pendentes.Count > 0)
                throw new InvalidOperationException($"{pendentes.Count} atleta(s) com distribuição pendente: "
                    + string.Join("; ", pendentes.Take(5).Select(x => $"{atletas[x.l.PlayerId].Nome} — {x.Problema}"))
                    + (pendentes.Count > 5 ? "…" : ""));

            var agora = AgoraUtc;
            var ids = linhas.Select(l => l.PlayerId).ToList();
            var jogadores = await _db.Players.Include(p => p.Atributos).Where(p => ids.Contains(p.PlayerId)).ToDictionaryAsync(p => p.PlayerId, ct);
            var evolucoes = new Dictionary<Guid, EvolucaoPes>();
            var lancamentos = new List<(AcademiaPdLancamento Lancamento, Guid Linha)>();
            var pontos = 0;

            foreach (var l in linhas)
            {
                var jogador = jogadores[l.PlayerId];
                l.AplicadoEm = agora;
                if (jogador.Atributos is null)
                {
                    l.PotencialMotivo = "Sem atributos do jogo: sem PD nem mudança de potencial";
                    l.PotencialDepois = l.PotencialAntes;
                    continue;
                }

                var conta = Conta(l);
                l.OverallAntes = jogador.Overall;
                if (conta.Total > 0)
                {
                    var dto = AtributosPes.ParaDto(jogador.Atributos);
                    var antes = OverallPes.Valores(dto);
                    var livres = AcademiasDesenvolvimento.LerLivres(l.Livres);
                    var novos = antes.ToArray();
                    for (var i = 0; i < novos.Length; i++) novos[i] += livres[i];
                    if (conta.EspecialEfetivo > 0 && l.AtributoEspecial is int e) novos[e] += conta.EspecialEfetivo;
                    for (var i = 0; i < novos.Length; i++)
                    {
                        novos[i] = Math.Min(AtributosPes.Maximo, novos[i]);
                        AtributosPes.Todos[i].Set(dto, novos[i]);
                    }
                    AtributosPes.Aplicar(dto, jogador.Atributos);
                    OverallPes.Recalcular(jogador);

                    var evolucao = new EvolucaoPes
                    {
                        PlayerId = jogador.PlayerId,
                        Motivo = $"Academia {temporada}: +{conta.Total} PD",
                        CriadaEmUtc = agora,
                        OverallAntes = l.OverallAntes.Value,
                        OverallDepois = jogador.Overall,
                        Mudancas = EvolucaoPes.EscreverMudancas(antes, novos),
                    };
                    _db.EvolucoesPes.Add(evolucao);
                    evolucoes[l.Id] = evolucao;
                    pontos += conta.Total;

                    for (var i = 0; i < livres.Length; i++)
                        if (livres[i] > 0)
                            lancamentos.Add((Lancamento(l, i, livres[i], AcademiasDesenvolvimento.OrigemLivre, agora), l.Id));
                    if (conta.EspecialEfetivo > 0 && l.AtributoEspecial is int esp && l.Especial is DepartamentoAcademia dep)
                        lancamentos.Add((Lancamento(l, esp, conta.EspecialEfetivo, AcademiasDesenvolvimento.OrigemDoEspecial(dep), agora), l.Id));
                }
                l.OverallDepois = jogador.Overall;

                // Potencial (Arts. 40–44): uma vez por temporada.
                if (potenciais.TryGetValue(l.PlayerId, out var pot) && pot.UltimaTemporada != temporada)
                {
                    var m = AcademiasDesenvolvimento.EvoluirPotencial(pot.Potencial, l.Jogos, conta.Total, pot.TemporadasSemPd, pot.PerdaARecuperar);
                    pot.Potencial = m.Novo;
                    pot.TemporadasSemPd = m.TemporadasSemPd;
                    pot.PerdaARecuperar = m.PerdaARecuperar;
                    pot.UltimaTemporada = temporada;
                    pot.AtualizadoEm = agora;
                    l.PotencialDepois = m.Novo;
                    l.PotencialMotivo = m.Motivo;
                }
                else
                {
                    l.PotencialDepois = pot?.Potencial ?? l.PotencialAntes;
                    l.PotencialMotivo = "Potencial já atualizado nesta temporada";
                }
            }

            await _db.SaveChangesAsync(ct);
            foreach (var l in linhas)
                if (evolucoes.TryGetValue(l.Id, out var ev)) l.EvolucaoPesId = ev.EvolucaoPesId;
            foreach (var (lanc, linhaId) in lancamentos)
            {
                lanc.EvolucaoPesId = evolucoes.TryGetValue(linhaId, out var ev) ? ev.EvolucaoPesId : null;
                _db.AcademiaPdLancamentos.Add(lanc);
            }

            _db.AcademiaPdFechamentos.Add(new AcademiaPdFechamento
            {
                Temporada = temporada, AplicadoEm = agora, Atletas = evolucoes.Count, Pontos = pontos
            });

            // Aviso aos donos de cada academia (o potencial fica oculto).
            foreach (var g in linhas.Where(l => evolucoes.ContainsKey(l.Id)).GroupBy(l => l.AcademiaId))
            {
                var concessao = await AcademiaReceitas.ConcessaoAtivaAsync(_db, g.Key, temporada, ct);
                if (concessao is null) continue;
                var texto = $"Academia {atletas[g.First().PlayerId].Academia}: {g.Count()} atleta(s) receberam {g.Sum(l => l.Total)} PD na virada de {temporada}.";
                foreach (var teamId in new[] { concessao.AdministradorId, concessao.ParceiroId ?? Guid.Empty }.Where(x => x != Guid.Empty))
                    AvisosDoTime.Criar(_db, teamId, AvisosDoTime.Academia, texto, "/academias", agora);
            }

            await _db.SaveChangesAsync(ct);
            var marcos = await MarcosDeOverallAsync(temporada, ct);
            return $"PD de {temporada} aplicados: {evolucoes.Count} atleta(s), {pontos} PD."
                   + (marcos > 0 ? $" {marcos} PR por overall 80/85." : "")
                   + " As mudanças vão para o Editor PES.";
        }, ct);

    private static AcademiaPdLancamento Lancamento(AcademiaPdAtleta l, int indice, int quantidade, string origem, DateTime agora) => new()
    {
        Id = Guid.NewGuid(), Temporada = l.Temporada, PlayerId = l.PlayerId, AcademiaId = l.AcademiaId, AtributoIndice = indice,
        Atributo = AtributosPes.Todos[indice].Nome, Quantidade = quantidade, Origem = origem, CriadoEm = agora
    };

    // ── Reputação ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<AcademiaReputacaoDto>> ReputacaoAsync(int temporada, CancellationToken ct) =>
        await _db.AcademiaReputacoes.AsNoTracking()
            .Where(r => r.Temporada == temporada)
            .OrderByDescending(r => r.CriadaEm)
            .Select(r => new AcademiaReputacaoDto(r.Id, r.Temporada, r.TeamId, r.Team.TeamName,
                _db.Academias.Where(a => a.AcademiaId == r.AcademiaId).Select(a => a.Nome).FirstOrDefault(),
                _db.Players.Where(p => p.PlayerId == r.PlayerId).Select(p => p.Name).FirstOrDefault(),
                r.Tipo, r.Pontos, r.Descricao, r.CriadaEm))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AcademiaReputacaoTotalDto>> ReputacaoTotaisAsync(int temporada, CancellationToken ct) =>
        (await _db.AcademiaReputacoes.AsNoTracking()
            .Where(r => r.Temporada == temporada)
            .GroupBy(r => new { r.TeamId, r.Team.TeamName })
            .Select(g => new AcademiaReputacaoTotalDto(g.Key.TeamId, g.Key.TeamName, g.Sum(r => r.Pontos)))
            .ToListAsync(ct))
        .OrderByDescending(t => t.Pontos).ThenBy(t => t.Time).ToList();

    public Task DarReputacaoAsync(int temporada, Guid academiaId, string tipo, int? playerId, int? pontos, string? descricao, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var regra = AcademiasDesenvolvimento.Reputacao.FirstOrDefault(r => r.Tipo == tipo)
                ?? throw new InvalidOperationException("Tipo de reputação inválido.");
            var academia = await _db.Academias.AsNoTracking().FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                ?? throw new KeyNotFoundException("Academia não encontrada.");
            var concessao = await AcademiaReceitas.ConcessaoAtivaAsync(_db, academiaId, temporada, ct)
                ?? throw new InvalidOperationException($"A academia {academia.Nome} não tem concessão em {temporada}: o PR iria para ninguém.");
            var agora = AgoraUtc;

            if (regra.PorAtleta)
            {
                if (playerId is not int pid) throw new InvalidOperationException("Escolha o atleta.");
                var nome = await _db.Players.Where(p => p.PlayerId == pid).Select(p => p.Name).FirstOrDefaultAsync(ct)
                    ?? throw new KeyNotFoundException("Jogador não encontrado.");
                var porTemporada = AcademiasDesenvolvimento.ReputacaoPorTemporada(tipo);
                if (await _db.AcademiaReputacoes.AnyAsync(r => r.Tipo == tipo && r.PlayerId == pid && (!porTemporada || r.Temporada == temporada), ct))
                    throw new InvalidOperationException($"{nome} já deu PR por \"{regra.Nome}\"" + (porTemporada ? $" em {temporada}." : "."));
                await AcademiaReputacoes.MarcoAsync(_db, tipo, pid, academiaId, temporada,
                    string.IsNullOrWhiteSpace(descricao) ? $"{regra.Nome}: {nome}" : descricao.Trim(), agora, ct);
                return;
            }

            if (tipo != AcademiasDesenvolvimento.ReputacaoAjuste
                && await _db.AcademiaReputacoes.AnyAsync(r => r.Tipo == tipo && r.Temporada == temporada, ct))
                throw new InvalidOperationException($"Já há \"{regra.Nome}\" em {temporada}.");
            var valor = tipo == AcademiasDesenvolvimento.ReputacaoAjuste
                ? pontos ?? throw new InvalidOperationException("Diga quantos PR (pode ser negativo).")
                : regra.Pontos;
            var texto = string.IsNullOrWhiteSpace(descricao) ? $"{regra.Nome}: {academia.Nome}" : descricao.Trim();
            AcademiaReputacoes.Dar(_db, concessao, academiaId, temporada, null, tipo, valor, texto, agora);
        }, ct);

    public async Task RemoverReputacaoAsync(Guid id, CancellationToken ct)
    {
        // A dupla ganha uma linha cada: tirar uma tira o mesmo PR do outro clube também.
        var r = await _db.AcademiaReputacoes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return;
        await _db.AcademiaReputacoes.Where(x => x.Id == id || (x.Temporada == r.Temporada && x.AcademiaId == r.AcademiaId && x.Tipo == r.Tipo
                && x.PlayerId == r.PlayerId && x.CriadaEm == r.CriadaEm && x.Pontos == r.Pontos && x.Descricao == r.Descricao))
            .ExecuteDeleteAsync(ct);
    }

    public Task<int> ApurarMarcosDeOverallAsync(CancellationToken ct) =>
        EmTransacaoAsync(async () => await MarcosDeOverallAsync(await TemporadaObrigatoriaAsync(ct), ct), ct);

    /// <summary>
    /// Overall 80 (+5) e 85 (+10) pela 1ª vez (Art. 16): atletas que passaram por academia e entraram nela abaixo da marca.
    /// O PR vai aos dois clubes da academia formadora na temporada.
    /// </summary>
    private async Task<int> MarcosDeOverallAsync(int temporada, CancellationToken ct)
    {
        var candidatos = await _db.AcademiaPotenciais.AsNoTracking()
            .Where(p => p.Jogador.Overall >= 80 && p.OverallInicial < 85)
            .Select(p => new { p.PlayerId, p.Jogador.Name, p.Jogador.Overall, p.OverallInicial })
            .ToListAsync(ct);
        var antes = _db.AcademiaReputacoes.Local.ToHashSet();
        var agora = AgoraUtc;
        foreach (var c in candidatos)
        {
            if (await AcademiaReputacoes.AcademiaFormadoraAsync(_db, c.PlayerId, ct) is not Guid academiaId) continue;
            if (c.OverallInicial < 80)
                await AcademiaReputacoes.MarcoAsync(_db, AcademiasDesenvolvimento.ReputacaoOverall80, c.PlayerId, academiaId, temporada,
                    $"{c.Name} chegou a overall 80", agora, ct);
            if (c.Overall >= 85)
                await AcademiaReputacoes.MarcoAsync(_db, AcademiasDesenvolvimento.ReputacaoOverall85, c.PlayerId, academiaId, temporada,
                    $"{c.Name} chegou a overall 85", agora, ct);
        }
        return AcademiaReputacoes.NovosEventos(_db, antes);
    }
}
