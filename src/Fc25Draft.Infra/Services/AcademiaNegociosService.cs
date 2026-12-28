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
/// Negócios da academia (proposta do João, 19/12/2026):
/// proteção no draft (Elite 4 / Nacional 2 / Regional 1, um draft, os dois sócios decidem);
/// compra facilitada (sócio leva até 2 atletas no fim da temporada pagando 50%, metas na temporada seguinte, senão multa);
/// compra por proposta (clube de fora, mínimo 80% do valor no site, só com o mercado aberto, 50% academia / 50% sócios).
/// </summary>
public class AcademiaNegociosService : IAcademiaNegociosService
{
    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public AcademiaNegociosService(DraftDbContext db, TimeProvider? time = null)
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

    // ── Comum ──────────────────────────────────────────────────────────────────────────────────

    private async Task<AcademiaConcessao?> ConcessaoAsync(Guid academiaId, CancellationToken ct) =>
        await _db.AcademiaConcessoes.Where(c => c.AcademiaId == academiaId && c.EncerradaEm == null)
            .OrderByDescending(c => c.CriadaEm).FirstOrDefaultAsync(ct);

    private async Task<(Academia Academia, Guid Eu, AcademiaConcessao Concessao)> SocioAsync(Guid academiaId, string? token, CancellationToken ct)
    {
        var academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
        var conc = await ConcessaoAsync(academiaId, ct);
        if (conc is null || (conc.AdministradorId != eu && conc.ParceiroId != eu))
            throw new UnauthorizedAccessException("Só os donos da academia fazem isso.");
        return (academia, eu, conc);
    }

    private static Guid? OutroSocio(AcademiaConcessao conc, Guid eu) => conc.AdministradorId == eu ? conc.ParceiroId : conc.AdministradorId;

    private void Avisar(Guid? teamId, string texto, string link = "/minha-academia")
    {
        if (teamId is Guid t) AvisosDoTime.Criar(_db, t, AvisosDoTime.Academia, texto, link, AgoraUtc);
    }

    private async Task<bool> MercadoAbertoAsync(CancellationToken ct) =>
        !((await _db.TransferConfigs.AsNoTracking().FirstOrDefaultAsync(ct)) ?? TransferConfig.Default()).MercadoFechado;

    /// <summary>Atletas da academia (sem complemento) que continuam nela.</summary>
    private IQueryable<AcademiaVinculo> AtletasDaAcademia(Guid academiaId) =>
        _db.AcademiaVinculos.Where(v => v.AcademiaId == academiaId && v.SaidaEm == null && !v.Complemento);

    // ── Proteção no draft ──────────────────────────────────────────────────────────────────────

    /// <summary>Draft normal com escolhas por fazer: a proteção não muda até ele acabar.</summary>
    private async Task<string?> TravaDaProtecaoAsync(CancellationToken ct)
    {
        var draft = await _db.Drafts.AsNoTracking().OrderByDescending(d => d.CreatedAtUtc)
            .Select(d => new { d.DraftId, d.Tipo, d.Name }).FirstOrDefaultAsync(ct);
        if (draft is null || draft.Tipo != DraftTipo.Normal) return null;
        var pendente = await _db.DraftPicks.AnyAsync(p => p.DraftId == draft.DraftId && p.PlayerId == null, ct);
        return pendente ? $"O {draft.Name} está em andamento: a proteção vale como está até ele acabar." : null;
    }

    private async Task<AcademiaProtecaoDto> ProtecaoAsync(Academia academia, AcademiaConcessao? conc, Guid? eu, bool podeVer, CancellationToken ct)
    {
        var limite = AcademiasRegras.ProtecoesNoDraft(academia.Categoria);
        var trava = await TravaDaProtecaoAsync(ct);
        if (!podeVer) return new AcademiaProtecaoDto(limite, trava is not null, trava, [], null, false, conc?.ParceiroId is not null);

        var idadeDraft = await _db.TransferConfigs.AsNoTracking().AnyAsync(ct)
            ? await _db.TransferConfigs.AsNoTracking().Select(c => c.IdadeMaximaDraft).FirstOrDefaultAsync(ct)
            : TransferConfig.Default().IdadeMaximaDraft;
        var protecoes = await _db.AcademiaProtecoes.AsNoTracking()
            .Where(p => p.AcademiaId == academia.AcademiaId && p.ConsumidaEm == null).ToListAsync(ct);
        var confirmados = protecoes.Where(p => p.ConfirmadaEm != null).Select(p => p.PlayerId).ToHashSet();
        var propostos = protecoes.Where(p => p.ConfirmadaEm == null).ToList();
        var atletas = await AtletasDaAcademia(academia.AcademiaId)
            .OrderByDescending(v => v.Jogador.Overall).ThenBy(v => v.Jogador.Name)
            .Select(v => new { v.PlayerId, v.Jogador.Name, Posicao = v.Jogador.Position.Name, v.Jogador.Age, v.Jogador.Overall })
            .ToListAsync(ct);
        var naProposta = propostos.Select(p => p.PlayerId).ToHashSet();
        string? propostaPor = null;
        if (propostos.Count > 0)
            propostaPor = await _db.Teams.Where(t => t.TeamId == propostos[0].PropostaPorId).Select(t => t.TeamName).FirstOrDefaultAsync(ct);
        var possoConfirmar = propostos.Count > 0 && eu is Guid e && propostos[0].PropostaPorId != e
                             && conc is not null && (conc.AdministradorId == e || conc.ParceiroId == e);

        return new AcademiaProtecaoDto(limite, trava is not null, trava,
            atletas.Select(a => new AcademiaProtecaoAtletaDto(a.PlayerId, a.Name, a.Posicao, a.Age, a.Overall,
                idadeDraft is not int max || a.Age is not int i || i <= max, confirmados.Contains(a.PlayerId), naProposta.Contains(a.PlayerId))).ToList(),
            propostaPor, possoConfirmar, conc?.ParceiroId is not null);
    }

    public Task<string> SalvarProtecaoAsync(Guid academiaId, string? token, bool admin, IReadOnlyList<int> playerIds, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            Academia academia;
            Guid? eu = null;
            AcademiaConcessao? conc;
            if (admin)
            {
                academia = await _db.Academias.FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
                    ?? throw new KeyNotFoundException("Academia não encontrada.");
                conc = await ConcessaoAsync(academiaId, ct);
            }
            else
            {
                var s = await SocioAsync(academiaId, token, ct);
                (academia, eu, conc) = (s.Academia, s.Eu, s.Concessao);
            }
            if (await TravaDaProtecaoAsync(ct) is { } trava) throw new InvalidOperationException(trava);

            var ids = playerIds.Distinct().ToList();
            var limite = AcademiasRegras.ProtecoesNoDraft(academia.Categoria);
            if (ids.Count > limite)
                throw new InvalidOperationException($"A academia {LabelCategoria(academia.Categoria)} protege no máximo {limite} atleta(s).");
            var daAcademia = await AtletasDaAcademia(academiaId).Where(v => ids.Contains(v.PlayerId)).Select(v => v.PlayerId).ToListAsync(ct);
            if (daAcademia.Count != ids.Count)
                throw new InvalidOperationException("Só dá para proteger atletas da própria academia (complemento não).");

            var abertas = await _db.AcademiaProtecoes.Where(p => p.AcademiaId == academiaId && p.ConsumidaEm == null).ToListAsync(ct);
            var agora = AgoraUtc;
            // Sozinho (ou o admin): vale na hora. Na dupla: a lista fica proposta até o outro confirmar.
            var direto = admin || conc?.ParceiroId is null;
            _db.AcademiaProtecoes.RemoveRange(direto ? abertas : abertas.Where(p => p.ConfirmadaEm == null));
            foreach (var id in ids)
                _db.AcademiaProtecoes.Add(new AcademiaProtecao
                {
                    ProtecaoId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = id,
                    PropostaPorId = eu ?? conc?.AdministradorId ?? Guid.Empty, CriadaEm = agora, ConfirmadaEm = direto ? agora : null
                });
            if (direto)
                return ids.Count == 0 ? "Proteção retirada: nenhum atleta protegido." : $"{ids.Count} atleta(s) protegido(s) no próximo draft.";

            Avisar(OutroSocio(conc!, eu!.Value),
                $"Seu sócio propôs proteger {ids.Count} atleta(s) da academia {academia.Nome} no draft: confirme na Minha Academia.");
            return "Lista enviada: vale quando o seu sócio confirmar.";
        }, ct);

    public Task<string> ResponderProtecaoAsync(Guid academiaId, string? token, bool aceita, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var (academia, eu, conc) = await SocioAsync(academiaId, token, ct);
            if (await TravaDaProtecaoAsync(ct) is { } trava) throw new InvalidOperationException(trava);
            var abertas = await _db.AcademiaProtecoes.Where(p => p.AcademiaId == academiaId && p.ConsumidaEm == null).ToListAsync(ct);
            var propostas = abertas.Where(p => p.ConfirmadaEm == null).ToList();
            if (propostas.Count == 0) throw new InvalidOperationException("Não há lista de proteção esperando resposta.");
            if (propostas.Any(p => p.PropostaPorId == eu)) throw new InvalidOperationException("Quem confirma é o outro sócio.");
            var autor = propostas[0].PropostaPorId;
            if (!aceita)
            {
                _db.AcademiaProtecoes.RemoveRange(propostas);
                Avisar(autor, $"Seu sócio recusou a lista de proteção da academia {academia.Nome}.");
                return "Lista recusada: continua valendo a proteção anterior.";
            }
            _db.AcademiaProtecoes.RemoveRange(abertas.Where(p => p.ConfirmadaEm != null));
            foreach (var p in propostas) p.ConfirmadaEm = AgoraUtc;
            Avisar(autor, $"Seu sócio confirmou a proteção de {propostas.Count} atleta(s) da academia {academia.Nome} no draft.");
            return $"Proteção confirmada: {propostas.Count} atleta(s) fora do próximo draft.";
        }, ct);

    private static string LabelCategoria(CategoriaAcademia c) => c switch
    {
        CategoriaAcademia.Elite => "Elite",
        CategoriaAcademia.Nacional => "Nacional",
        _ => "Regional"
    };

    // ── Compra facilitada ──────────────────────────────────────────────────────────────────────

    /// <summary>Fim de temporada (Série A e B da temporada atual encerradas) com o mercado aberto. Devolve (temporada das metas, motivo se fechada).</summary>
    private async Task<(int? TemporadaMetas, string? Motivo)> JanelaDaCompraAsync(CancellationToken ct)
    {
        var (temporada, _) = await ComissaoService.TemporadaAtualAsync(_db, HorarioDeBrasilia.Agora(_time), ct);
        if (temporada is not int t) return (null, "Não há temporada em andamento.");
        var ligas = await _db.Ligas.AsNoTracking().SemBase()
            .Where(l => l.Temporada == t && l.Tipo == TipoCompetition.Liga && l.Divisao != null)
            .Select(l => l.Status).ToListAsync(ct);
        if (ligas.Count == 0 || ligas.Any(s => s != LigaStatus.Encerrada))
            return (t + 1, $"A compra facilitada abre no fim da temporada {t}, quando a Série A e a Série B acabarem.");
        if (!await MercadoAbertoAsync(ct)) return (t + 1, "O mercado está fechado: a compra facilitada espera a janela abrir.");
        return (t + 1, null);
    }

    public Task<string> PedirCompraFacilitadaAsync(Guid academiaId, string? token, int playerId, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var (academia, eu, conc) = await SocioAsync(academiaId, token, ct);
            var (metas, motivo) = await JanelaDaCompraAsync(ct);
            if (motivo is not null) throw new InvalidOperationException(motivo);
            var t = metas!.Value;

            var feitas = await _db.AcademiaComprasFacilitadas.CountAsync(c => c.CompradorId == eu && c.TemporadaMetas == t
                && (c.Status == StatusCompraFacilitada.Pendente || c.Status == StatusCompraFacilitada.Ativa
                    || c.Status == StatusCompraFacilitada.Cumprida || c.Status == StatusCompraFacilitada.Multada), ct);
            if (feitas >= AcademiasRegras.ComprasFacilitadasPorSocio)
                throw new InvalidOperationException($"Cada sócio leva até {AcademiasRegras.ComprasFacilitadasPorSocio} atletas por fim de temporada.");
            if (!await AtletasDaAcademia(academiaId).AnyAsync(v => v.PlayerId == playerId, ct))
                throw new InvalidOperationException("O atleta precisa ser da academia (complemento não entra).");
            if (await _db.AcademiaComprasFacilitadas.AnyAsync(c => c.PlayerId == playerId && c.Status == StatusCompraFacilitada.Pendente, ct))
                throw new InvalidOperationException("Já há um pedido de compra para esse atleta.");

            var jogador = await _db.Players.FirstAsync(p => p.PlayerId == playerId, ct);
            var faixa = await AcademiaNegocios.FaixaAsync(_db, jogador, true, AgoraUtc, ct);
            var compra = new AcademiaCompraFacilitada
            {
                CompraId = Guid.NewGuid(), AcademiaId = academiaId, PlayerId = playerId, CompradorId = eu,
                OutroSocioId = OutroSocio(conc, eu), Status = StatusCompraFacilitada.Pendente, PedidaEm = AgoraUtc, TemporadaMetas = t,
                Faixa = faixa, PosicaoId = jogador.PositionId
            };
            _db.AcademiaComprasFacilitadas.Add(compra);
            var nome = jogador.Name;
            var metasTexto = MetasCompraFacilitada.DescreverAsDuas(faixa, jogador.PositionId);
            if (compra.OutroSocioId is null)
            {
                await ExecutarCompraAsync(compra, academia, ct);
                return $"{nome} é do seu clube: pagou {AcademiaReceitas.Mi(compra.ValorPago)} (50%). Metas na temporada {t} — {metasTexto}.";
            }
            Avisar(compra.OutroSocioId, $"Seu sócio quer levar {nome}, da academia {academia.Nome}, na compra facilitada: aceite ou recuse na Minha Academia.");
            return $"Pedido enviado: a compra de {nome} sai quando o seu sócio aceitar.";
        }, ct);

    public Task<string> ResponderCompraFacilitadaAsync(Guid compraId, string? token, bool aceita, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var compra = await _db.AcademiaComprasFacilitadas.FirstOrDefaultAsync(c => c.CompraId == compraId, ct)
                ?? throw new KeyNotFoundException("Pedido não encontrado.");
            var (academia, eu, _) = await SocioAsync(compra.AcademiaId, token, ct);
            if (compra.Status != StatusCompraFacilitada.Pendente) throw new InvalidOperationException("Esse pedido já foi respondido.");
            if (compra.OutroSocioId != eu) throw new InvalidOperationException("Quem responde é o outro sócio.");
            var nome = await _db.Players.Where(p => p.PlayerId == compra.PlayerId).Select(p => p.Name).FirstAsync(ct);
            compra.RespondidaEm = AgoraUtc;
            if (!aceita)
            {
                compra.Status = StatusCompraFacilitada.Recusada;
                Avisar(compra.CompradorId, $"Seu sócio recusou a compra facilitada de {nome} (academia {academia.Nome}).");
                return "Compra recusada.";
            }
            var (_, motivo) = await JanelaDaCompraAsync(ct);
            if (motivo is not null) throw new InvalidOperationException(motivo);
            await ExecutarCompraAsync(compra, academia, ct);
            Avisar(compra.CompradorId, $"Seu sócio aceitou: {nome} é do seu clube. Pago {AcademiaReceitas.Mi(compra.ValorPago)}; as metas valem a temporada {compra.TemporadaMetas}.",
                "/minha-academia");
            return $"Compra aceita: {AcademiaReceitas.Mi(decimal.Round(compra.ValorPago / 2, 0))} para o seu caixa e o mesmo para o caixa da academia.";
        }, ct);

    public Task<string> CancelarCompraFacilitadaAsync(Guid compraId, string? token, bool admin, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var compra = await _db.AcademiaComprasFacilitadas.FirstOrDefaultAsync(c => c.CompraId == compraId, ct)
                ?? throw new KeyNotFoundException("Pedido não encontrado.");
            if (compra.Status != StatusCompraFacilitada.Pendente) throw new InvalidOperationException("Só dá para cancelar pedido que espera resposta.");
            if (!admin && await _db.TimeIdPorTokenAsync(token, ct) != compra.CompradorId)
                throw new UnauthorizedAccessException("Só quem pediu cancela.");
            compra.Status = StatusCompraFacilitada.Cancelada;
            compra.RespondidaEm = AgoraUtc;
            return "Pedido cancelado.";
        }, ct);

    private async Task GarantirForaDoLeilaoAsync(Player player, CancellationToken ct)
    {
        if (await _db.MarketItems.AnyAsync(m => m.PlayerId == player.PlayerId
                && (m.Status == MarketItemStatus.Active || m.Status == MarketItemStatus.Draft), ct))
            throw new InvalidOperationException($"{player.Name} está no leilão do mercado: espere o leilão acabar.");
    }

    /// <summary>Paga os 50%, divide (academia / outro sócio) e leva o atleta para o clube. Não salva.</summary>
    private async Task ExecutarCompraAsync(AcademiaCompraFacilitada compra, Academia academia, CancellationToken ct)
    {
        var player = await _db.Players.FirstAsync(p => p.PlayerId == compra.PlayerId, ct);
        await GarantirForaDoLeilaoAsync(player, ct);
        if (!await AtletasDaAcademia(compra.AcademiaId).AnyAsync(v => v.PlayerId == player.PlayerId, ct))
            throw new InvalidOperationException($"{player.Name} não está mais na academia.");
        var comprador = await _db.Teams.FirstAsync(t => t.TeamId == compra.CompradorId, ct);
        await GarantirVagaNoElencoAsync(comprador, ct);

        var valor = AcademiaReceitas.ValorNoSite(_db, player);
        if (valor <= 0) throw new InvalidOperationException($"{player.Name} não tem valor no site para a compra.");
        var pagar = decimal.Round(valor * AcademiasRegras.PercentualCompraFacilitada, 2, MidpointRounding.AwayFromZero);
        if (comprador.Budget - comprador.BudgetBlocked < pagar)
            throw new InvalidOperationException($"Caixa insuficiente no {comprador.TeamName}: a compra de {player.Name} custa {AcademiaReceitas.Mi(pagar)} (50% de {AcademiaReceitas.Mi(valor)}).");

        var agora = AgoraUtc;
        var temporada = await AcademiaReceitas.TemporadaAsync(_db, ct);
        comprador.Budget = decimal.Round(comprador.Budget - pagar, 2, MidpointRounding.AwayFromZero);
        ExtratoCaixa.Lancar(_db, comprador.TeamId, -pagar, ExtratoCaixa.AcademiaCompra,
            $"Compra facilitada de {player.Name} (academia {academia.Nome}): 50% de {AcademiaReceitas.Mi(valor)}", agora);
        await RepartirCompraAsync(compra, academia, player, pagar, "Compra facilitada", agora, temporada, ct);

        player.CurrentTeamId = comprador.TeamId;
        await LevarParaOClubeAsync(player, comprador.TeamId, ct);
        var passagens = await AcademiaReceitas.PassagensAsync(_db, player.PlayerId, ct);
        AcademiaReceitas.RegistrarSaida(_db, passagens, player, AcademiaReceitas.OrigemCompraFacilitada, comprador.TeamId, valor, agora, temporada);
        await AcademiaReputacoes.SaidaAsync(_db, player, academia.AcademiaId, comprador.TeamId, comprador.TeamName, null, temporada, agora, ct);

        compra.Status = StatusCompraFacilitada.Ativa;
        compra.ExecutadaEm = agora;
        compra.ValorReferencia = valor;
        compra.ValorPago = pagar;
        compra.Faixa ??= await AcademiaNegocios.FaixaAsync(_db, player, true, agora, ct);
        compra.PosicaoId ??= player.PositionId;
    }

    /// <summary>O que é pago na compra facilitada (os 50% ou a multa): metade ao caixa da academia, metade ao outro sócio.</summary>
    private async Task RepartirCompraAsync(AcademiaCompraFacilitada compra, Academia academia, Player player, decimal valor, string oQue,
        DateTime agora, int? temporada, CancellationToken ct) =>
        await AcademiaNegocios.RepartirCompraAsync(_db, compra, academia, player, valor, oQue, agora, temporada, ct);

    private async Task GarantirVagaNoElencoAsync(Team time, CancellationToken ct, int? playerId = null)
    {
        var maximo = ((await _db.TransferConfigs.AsNoTracking().FirstOrDefaultAsync(ct)) ?? TransferConfig.Default()).MaxRosterSize;
        var elenco = await _db.Players.CountAsync(p => p.CurrentTeamId == time.TeamId, ct);
        if (elenco + 1 > maximo) throw new InvalidOperationException($"O {time.TeamName} passaria do limite de {maximo} jogadores.");
    }

    private async Task LevarParaOClubeAsync(Player player, Guid teamId, CancellationToken ct)
    {
        var entradas = await _db.TeamRosters.Where(r => r.PlayerId == player.PlayerId).ToListAsync(ct);
        _db.TeamRosters.RemoveRange(entradas.Where(r => r.TeamId != teamId));
        if (!entradas.Any(r => r.TeamId == teamId)) _db.TeamRosters.Add(new TeamRoster { PlayerId = player.PlayerId, TeamId = teamId });
        // Sobe e desce: a cessão aberta dele acaba (deixou a academia).
        foreach (var c in await _db.AcademiaCessoes.Where(c => c.PlayerId == player.PlayerId && c.FimEm == null).ToListAsync(ct))
        {
            c.FimEm = AgoraUtc;
            c.MotivoFim = "SAIU";
        }
        // Proteção e propostas dele deixam de fazer sentido.
        _db.AcademiaProtecoes.RemoveRange(await _db.AcademiaProtecoes.Where(p => p.PlayerId == player.PlayerId && p.ConsumidaEm == null).ToListAsync(ct));
        foreach (var p in await _db.AcademiaPropostas.Where(p => p.PlayerId == player.PlayerId && p.Status == StatusPropostaAcademia.Pendente).ToListAsync(ct))
        {
            p.Status = StatusPropostaAcademia.Cancelada;
            p.FechadaEm = AgoraUtc;
            Avisar(p.CompradorId, $"{player.Name} saiu da academia: sua proposta foi cancelada.", "/mercado");
        }
    }

    // ── Compra por proposta ────────────────────────────────────────────────────────────────────

    /// <param name="cbfvResponde">Academia sem dono vista pelo admin: a CBFV administra e responde às propostas.</param>
    private static AcademiaPropostaDto ParaDto(AcademiaProposta p, string jogador, string comprador, AcademiaConcessao? conc, Guid? eu,
        bool cbfvResponde = false) =>
        new(p.PropostaId, p.PlayerId, jogador, p.CompradorId, comprador, p.Valor, p.Status, p.CriadaEm,
            p.AceitaPeloAdministradorEm is not null, p.AceitaPeloParceiroEm is not null,
            p.Status == StatusPropostaAcademia.Pendente
            && ((conc is null && cbfvResponde)
                || (conc is not null && eu is Guid e
                    && ((conc.AdministradorId == e && p.AceitaPeloAdministradorEm is null) || (conc.ParceiroId == e && p.AceitaPeloParceiroEm is null)))));

    public async Task<AcademiaPropostaInfoDto?> InfoPropostaAsync(int playerId, string? token, CancellationToken ct)
    {
        var vinculo = await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.PlayerId == playerId && v.SaidaEm == null && !v.Complemento)
            .Select(v => new { v.AcademiaId, v.Academia.Nome }).FirstOrDefaultAsync(ct);
        if (vinculo is null) return null;
        var player = await _db.Players.AsNoTracking().FirstAsync(p => p.PlayerId == playerId, ct);
        var valor = AcademiaReceitas.ValorNoSite(_db, player);
        var minimo = decimal.Round(valor * AcademiasRegras.PercentualMinimoProposta, 0, MidpointRounding.AwayFromZero);
        var eu = await _db.TimeIdPorTokenAsync(token, ct);
        var conc = await ConcessaoAsync(vinculo.AcademiaId, ct);

        string? motivo = null;
        if (eu is null) motivo = "Entre com o token do seu clube para fazer proposta.";
        else if (conc is not null && (conc.AdministradorId == eu || conc.ParceiroId == eu)) motivo = "Você é sócio: use a compra facilitada na Minha Academia.";
        else if (!await MercadoAbertoAsync(ct)) motivo = "Mercado fechado: a proposta espera a janela abrir.";
        else if (valor <= 0) motivo = "O jogador não tem valor no site.";

        AcademiaPropostaDto? minha = null;
        if (eu is Guid e)
        {
            var p = await _db.AcademiaPropostas.AsNoTracking()
                .FirstOrDefaultAsync(x => x.PlayerId == playerId && x.CompradorId == e && x.Status == StatusPropostaAcademia.Pendente, ct);
            if (p is not null)
                minha = ParaDto(p, player.Name, await _db.Teams.Where(t => t.TeamId == e).Select(t => t.TeamName).FirstAsync(ct), conc, null);
        }
        return new AcademiaPropostaInfoDto(vinculo.AcademiaId, vinculo.Nome, valor, minimo, motivo is null && minha is null, motivo, minha);
    }

    public Task<string> FazerPropostaAsync(int playerId, string? token, decimal valor, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var eu = await _db.TimeIdPorTokenAsync(token, ct) ?? throw new UnauthorizedAccessException("Entre com o token do seu clube.");
            var vinculo = await _db.AcademiaVinculos.Where(v => v.PlayerId == playerId && v.SaidaEm == null && !v.Complemento)
                .FirstOrDefaultAsync(ct) ?? throw new InvalidOperationException("O jogador não é atleta de academia.");
            // Academia sem dono: a CBFV administra e responde (o dinheiro todo vai para o caixa da academia).
            var conc = await ConcessaoAsync(vinculo.AcademiaId, ct);
            if (conc is not null && (conc.AdministradorId == eu || conc.ParceiroId == eu))
                throw new InvalidOperationException("Sócio não faz proposta: use a compra facilitada na Minha Academia.");
            if (!await MercadoAbertoAsync(ct)) throw new InvalidOperationException("Mercado fechado: a proposta espera a janela abrir.");
            if (await _db.AcademiaPropostas.AnyAsync(p => p.PlayerId == playerId && p.CompradorId == eu && p.Status == StatusPropostaAcademia.Pendente, ct))
                throw new InvalidOperationException("Você já tem uma proposta por esse jogador: cancele antes de mandar outra.");

            var player = await _db.Players.FirstAsync(p => p.PlayerId == playerId, ct);
            var noSite = AcademiaReceitas.ValorNoSite(_db, player);
            var minimo = decimal.Round(noSite * AcademiasRegras.PercentualMinimoProposta, 0, MidpointRounding.AwayFromZero);
            valor = decimal.Round(valor, 0, MidpointRounding.AwayFromZero);
            if (noSite <= 0 || valor < minimo)
                throw new InvalidOperationException($"A proposta mínima por {player.Name} é {AcademiaReceitas.Mi(minimo)} (80% de {AcademiaReceitas.Mi(noSite)}).");
            var time = await _db.Teams.FirstAsync(t => t.TeamId == eu, ct);
            if (time.Budget - time.BudgetBlocked < valor)
                throw new InvalidOperationException($"Caixa insuficiente: a proposta é de {AcademiaReceitas.Mi(valor)}.");

            _db.AcademiaPropostas.Add(new AcademiaProposta
            {
                PropostaId = Guid.NewGuid(), AcademiaId = vinculo.AcademiaId, PlayerId = playerId, CompradorId = eu, Valor = valor,
                Status = StatusPropostaAcademia.Pendente, CriadaEm = AgoraUtc
            });
            var academia = await _db.Academias.Where(a => a.AcademiaId == vinculo.AcademiaId).Select(a => a.Nome).FirstAsync(ct);
            var texto = $"O {time.TeamName} ofereceu {AcademiaReceitas.Mi(valor)} por {player.Name}, da academia {academia}: responda na Minha Academia.";
            if (conc is null)
                return $"Proposta de {AcademiaReceitas.Mi(valor)} enviada à CBFV, que administra a academia {academia}. O dinheiro só sai se ela aceitar.";
            Avisar(conc.AdministradorId, texto);
            Avisar(conc.ParceiroId, texto);
            return $"Proposta de {AcademiaReceitas.Mi(valor)} enviada aos sócios da academia {academia}. O dinheiro só sai quando eles aceitarem.";
        }, ct);

    public Task<string> CancelarPropostaAsync(Guid propostaId, string? token, bool admin, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var p = await _db.AcademiaPropostas.FirstOrDefaultAsync(x => x.PropostaId == propostaId, ct)
                ?? throw new KeyNotFoundException("Proposta não encontrada.");
            if (p.Status != StatusPropostaAcademia.Pendente) throw new InvalidOperationException("Essa proposta já foi fechada.");
            var eu = await _db.TimeIdPorTokenAsync(token, ct);
            if (!admin && eu != p.CompradorId) throw new UnauthorizedAccessException("Só quem fez a proposta cancela.");
            p.Status = StatusPropostaAcademia.Cancelada;
            p.FechadaEm = AgoraUtc;
            p.FechadaPorId = eu;
            return "Proposta cancelada.";
        }, ct);

    public Task<string> ResponderPropostaAsync(Guid propostaId, string? token, bool aceita, CancellationToken ct) =>
        EmTransacaoAsync(async () =>
        {
            var p = await _db.AcademiaPropostas.FirstOrDefaultAsync(x => x.PropostaId == propostaId, ct)
                ?? throw new KeyNotFoundException("Proposta não encontrada.");
            // Com dono, respondem os sócios; sem dono, a CBFV (qualquer admin) administra a academia e responde.
            Academia academia;
            Guid? eu;
            AcademiaConcessao? conc;
            if (await ConcessaoAsync(p.AcademiaId, ct) is null)
            {
                if (await _db.AdminPorTokenAsync(token, Fc25Draft.Core.Enums.AreaAdmin.Academias, ct) is null)
                    throw new UnauthorizedAccessException("A academia está sem donos: quem responde é a CBFV.");
                academia = await _db.Academias.FirstAsync(a => a.AcademiaId == p.AcademiaId, ct);
                eu = null;
                conc = null;
            }
            else
            {
                var (ac, socio, c) = await SocioAsync(p.AcademiaId, token, ct);
                academia = ac;
                eu = socio;
                conc = c;
            }
            if (p.Status != StatusPropostaAcademia.Pendente) throw new InvalidOperationException("Essa proposta já foi fechada.");
            var player = await _db.Players.FirstAsync(x => x.PlayerId == p.PlayerId, ct);
            var agora = AgoraUtc;
            if (!aceita)
            {
                p.Status = StatusPropostaAcademia.Recusada;
                p.FechadaEm = agora;
                p.FechadaPorId = eu;
                Avisar(p.CompradorId, $"A academia {academia.Nome} recusou sua proposta de {AcademiaReceitas.Mi(p.Valor)} por {player.Name}.", "/mercado");
                if (conc is not null && eu is Guid quemRecusou)
                    Avisar(OutroSocio(conc, quemRecusou), $"Seu sócio recusou a proposta de {AcademiaReceitas.Mi(p.Valor)} por {player.Name}.");
                return "Proposta recusada.";
            }

            if (conc is not null && eu is Guid quemAceitou)
            {
                if (conc.AdministradorId == quemAceitou) p.AceitaPeloAdministradorEm ??= agora;
                if (conc.ParceiroId == quemAceitou) p.AceitaPeloParceiroEm ??= agora;
                var faltaOutro = conc.ParceiroId is not null && (p.AceitaPeloAdministradorEm is null || p.AceitaPeloParceiroEm is null);
                if (faltaOutro)
                {
                    Avisar(OutroSocio(conc, quemAceitou), $"Seu sócio aceitou a proposta de {AcademiaReceitas.Mi(p.Valor)} por {player.Name}: falta você.");
                    return "Aceite registrado: a venda sai quando o seu sócio aceitar também.";
                }
            }
            if (!await MercadoAbertoAsync(ct)) throw new InvalidOperationException("Mercado fechado: a venda espera a janela abrir.");
            if (!await AtletasDaAcademia(p.AcademiaId).AnyAsync(v => v.PlayerId == p.PlayerId, ct))
                throw new InvalidOperationException($"{player.Name} não está mais na academia.");

            await GarantirForaDoLeilaoAsync(player, ct);
            var comprador = await _db.Teams.FirstAsync(t => t.TeamId == p.CompradorId, ct);
            await GarantirVagaNoElencoAsync(comprador, ct);
            if (comprador.Budget - comprador.BudgetBlocked < p.Valor)
                throw new InvalidOperationException($"O {comprador.TeamName} não tem mais caixa para pagar {AcademiaReceitas.Mi(p.Valor)}.");

            var temporada = await AcademiaReceitas.TemporadaAsync(_db, ct);
            comprador.Budget = decimal.Round(comprador.Budget - p.Valor, 2, MidpointRounding.AwayFromZero);
            ExtratoCaixa.Lancar(_db, comprador.TeamId, -p.Valor, ExtratoCaixa.AcademiaCompra,
                $"Compra de {player.Name} da academia {academia.Nome} por proposta", agora);

            // Sem dono não há sócios para dividir: o valor todo fica no caixa da academia.
            var (paraAcademia, paraAdmin, paraParceiro) = conc is null
                ? (p.Valor, 0m, 0m)
                : AcademiasRegras.DividirProposta(p.Valor, conc.ParceiroId is not null);
            AcademiaReceitas.Movimentar(_db, academia, paraAcademia, AcademiaReceitas.OrigemProposta,
                $"Venda de {player.Name} ao {comprador.TeamName} por {AcademiaReceitas.Mi(p.Valor)} "
                + (conc is null ? "(academia administrada pela CBFV: 100% para a academia)" : "(50% para a academia)"),
                agora, temporada, player.PlayerId, comprador.TeamId);
            foreach (var (socio, parte) in conc is null
                         ? Array.Empty<(Guid, decimal)>()
                         : new[] { (conc.AdministradorId, paraAdmin), (conc.ParceiroId ?? Guid.Empty, paraParceiro) })
            {
                if (socio == Guid.Empty || parte <= 0) continue;
                var time = await _db.Teams.FirstAsync(t => t.TeamId == socio, ct);
                time.Budget = decimal.Round(time.Budget + parte, 2, MidpointRounding.AwayFromZero);
                ExtratoCaixa.Lancar(_db, socio, parte, ExtratoCaixa.AcademiaCompra,
                    $"Academia {academia.Nome}: {player.Name} vendido ao {comprador.TeamName} por {AcademiaReceitas.Mi(p.Valor)}", agora);
                Avisar(socio, $"{player.Name} foi vendido ao {comprador.TeamName} por {AcademiaReceitas.Mi(p.Valor)}: {AcademiaReceitas.Mi(parte)} para o seu caixa.");
            }

            player.CurrentTeamId = comprador.TeamId;
            p.Status = StatusPropostaAcademia.Aceita;
            p.FechadaEm = agora;
            p.FechadaPorId = eu;
            await LevarParaOClubeAsync(player, comprador.TeamId, ct);
            var passagens = await AcademiaReceitas.PassagensAsync(_db, player.PlayerId, ct);
            AcademiaReceitas.RegistrarSaida(_db, passagens, player, AcademiaReceitas.OrigemProposta, comprador.TeamId, p.Valor, agora, temporada);
            await AcademiaReputacoes.SaidaAsync(_db, player, academia.AcademiaId, comprador.TeamId, comprador.TeamName, p.Valor, temporada, agora, ct);
            Avisar(comprador.TeamId, $"A academia {academia.Nome} aceitou: {player.Name} é do seu clube por {AcademiaReceitas.Mi(p.Valor)}.", "/mercado");
            return $"Venda feita: {player.Name} foi para o {comprador.TeamName}.";
        }, ct);

    public async Task<IReadOnlyDictionary<Guid, int>> PropostasParaACbfvAsync(CancellationToken ct) =>
        await _db.AcademiaPropostas.AsNoTracking()
            .Where(p => p.Status == StatusPropostaAcademia.Pendente
                        && !_db.AcademiaConcessoes.Any(c => c.AcademiaId == p.AcademiaId && c.EncerradaEm == null))
            .GroupBy(p => p.AcademiaId)
            .Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct);

    // ── Painel ─────────────────────────────────────────────────────────────────────────────────

    public async Task<AcademiaNegociosDto> PainelAsync(Guid academiaId, string? token, bool admin, CancellationToken ct)
    {
        var academia = await _db.Academias.AsNoTracking().FirstOrDefaultAsync(a => a.AcademiaId == academiaId, ct)
            ?? throw new KeyNotFoundException("Academia não encontrada.");
        var conc = await ConcessaoAsync(academiaId, ct);
        var eu = await _db.TimeIdPorTokenAsync(token, ct);
        var souDono = eu is Guid e && conc is not null && (conc.AdministradorId == e || conc.ParceiroId == e);
        var podeVer = souDono || admin;

        var protecao = await ProtecaoAsync(academia, conc, eu, podeVer, ct);
        var mercado = await MercadoAbertoAsync(ct);
        if (!podeVer)
            return new AcademiaNegociosDto(false, protecao, false, null, 0, [], [], [], mercado);

        var (metas, motivo) = await JanelaDaCompraAsync(ct);
        var livres = 0;
        var opcoes = new List<AcademiaCompraOpcaoDto>();
        if (souDono && metas is int t)
        {
            livres = Math.Max(0, AcademiasRegras.ComprasFacilitadasPorSocio - await _db.AcademiaComprasFacilitadas.CountAsync(c =>
                c.CompradorId == eu && c.TemporadaMetas == t && c.Status != StatusCompraFacilitada.Recusada && c.Status != StatusCompraFacilitada.Cancelada, ct));
            if (motivo is null && livres > 0)
            {
                var pendentes = await _db.AcademiaComprasFacilitadas.Where(c => c.Status == StatusCompraFacilitada.Pendente).Select(c => c.PlayerId).ToListAsync(ct);
                var atletas = await AtletasDaAcademia(academiaId).Where(v => !pendentes.Contains(v.PlayerId)).Select(v => v.Jogador)
                    .Include(p => p.Position).AsNoTracking().ToListAsync(ct);
                var ids = atletas.Select(p => p.PlayerId).ToList();
                var potenciais = await _db.AcademiaPotenciais.AsNoTracking().Where(x => ids.Contains(x.PlayerId))
                    .ToDictionaryAsync(x => x.PlayerId, x => x.Potencial, ct);
                foreach (var p in atletas.OrderByDescending(p => p.Overall).ThenBy(p => p.Name))
                {
                    var valor = AcademiaReceitas.ValorNoSite(_db, p);
                    if (valor <= 0) continue;
                    var faixa = MetasCompraFacilitada.Faixa(potenciais.TryGetValue(p.PlayerId, out var pot) ? pot : AcademiaNegocios.PotencialSugerido(p));
                    opcoes.Add(new AcademiaCompraOpcaoDto(p.PlayerId, p.Name, p.Position?.Name, p.Age, p.Overall, valor,
                        decimal.Round(valor * AcademiasRegras.PercentualCompraFacilitada, 2, MidpointRounding.AwayFromZero),
                        MetasCompraFacilitada.DescreverAsDuas(faixa, p.PositionId)));
                }
            }
        }

        var compras = await _db.AcademiaComprasFacilitadas.AsNoTracking()
            .Where(c => c.AcademiaId == academiaId && c.Status != StatusCompraFacilitada.Cancelada)
            .OrderByDescending(c => c.PedidaEm)
            .Select(c => new { Compra = c, Jogador = c.Jogador.Name, Comprador = c.Comprador.TeamName })
            .Take(30).ToListAsync(ct);
        var comprasDto = new List<AcademiaCompraFacilitadaDto>();
        var temporadaAtual = await AcademiaReceitas.TemporadaAsync(_db, ct);
        foreach (var x in compras)
        {
            var c = x.Compra;
            string? andamento = null;
            if (c.Status == StatusCompraFacilitada.Ativa && temporadaAtual == c.TemporadaMetas)
                andamento = "Até agora: " + (await AcademiaNegocios.AvaliarAsync(_db, c, ct)).Texto;
            string? metasTexto = null;
            if (c.Status is StatusCompraFacilitada.Pendente or StatusCompraFacilitada.Ativa)
            {
                var (faixa, posicao) = await AcademiaNegocios.FaixaEPosicaoAsync(_db, c, ct);
                metasTexto = MetasCompraFacilitada.DescreverAsDuas(faixa, posicao);
            }
            comprasDto.Add(new AcademiaCompraFacilitadaDto(c.CompraId, c.PlayerId, x.Jogador, c.CompradorId, x.Comprador, c.Status,
                c.ValorReferencia, c.ValorPago, c.Multa, c.TemporadaMetas, metasTexto, c.Resultado, c.PedidaEm,
                c.Status == StatusCompraFacilitada.Pendente && eu is not null && c.OutroSocioId == eu,
                c.Status == StatusCompraFacilitada.Pendente && (admin || (eu is not null && c.CompradorId == eu)), andamento));
        }

        var propostas = await _db.AcademiaPropostas.AsNoTracking()
            .Where(p => p.AcademiaId == academiaId && p.Status != StatusPropostaAcademia.Cancelada)
            .OrderBy(p => p.Status).ThenByDescending(p => p.CriadaEm)
            .Select(p => new { Proposta = p, Jogador = p.Jogador.Name, Comprador = p.Comprador.TeamName })
            .Take(30).ToListAsync(ct);

        return new AcademiaNegociosDto(souDono, protecao, motivo is null, motivo, livres, opcoes, comprasDto,
            propostas.Select(x => ParaDto(x.Proposta, x.Jogador, x.Comprador, conc, souDono ? eu : null, cbfvResponde: admin && conc is null)).ToList(), mercado);
    }
}

/// <summary>Ganchos dos negócios da academia usados por outros serviços (draft, transferências, virada). Não salvam, exceto a virada.</summary>
public static class AcademiaNegocios
{
    /// <summary>Atletas protegidos (confirmados) que continuam na academia: ficam fora do draft.</summary>
    public static IQueryable<int> ProtegidosNoDraft(this DraftDbContext db) =>
        db.AcademiaProtecoes
            .Where(p => p.ConfirmadaEm != null && p.ConsumidaEm == null
                        && db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.AcademiaId == p.AcademiaId && v.SaidaEm == null && !v.Complemento))
            .Select(p => p.PlayerId);

    /// <summary>O draft acabou: a proteção valia para ele e acaba (a do próximo draft é outra lista).</summary>
    public static async Task ConsumirProtecoesAsync(DraftDbContext db, DateTime agoraUtc, CancellationToken ct)
    {
        foreach (var p in await db.AcademiaProtecoes.Where(p => p.ConsumidaEm == null).ToListAsync(ct))
        {
            if (p.ConfirmadaEm is null) db.AcademiaProtecoes.Remove(p);
            else p.ConsumidaEm = agoraUtc;
        }
    }

    /// <summary>Divide um pagamento da compra facilitada: metade ao caixa da academia, metade ao outro sócio (sozinho: tudo à academia).</summary>
    internal static async Task RepartirCompraAsync(DraftDbContext db, AcademiaCompraFacilitada compra, Academia academia, Player player,
        decimal valor, string oQue, DateTime agoraUtc, int? temporada, CancellationToken ct)
    {
        var (paraAcademia, paraOutro) = AcademiasRegras.DividirCompraFacilitada(valor, compra.OutroSocioId is not null);
        var comprador = await db.Teams.Where(t => t.TeamId == compra.CompradorId).Select(t => t.TeamName).FirstAsync(ct);
        AcademiaReceitas.Movimentar(db, academia, paraAcademia, AcademiaReceitas.OrigemCompraFacilitada,
            $"{oQue} de {player.Name} pelo {comprador}: {AcademiaReceitas.Mi(valor)}{(paraOutro > 0 ? " (metade para a academia)" : "")}",
            agoraUtc, temporada, player.PlayerId, compra.CompradorId);
        if (compra.OutroSocioId is Guid outro && paraOutro > 0)
        {
            var time = await db.Teams.FirstAsync(t => t.TeamId == outro, ct);
            time.Budget = decimal.Round(time.Budget + paraOutro, 2, MidpointRounding.AwayFromZero);
            ExtratoCaixa.Lancar(db, outro, paraOutro, ExtratoCaixa.AcademiaCompra,
                $"Academia {academia.Nome}: {oQue.ToLowerInvariant()} de {player.Name} pelo {comprador} (sua metade)", agoraUtc);
            AvisosDoTime.Criar(db, outro, AvisosDoTime.Academia,
                $"{oQue} de {player.Name} pelo {comprador}: {AcademiaReceitas.Mi(paraOutro)} para o seu caixa.", "/minha-academia", agoraUtc);
        }
    }

    /// <summary>Potencial sugerido para quem ainda não tem: a conta da entrada na academia (idade e overall).</summary>
    public static int PotencialSugerido(Player p) => AcademiasDesenvolvimento.PotencialInicial(p.Overall, p.Age ?? AcademiasRegras.IdadeMaxima);

    /// <summary>Faixa do potencial do jogador. Sem potencial cadastrado: calcula pela idade e pelo overall (e grava, se <paramref name="gravar"/>).</summary>
    internal static async Task<FaixaPotencial> FaixaAsync(DraftDbContext db, Player p, bool gravar, DateTime agoraUtc, CancellationToken ct)
    {
        var pot = await db.AcademiaPotenciais.Where(x => x.PlayerId == p.PlayerId).Select(x => (int?)x.Potencial).FirstOrDefaultAsync(ct);
        if (pot is null && gravar && db.AcademiaPotenciais.Local.All(x => x.PlayerId != p.PlayerId))
            db.AcademiaPotenciais.Add(AcademiaDesenvolvimentoService.NovoPotencial(p.PlayerId, p.Overall, p.Age ?? AcademiasRegras.IdadeMaxima, agoraUtc));
        return MetasCompraFacilitada.Faixa(pot ?? PotencialSugerido(p));
    }

    /// <summary>Faixa e posição das metas: as gravadas na compra; nas compras de antes das metas novas, o potencial e a posição de agora.</summary>
    internal static async Task<(FaixaPotencial Faixa, int? PosicaoId)> FaixaEPosicaoAsync(DraftDbContext db, AcademiaCompraFacilitada c, CancellationToken ct)
    {
        if (c.Faixa is FaixaPotencial f && c.PosicaoId is not null) return (f, c.PosicaoId);
        var p = await db.Players.AsNoTracking().FirstAsync(x => x.PlayerId == c.PlayerId, ct);
        return (c.Faixa ?? await FaixaAsync(db, p, false, DateTime.UtcNow, ct), c.PosicaoId ?? p.PositionId);
    }

    /// <summary>Divisão do clube na temporada das metas (sem liga dessa temporada ainda: a mais recente).</summary>
    private static async Task<Divisao?> DivisaoNaTemporadaAsync(DraftDbContext db, Guid teamId, int temporada, CancellationToken ct) =>
        await db.LigaTimes.AsNoTracking()
            .Where(lt => lt.TimeId == teamId && lt.Liga.Temporada == temporada && lt.Liga.Tipo == TipoCompetition.Liga
                         && (lt.Liga.Divisao == Divisao.SerieA || lt.Liga.Divisao == Divisao.SerieB))
            .Select(lt => (Divisao?)lt.Liga.Divisao).FirstOrDefaultAsync(ct)
        ?? await AcademiaReputacoes.DivisaoDoClubeAsync(db, teamId, ct);

    /// <summary>
    /// Confere as metas de uma compra facilitada com os jogos encerrados da temporada das metas (Série A/B, Copa e Supercopa;
    /// Liga de Base fora). Jogo = titular ou entrou pelo clube comprador.
    /// </summary>
    internal static async Task<MetasCompraFacilitada.Resultado> AvaliarAsync(DraftDbContext db, AcademiaCompraFacilitada c, CancellationToken ct)
    {
        var t = c.TemporadaMetas;
        var (faixa, posicao) = await FaixaEPosicaoAsync(db, c, ct);
        var serieB = await DivisaoNaTemporadaAsync(db, c.CompradorId, t, ct) == Divisao.SerieB;
        var metas = MetasCompraFacilitada.Para(faixa, posicao, serieB);

        var partidas = await db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada && p.Rodada.Liga.Temporada == t
                        && (p.TimeCasaId == c.CompradorId || p.TimeForaId == c.CompradorId))
            .Select(p => new { p.PartidaId, Sofridos = p.TimeCasaId == c.CompradorId ? p.GolsFora : p.GolsCasa })
            .ToListAsync(ct);
        var ids = partidas.Select(p => p.PartidaId).ToList();
        var titular = await db.LigaEscalacoes.AsNoTracking()
            .Where(e => e.Titular && e.TimeId == c.CompradorId && e.JogadorId == c.PlayerId && ids.Contains(e.PartidaId))
            .Select(e => e.PartidaId).ToListAsync(ct);
        var eventos = await db.LigaEventos.AsNoTracking()
            .Where(e => e.TimeId == c.CompradorId && ids.Contains(e.PartidaId)
                        && ((e.Tipo == TipoEvento.Substituicao && e.JogadorId == c.PlayerId)
                            || (e.Tipo == TipoEvento.Gol && (e.JogadorId == c.PlayerId || e.AssistenteId == c.PlayerId))))
            .Select(e => new { e.PartidaId, e.Tipo }).ToListAsync(ct);
        var jogou = titular.Concat(eventos.Where(e => e.Tipo == TipoEvento.Substituicao).Select(e => e.PartidaId)).ToHashSet();
        var golsEAssistencias = eventos.Count(e => e.Tipo == TipoEvento.Gol);
        var semSofrer = partidas.Count(p => jogou.Contains(p.PartidaId) && p.Sofridos == 0);
        var notas = await db.LigaNotasJogadores.AsNoTracking()
            .Where(n => n.JogadorId == c.PlayerId && n.TimeId == c.CompradorId && ids.Contains(n.PartidaId))
            .Select(n => n.Nota).ToListAsync(ct);

        return MetasCompraFacilitada.Avaliar(metas, new MetasCompraFacilitada.Feito(jogou.Count, notas, golsEAssistencias, semSofrer));
    }

    /// <summary>Cobra a multa (os outros 50%) e reparte como a compra. Pode deixar o caixa do comprador negativo.</summary>
    private static async Task MultarAsync(DraftDbContext db, AcademiaCompraFacilitada c, string motivo, DateTime agoraUtc, CancellationToken ct)
    {
        var multa = Math.Max(0m, c.ValorReferencia - c.ValorPago);
        var player = await db.Players.FirstAsync(p => p.PlayerId == c.PlayerId, ct);
        var academia = await db.Academias.FirstAsync(a => a.AcademiaId == c.AcademiaId, ct);
        var comprador = await db.Teams.FirstAsync(t => t.TeamId == c.CompradorId, ct);
        var temporada = await AcademiaReceitas.TemporadaAsync(db, ct);
        if (multa > 0)
        {
            comprador.Budget = decimal.Round(comprador.Budget - multa, 2, MidpointRounding.AwayFromZero);
            ExtratoCaixa.Lancar(db, comprador.TeamId, -multa, ExtratoCaixa.AcademiaCompra,
                $"Multa da compra facilitada de {player.Name} (academia {academia.Nome}): {motivo}", agoraUtc);
            await RepartirCompraAsync(db, c, academia, player, multa, "Multa da compra facilitada", agoraUtc, temporada, ct);
        }
        c.Status = StatusCompraFacilitada.Multada;
        c.Multa = multa;
        c.ConferidaEm = agoraUtc;
        c.Resultado = motivo.Length > 500 ? motivo[..497] + "..." : motivo;
        AvisosDoTime.Criar(db, comprador.TeamId, AvisosDoTime.Academia,
            $"Compra facilitada de {player.Name}: {motivo}. Multa de {AcademiaReceitas.Mi(multa)} paga.", "/minha-academia", agoraUtc);
    }

    /// <summary>O comprador vendeu/trocou o jogador antes de as metas serem conferidas: paga a multa na hora.</summary>
    public static async Task SaiuDoCompradorAsync(DraftDbContext db, int playerId, Guid deTeamId, string como, DateTime agoraUtc, CancellationToken ct)
    {
        var compra = await db.AcademiaComprasFacilitadas.FirstOrDefaultAsync(c => c.PlayerId == playerId && c.CompradorId == deTeamId
            && c.Status == StatusCompraFacilitada.Ativa && c.ConferidaEm == null, ct);
        if (compra is null) return;
        await MultarAsync(db, compra, $"saiu do clube antes de cumprir as metas ({como})", agoraUtc, ct);
    }

    /// <summary>Virada: confere as metas das compras facilitadas da temporada que acabou. Salva.</summary>
    public static async Task ConferirMetasAsync(DraftDbContext db, int temporada, DateTime agoraUtc, DateTime agoraBrasilia, CancellationToken ct)
    {
        var compras = await db.AcademiaComprasFacilitadas
            .Where(c => c.Status == StatusCompraFacilitada.Ativa && c.ConferidaEm == null && c.TemporadaMetas <= temporada)
            .ToListAsync(ct);
        foreach (var c in compras)
        {
            var r = await AvaliarAsync(db, c, ct);
            if (c.Faixa is null || c.PosicaoId is null)
                (c.Faixa, c.PosicaoId) = await FaixaEPosicaoAsync(db, c, ct);
            if (r.Cumpriu)
            {
                c.Status = StatusCompraFacilitada.Cumprida;
                c.ConferidaEm = agoraUtc;
                c.Resultado = r.Texto;
                var nome = await db.Players.Where(p => p.PlayerId == c.PlayerId).Select(p => p.Name).FirstAsync(ct);
                AvisosDoTime.Criar(db, c.CompradorId, AvisosDoTime.Academia,
                    $"Compra facilitada de {nome}: metas cumpridas, não paga mais nada ({r.Texto}).", "/minha-academia", agoraUtc);
            }
            else
                await MultarAsync(db, c, $"metas não cumpridas na temporada {c.TemporadaMetas} — {r.Texto}", agoraUtc, ct);
        }
        // Pedidos e propostas que ficaram sem resposta não passam de temporada.
        foreach (var c in await db.AcademiaComprasFacilitadas.Where(c => c.Status == StatusCompraFacilitada.Pendente && c.TemporadaMetas <= temporada).ToListAsync(ct))
        {
            c.Status = StatusCompraFacilitada.Cancelada;
            c.RespondidaEm = agoraUtc;
        }
        await db.SaveChangesAsync(ct);
    }
}
