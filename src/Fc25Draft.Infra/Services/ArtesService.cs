using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Extensions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <inheritdoc cref="IArtesService"/>
public class ArtesService : IArtesService
{
    /// <summary>Um pedido entregue tantas vezes sem resposta do agente vira "falhou" (o admin manda refazer).</summary>
    private const int MaximoDeEntregas = 3;

    // Draft: até a 3ª escolha, uma arte cada; depois, de 5 em 5 até o fim (4–8, 9–13, 14–18...; o último bloco
    // fecha com a última escolha do draft).
    private const int UltimaIndividual = 3;
    private const int TamanhoDoGrupo = 5;

    private static readonly TransferType[] TiposDeContratacao =
        [TransferType.MarketAuction, TransferType.TeamSale, TransferType.TeamTrade, TransferType.Loan, TransferType.LoanPurchase];

    private readonly DraftDbContext _db;
    private readonly ILigaTemporadaService? _temporadas;
    private readonly TimeProvider _time;

    public ArtesService(DraftDbContext db, ILigaTemporadaService? temporadas = null, TimeProvider? time = null)
    {
        _db = db;
        _temporadas = temporadas;
        _time = time ?? TimeProvider.System;
    }

    private DateTime AgoraUtc => _time.GetUtcNow().UtcDateTime;

    // ── Para o agente ────────────────────────────────────────────────────────

    /// <summary>O nome de cada tipo na API (o mesmo do campo Tipo do pedido entregue).</summary>
    public static readonly IReadOnlyDictionary<string, TipoPedidoArte[]> TiposPorNome = new Dictionary<string, TipoPedidoArte[]>
    {
        ["premio"] = [TipoPedidoArte.Premio],
        ["contratacao"] = [TipoPedidoArte.Contratacao],
        ["draft"] = [TipoPedidoArte.DraftEscolha],
        ["draft-grupo"] = [TipoPedidoArte.DraftGrupo],
        ["selecao"] = [TipoPedidoArte.SelecaoRodada],
        ["aposentadoria"] = [TipoPedidoArte.Aposentadoria],
        ["hattrick"] = [TipoPedidoArte.HatTrick],
        ["campeao"] = [TipoPedidoArte.Campeao],
        ["acesso"] = [TipoPedidoArte.Acesso],
        ["artilharia"] = [TipoPedidoArte.Artilharia],
        ["halldafama"] = [TipoPedidoArte.HallDaFama],
        ["rodada"] = [TipoPedidoArte.Rodada]
    };

    /// <summary>Tipos que só vão para quem pede pelo nome: o Artista que já existia não sabe desenhar.</summary>
    private static readonly TipoPedidoArte[] SoQuandoPedidos = [TipoPedidoArte.Rodada];

    public async Task<IReadOnlyList<PedidoArteDto>> PendentesAsync(IReadOnlyCollection<string>? tipos, CancellationToken ct)
    {
        await ProcurarAsync(ct);

        var filtro = tipos is { Count: > 0 }
            ? tipos.SelectMany(t => TiposPorNome.GetValueOrDefault(t.Trim().ToLowerInvariant(), [])).Distinct().ToArray()
            : null;
        if (filtro is { Length: 0 }) return [];

        var fila = _db.PedidosArte.Where(p => p.Situacao == SituacaoPedidoArte.Pendente);
        fila = filtro is null
            ? fila.Where(p => !SoQuandoPedidos.Contains(p.Tipo))
            : fila.Where(p => filtro.Contains(p.Tipo));
        var pedidos = await fila
            .OrderBy(p => p.CriadoEmUtc)
            .Take(10)
            .ToListAsync(ct);

        var saida = new List<PedidoArteDto>();
        foreach (var pedido in pedidos)
        {
            if (pedido.Tentativas >= MaximoDeEntregas)
            {
                pedido.Situacao = SituacaoPedidoArte.Falhou;
                pedido.Erro ??= $"Entregue {pedido.Tentativas} vezes ao agente sem resposta.";
                continue;
            }

            var dto = pedido.Tipo switch
            {
                TipoPedidoArte.Premio => await MontarPremioAsync(pedido, ct),
                TipoPedidoArte.Contratacao => await MontarContratacaoAsync(pedido, ct),
                TipoPedidoArte.SelecaoRodada => await MontarSelecaoAsync(pedido, ct),
                TipoPedidoArte.Aposentadoria => await MontarAposentadoriaAsync(pedido, ct),
                TipoPedidoArte.HatTrick => await MontarHatTrickAsync(pedido, ct),
                TipoPedidoArte.Campeao => await MontarCampeaoAsync(pedido, ct),
                TipoPedidoArte.Acesso => await MontarAcessoAsync(pedido, ct),
                TipoPedidoArte.Artilharia => await MontarArtilhariaAsync(pedido, ct),
                TipoPedidoArte.HallDaFama => await MontarHallDaFamaAsync(pedido, ct),
                TipoPedidoArte.Rodada => await MontarRodadaAsync(pedido, ct),
                _ => await MontarDraftAsync(pedido, ct)
            };
            if (dto is null)
            {
                pedido.Situacao = SituacaoPedidoArte.Descartado;
                pedido.Erro = pedido.Tipo == TipoPedidoArte.Rodada
                    ? "A rodada não existe mais ou não tem jogo encerrado."
                    : "O prêmio ou a transferência não existe mais.";
                continue;
            }

            pedido.Tentativas++;
            pedido.EntregueEmUtc = AgoraUtc;
            saida.Add(dto with { Refeito = pedido.Refeito });
        }

        await _db.SaveChangesAsync(ct);
        return saida;
    }

    public async Task ConcluirAsync(Guid pedidoId, bool ok, string? erro, CancellationToken ct)
    {
        var pedido = await AcharAsync(pedidoId, ct);
        pedido.Situacao = ok ? SituacaoPedidoArte.Feito : SituacaoPedidoArte.Falhou;
        pedido.Erro = ok ? null : Cortar(erro ?? "O agente não disse o motivo.", 1000);
        pedido.ConcluidoEmUtc = AgoraUtc;
        await _db.SaveChangesAsync(ct);
    }

    // ── Achar o que merece arte ──────────────────────────────────────────────

    public async Task<int> ProcurarAsync(CancellationToken ct)
    {
        var cfg = await _db.ArtesConfig.AsNoTracking().FirstOrDefaultAsync(ct);
        if (cfg is null || !cfg.Ligado) return 0;

        var chaves = (await _db.PedidosArte.AsNoTracking().Select(p => p.Chave).ToListAsync(ct)).ToHashSet();
        var novos = new List<PedidoArte>();

        // Prêmios: os vencedores da última temporada publicada.
        var ultimaPublicada = await _db.VotacoesPremios.AsNoTracking()
            .Where(v => v.Situacao == SituacaoVotacao.Publicada)
            .OrderByDescending(v => v.Temporada)
            .Select(v => (int?)v.Temporada)
            .FirstOrDefaultAsync(ct);
        if (ultimaPublicada is int temporada)
        {
            var vencedores = await _db.PremiosCandidatos.AsNoTracking()
                .Where(c => c.Temporada == temporada && c.Vencedor)
                .Select(c => new
                {
                    c.CandidatoId,
                    c.Categoria,
                    Nome = c.Player != null ? c.Player.Name : c.Treinador != null ? c.Treinador.Nome : "?"
                })
                .ToListAsync(ct);
            var ordem = PremiosTemporada.Todas.Select(r => r.Categoria).ToList();
            foreach (var v in vencedores.OrderBy(v => ordem.IndexOf(v.Categoria)))
            {
                var chave = $"premio:{v.CandidatoId}";
                if (chaves.Contains(chave)) continue;
                novos.Add(Novo(TipoPedidoArte.Premio, chave, v.CandidatoId,
                    $"{PremiosTemporada.De(v.Categoria).Sigla} {temporada} · {v.Nome}"));
            }
        }

        // Contratações: depois de ligado, as que passam do valor ou do over mínimo.
        var desde = cfg.TransferenciasDesdeUtc ?? AgoraUtc;
        var transferencias = await _db.TransferHistories.AsNoTracking()
            .Where(t => t.PerformedAtUtc >= desde && TiposDeContratacao.Contains(t.Type) && t.ToTeamId != null && t.Player.InativoEm == null)
            .Select(t => new
            {
                t.TransferId,
                t.Type,
                t.Amount,
                t.PerformedAtUtc,
                Jogador = t.Player.Name,
                Over = t.Player.Overall,
                Para = t.ToTeam != null ? t.ToTeam.TeamName : "?"
            })
            .ToListAsync(ct);
        foreach (var t in transferencias.OrderBy(t => t.PerformedAtUtc))
        {
            if (!ArtesRegras.ContratacaoMereceArte(t.Amount, t.Over, cfg.ValorMinimo, cfg.OverMinimo)) continue;
            var chave = $"transferencia:{t.TransferId}";
            if (chaves.Contains(chave)) continue;
            var valor = t.Amount is decimal a && a > 0 ? $" ({ArtesRegras.Valor(a)})" : "";
            var seta = t.Type == TransferType.Loan ? "⇢" : "→";
            novos.Add(Novo(TipoPedidoArte.Contratacao, chave, t.TransferId, $"{t.Jogador} {seta} {t.Para}{valor} · over {t.Over}"));
        }

        // Draft: as 3 primeiras escolhas, uma arte cada; depois um bloco de 5 por vez, quando a última dele sai.
        var escolhas = await _db.DraftPicks.AsNoTracking()
            .Where(p => p.PlayerId != null && p.PickedAtUtc >= desde)
            .Select(p => new { p.DraftId, p.OverallPick, Jogador = p.Player!.Name, Clube = p.Team.TeamName, NomeDraft = p.Draft.Name })
            .ToListAsync(ct);
        var draftIds = escolhas.Select(e => e.DraftId).Distinct().ToList();
        var todas = await _db.DraftPicks.AsNoTracking()
            .Where(p => draftIds.Contains(p.DraftId))
            .Select(p => new { p.DraftId, p.OverallPick, Feita = p.PlayerId != null })
            .ToListAsync(ct);
        foreach (var e in escolhas.Where(e => e.OverallPick <= UltimaIndividual).OrderBy(e => e.OverallPick))
        {
            var chave = $"draft:{e.DraftId}:{e.OverallPick}";
            if (chaves.Contains(chave)) continue;
            novos.Add(Novo(TipoPedidoArte.DraftEscolha, chave, e.DraftId,
                $"{e.NomeDraft} · {e.OverallPick}ª escolha · {e.Jogador} ({e.Clube})"));
        }
        foreach (var draftId in draftIds)
        {
            var picks = todas.Where(p => p.DraftId == draftId).ToList();
            var ultima = picks.Max(p => p.OverallPick);
            var nome = escolhas.First(e => e.DraftId == draftId).NomeDraft;
            foreach (var (de, ate) in ArtesRegras.BlocosDoDraft(UltimaIndividual, TamanhoDoGrupo, ultima))
            {
                var bloco = picks.Where(p => p.OverallPick >= de && p.OverallPick <= ate).ToList();
                if (bloco.Count == 0 || !bloco.All(p => p.Feita)) continue;
                // só blocos com alguma escolha feita depois de ligar (nada de arte de draft antigo)
                if (!escolhas.Any(e => e.DraftId == draftId && e.OverallPick >= de && e.OverallPick <= ate)) continue;
                var chave = $"draft:{draftId}:{de}-{ate}";
                if (chaves.Contains(chave)) continue;
                novos.Add(Novo(TipoPedidoArte.DraftGrupo, chave, draftId, $"{nome} · escolhas {de} a {ate}"));
            }
        }

        // Seleção da rodada: rodada de liga (Série A, Série B) ou da fase de liga da Copa com todos os jogos
        // encerrados, o último depois de ligar. Mata-mata, jogo decisivo e a liga de base (só vitrine do draft) não geram arte.
        var rodadas = await _db.LigaRodadas.AsNoTracking().SemBase()
            .Where(r => (r.Liga.Tipo == TipoCompetition.Liga
                         || (r.Liga.Tipo == TipoCompetition.Copa && r.Liga.FormatoCopa == FormatoCopa.FaseDeLiga))
                        && r.Numero > 0 && !r.Desempate && r.Partidas.Any()  // -2 = playoff de acesso; ≤ 0 = mata-mata
                        && r.Partidas.All(p => p.Status == PartidaStatus.Encerrada)
                        && r.Partidas.Max(p => p.EncerradaEm) >= desde)
            .Select(r => new
            {
                r.RodadaId,
                r.Numero,
                Liga = r.Liga.Nome,
                Notas = _db.LigaNotasJogadores.Count(n => n.Partida.RodadaId == r.RodadaId)
            })
            .ToListAsync(ct);
        foreach (var r in rodadas.Where(r => r.Notas >= 11).OrderBy(r => r.Numero))
        {
            var chave = $"selecao:{r.RodadaId}";
            if (chaves.Contains(chave)) continue;
            novos.Add(Novo(TipoPedidoArte.SelecaoRodada, chave, r.RodadaId, $"Seleção da {r.Numero}ª rodada · {r.Liga}"));
        }

        // Resultados e classificação: a mesma rodada encerrada (não depende das notas).
        foreach (var r in rodadas.OrderBy(r => r.Numero))
        {
            var chave = $"rodada:{r.RodadaId}";
            if (chaves.Contains(chave)) continue;
            novos.Add(Novo(TipoPedidoArte.Rodada, chave, r.RodadaId, $"Resultados e classificação da {r.Numero}ª rodada · {r.Liga}"));
        }

        await ProcurarMaisAsync(desde, chaves, novos, ct);

        if (novos.Count == 0) return 0;
        _db.PedidosArte.AddRange(novos);
        await _db.SaveChangesAsync(ct);
        return novos.Count;
    }

    private PedidoArte Novo(TipoPedidoArte tipo, string chave, Guid referencia, string titulo) => new()
    {
        PedidoArteId = Guid.NewGuid(),
        Chave = chave,
        Tipo = tipo,
        ReferenciaId = referencia,
        Titulo = Cortar(titulo, 200),
        Situacao = SituacaoPedidoArte.Pendente,
        CriadoEmUtc = AgoraUtc
    };

    // ── Montar os dados da arte ──────────────────────────────────────────────

    private async Task<PedidoArteDto?> MontarPremioAsync(PedidoArte pedido, CancellationToken ct)
    {
        var c = await _db.PremiosCandidatos.AsNoTracking()
            .Where(x => x.CandidatoId == pedido.ReferenciaId)
            .Select(x => new
            {
                x.Categoria,
                x.Temporada,
                x.PlayerId,
                x.TreinadorId,
                x.Resumo,
                Jogador = x.Player != null ? x.Player.Name : null,
                Treinador = x.Treinador != null ? x.Treinador.Nome : null,
                x.TimeId,
                Clube = x.Time != null ? x.Time.TeamName : null
            })
            .FirstOrDefaultAsync(ct);
        if (c is null) return null;

        var votos = await _db.PremiosVotos.CountAsync(v => v.CandidatoId == pedido.ReferenciaId, ct);
        var regra = PremiosTemporada.De(c.Categoria);
        string? foto = null;
        if (c.PlayerId is int playerId && await _db.FotosJogadores.AnyAsync(f => f.PlayerId == playerId, ct))
            foto = $"/fotos/jogadores/{playerId}";
        else if (c.TreinadorId is Guid treinadorId
                 && await _db.PerfisTreinadores.AnyAsync(p => p.TreinadorId == treinadorId && p.Imagem != null, ct))
            foto = $"/fotos/treinadores/{treinadorId}";

        var numero = c.PlayerId is int jogadorId && c.TimeId is Guid timeId ? await NumeroAsync(jogadorId, timeId, ct) : null;
        var premio = new PremioArteDto(
            regra.Sigla, regra.Nome, c.Temporada, c.Jogador ?? c.Treinador ?? "?", c.Clube,
            numero, votos, c.Resumo, Treinador: c.TreinadorId is not null, foto);
        return new PedidoArteDto(pedido.PedidoArteId, "premio", pedido.Titulo, premio, null);
    }

    private async Task<PedidoArteDto?> MontarContratacaoAsync(PedidoArte pedido, CancellationToken ct)
    {
        var t = await _db.TransferHistories.AsNoTracking()
            .Where(x => x.TransferId == pedido.ReferenciaId)
            .Select(x => new
            {
                x.Type,
                x.Amount,
                x.PlayerId,
                x.ToTeamId,
                Nome = x.Player.Name,
                Over = x.Player.Overall,
                Posicao = x.Player.Position.Name,
                De = x.FromTeam != null ? x.FromTeam.TeamName : null,
                Para = x.ToTeam != null ? x.ToTeam.TeamName : null
            })
            .FirstOrDefaultAsync(ct);
        if (t?.Para is null) return null;

        var foto = await _db.FotosJogadores.AnyAsync(f => f.PlayerId == t.PlayerId, ct) ? $"/fotos/jogadores/{t.PlayerId}" : null;
        var numero = t.ToTeamId is Guid para ? await NumeroAsync(t.PlayerId, para, ct) : null;
        var contratacao = new ContratacaoArteDto(
            Emprestimo: t.Type == TransferType.Loan, t.Nome, t.Para, t.De,
            t.Amount is decimal a && a > 0 ? a : null, numero, t.Over, t.Posicao, foto);
        return new PedidoArteDto(pedido.PedidoArteId, "contratacao", pedido.Titulo, null, contratacao);
    }

    private async Task<PedidoArteDto?> MontarDraftAsync(PedidoArte pedido, CancellationToken ct)
    {
        // a chave diz qual: "draft:{DraftId}:2" ou "draft:{DraftId}:4-8"
        var faixa = pedido.Chave.Split(':').Last().Split('-');
        if (!int.TryParse(faixa[0], out var de)) return null;
        var ate = faixa.Length > 1 && int.TryParse(faixa[1], out var a) ? a : de;

        var draft = await _db.Drafts.AsNoTracking()
            .Where(d => d.DraftId == pedido.ReferenciaId)
            .Select(d => new { d.Name, d.Temporada })
            .FirstOrDefaultAsync(ct);
        if (draft is null) return null;

        var picks = await _db.DraftPicks.AsNoTracking()
            .Where(p => p.DraftId == pedido.ReferenciaId && p.OverallPick >= de && p.OverallPick <= ate && p.PlayerId != null)
            .OrderBy(p => p.OverallPick)
            .Select(p => new
            {
                p.OverallPick,
                p.RoundNumber,
                p.TeamId,
                PlayerId = p.PlayerId!.Value,
                Nome = p.Player!.Name,
                Over = p.Player.Overall,
                Posicao = p.Player.Position.Name,
                Idade = p.Player.Age,
                Clube = p.Team.TeamName
            })
            .ToListAsync(ct);
        if (picks.Count == 0) return null;

        var jogadores = picks.Select(p => p.PlayerId).ToList();
        var comFoto = (await _db.FotosJogadores.AsNoTracking()
            .Where(f => jogadores.Contains(f.PlayerId))
            .Select(f => f.PlayerId).ToListAsync(ct)).ToHashSet();
        var lista = new List<EscolhaDraftArteDto>();
        foreach (var p in picks)
        {
            lista.Add(new EscolhaDraftArteDto(p.OverallPick, p.RoundNumber, p.Nome, p.Clube, p.Over, p.Posicao, p.Idade,
                await NumeroAsync(p.PlayerId, p.TeamId, ct), comFoto.Contains(p.PlayerId) ? $"/fotos/jogadores/{p.PlayerId}" : null));
        }

        var tipo = pedido.Tipo == TipoPedidoArte.DraftGrupo ? "draft-grupo" : "draft";
        return new PedidoArteDto(pedido.PedidoArteId, tipo, pedido.Titulo, null, null,
            new DraftArteDto(draft.Name, draft.Temporada, lista));
    }

    private async Task<PedidoArteDto?> MontarSelecaoAsync(PedidoArte pedido, CancellationToken ct)
    {
        var rodada = await _db.LigaRodadas.AsNoTracking()
            .Where(r => r.RodadaId == pedido.ReferenciaId)
            .Select(r => new { r.Numero, Liga = r.Liga.Nome, r.Liga.Temporada })
            .FirstOrDefaultAsync(ct);
        if (rodada is null) return null;

        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.RodadaId == pedido.ReferenciaId)
            .Select(p => p.PartidaId)
            .ToListAsync(ct);
        var eventos = await _db.LigaEventos.AsNoTracking()
            .Where(e => partidas.Contains(e.PartidaId) && e.Tipo == TipoEvento.Gol)
            .Select(e => new { e.JogadorId, e.AssistenteId })
            .ToListAsync(ct);

        // A mesma seleção do site (formação e posição do jogo na regra nova; 4-3-3 nas rodadas de antes).
        var escolhidos = (await SelecoesDasRodadas.MontarAsync(_db, n => n.Partida.RodadaId == pedido.ReferenciaId, ct))
            .GetValueOrDefault(pedido.ReferenciaId)?.Escolhidos ?? [];
        if (escolhidos.Count < 11) return null;

        var usados = escolhidos.Select(e => e.Jogador.JogadorId).ToHashSet();
        var comFoto = (await _db.FotosJogadores.AsNoTracking()
            .Where(f => usados.Contains(f.PlayerId)).Select(f => f.PlayerId).ToListAsync(ct)).ToHashSet();
        // craque: maior nota, depois melhor em campo, depois gols
        var craqueId = escolhidos
            .OrderByDescending(e => e.Jogador.Nota)
            .ThenByDescending(e => e.Jogador.MelhorEmCampo)
            .ThenByDescending(e => eventos.Count(ev => ev.JogadorId == e.Jogador.JogadorId))
            .First().Jogador.JogadorId;
        var jogadores = new List<JogadorSelecaoDto>();
        foreach (var e in escolhidos)
        {
            var j = e.Jogador;
            jogadores.Add(new JogadorSelecaoDto(j.PositionId.ToPositionSigla(), j.Nome, j.TimeNome, j.Nota,
                eventos.Count(ev => ev.JogadorId == j.JogadorId), eventos.Count(ev => ev.AssistenteId == j.JogadorId),
                Craque: j.JogadorId == craqueId,
                await NumeroAsync(j.JogadorId, j.TimeId, ct), comFoto.Contains(j.JogadorId) ? $"/fotos/jogadores/{j.JogadorId}" : null,
                (int)e.Linha));
        }

        return new PedidoArteDto(pedido.PedidoArteId, "selecao", pedido.Titulo, null, null, null,
            new SelecaoArteDto(rodada.Liga, rodada.Numero, rodada.Temporada, jogadores,
                SelecaoDaRodada.NomeDaFormacao(escolhidos.Select(e => e.Linha))));
    }

    private async Task<PedidoArteDto?> MontarRodadaAsync(PedidoArte pedido, CancellationToken ct)
    {
        var rodada = await _db.LigaRodadas.AsNoTracking()
            .Where(r => r.RodadaId == pedido.ReferenciaId)
            .Select(r => new
            {
                r.Numero, r.LigaId, Liga = r.Liga.Nome, r.Liga.Temporada, r.Liga.Tipo, r.Liga.Divisao,
                r.Liga.VagasDiretas, r.Liga.VagasPlayoff, r.Liga.FormatoCopa
            })
            .FirstOrDefaultAsync(ct);
        if (rodada is null) return null;

        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.RodadaId == pedido.ReferenciaId && p.Status == PartidaStatus.Encerrada)
            .OrderBy(p => p.DataHora ?? p.EncerradaEm)
            .Select(p => new
            {
                p.PartidaId, p.TimeCasaId, Casa = p.TimeCasa.TeamName, Fora = p.TimeFora.TeamName, p.GolsCasa, p.GolsFora,
                p.IsWO, Penaltis = p.TemPenaltis && p.PenaltisVencedor != null ? p.PenaltisVencedor.TeamName : null
            })
            .ToListAsync(ct);
        if (partidas.Count == 0) return null;

        // Gol contra vem com o TimeId de quem foi beneficiado: fica do lado que ganhou o gol.
        var ids = partidas.Select(p => p.PartidaId).ToList();
        var gols = await _db.LigaEventos.AsNoTracking()
            .Where(e => ids.Contains(e.PartidaId) && (e.Tipo == TipoEvento.Gol || e.Tipo == TipoEvento.GolContra))
            .OrderBy(e => e.Minuto).ThenBy(e => e.CriadoEm)
            .Select(e => new { e.PartidaId, e.TimeId, e.Minuto, e.Tipo, Nome = e.Jogador.Name })
            .ToListAsync(ct);
        var jogos = partidas.Select(p => new JogoRodadaArteDto(p.Casa, p.Fora, p.GolsCasa, p.GolsFora, p.IsWO, p.Penaltis,
            gols.Where(g => g.PartidaId == p.PartidaId)
                .Select(g => new GolRodadaArteDto(g.Nome, g.Minuto, g.TimeId == p.TimeCasaId ? "casa" : "fora",
                    g.Tipo == TipoEvento.GolContra))
                .ToList())).ToList();

        // Tabela do site como está agora; diz até que rodada ela já conta.
        var tabela = await new LigaPublicService(_db).GetClassificacaoAsync(rodada.LigaId, ct);
        var faseDeLiga = rodada.Tipo == TipoCompetition.Copa && rodada.FormatoCopa == FormatoCopa.FaseDeLiga;
        List<LinhaTabelaArteDto> linhas;
        List<ZonaArteDto> zonas;
        if (faseDeLiga)
        {
            // Copa: a mesma ordem e as mesmas faixas da tela (1º–4º quartas, 5º–12º playoff, o resto fora).
            var decisivos = await JogosDecisivosAsync(rodada.LigaId, ct);
            static DesempateStats Stats(LigaClassificacaoItemDto c) => new(c.Pontos, c.Vitorias, c.SaldoGols, c.GolsPro);
            var ordenados = CopaTabela.Ordenar(tabela, true, c => c.TimeId, Stats, decisivos);
            var posicoes = CopaTabela.Posicoes(ordenados, true, c => c.TimeId, Stats, decisivos);
            linhas = ordenados.Select((c, i) => new LinhaTabelaArteDto(posicoes[i], c.TimeNome, c.Pontos, c.Jogos, c.Vitorias,
                    c.Empates, c.Derrotas, c.GolsPro, c.GolsContra, c.SaldoGols, c.PontosDescontados,
                    NomeDaFaixa(CopaTabela.FaixaDa(posicoes[i], true))))
                .ToList();
            zonas = ordenados.Select((_, i) => CopaTabela.FaixaDa(posicoes[i], true)).Distinct()
                .Select(f => new ZonaArteDto(NomeDaFaixa(f), CopaTabela.Rotulo(f, true)))
                .ToList();
        }
        else
        {
            var regra = LigaRegraZonas.De(rodada.Tipo, rodada.Divisao, rodada.VagasDiretas, rodada.VagasPlayoff);
            linhas = tabela.Select(c => new LinhaTabelaArteDto(c.Posicao, c.TimeNome, c.Pontos, c.Jogos, c.Vitorias,
                    c.Empates, c.Derrotas, c.GolsPro, c.GolsContra, c.SaldoGols, c.PontosDescontados,
                    NomeDaZona(LigaZonas.Zona(regra, c.Posicao, tabela.Count))))
                .ToList();
            zonas = LigaZonas.ZonasDaTabela(regra, tabela.Count)
                .Select(z => new ZonaArteDto(NomeDaZona(z)!, LigaZonas.Rotulo(z)))
                .ToList();
        }

        var numeros = await _db.LigaRodadas.AsNoTracking()
            .Where(r => r.LigaId == rodada.LigaId && r.Numero > 0 && !r.Desempate)
            .Select(r => new { r.Numero, Jogou = r.Partidas.Any(p => p.Status == PartidaStatus.Encerrada) })
            .ToListAsync(ct);
        var ateRodada = numeros.Where(n => n.Jogou).Select(n => n.Numero).DefaultIfEmpty(rodada.Numero).Max();

        var divisao = rodada.Divisao switch { Divisao.SerieA => "Série A", Divisao.SerieB => "Série B", _ => null };
        var dto = new RodadaArteDto(rodada.Liga, divisao, rodada.Temporada, rodada.Numero, numeros.Count, jogos, linhas,
            zonas, Math.Max(ateRodada, rodada.Numero), faseDeLiga ? "Fase de liga" : null);
        return new PedidoArteDto(pedido.PedidoArteId, "rodada", pedido.Titulo, null, null, Rodada: dto);
    }

    /// <summary>Jogos decisivos encerrados da Copa: o vencedor fica à frente de quem estava empatado com ele.</summary>
    private async Task<JogosDecisivos> JogosDecisivosAsync(Guid ligaId, CancellationToken ct)
    {
        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Rodada.LigaId == ligaId && p.Rodada.Desempate && p.Status == PartidaStatus.Encerrada)
            .Select(p => new { p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId })
            .ToListAsync(ct);
        var resultados = new List<(Guid, Guid)>();
        foreach (var j in jogos)
            if (LigaDesempate.VencedorDoJogoDecisivo(j.TimeCasaId, j.TimeForaId, j.GolsCasa, j.GolsFora, j.TemPenaltis, j.PenaltisVencedorId) is Guid v)
                resultados.Add((v, v == j.TimeCasaId ? j.TimeForaId : j.TimeCasaId));
        return new JogosDecisivos(resultados, jogos.Select(j => new ConfrontoDireto(j.TimeCasaId, j.TimeForaId, j.GolsCasa, j.GolsFora)));
    }

    private static string NomeDaFaixa(CopaTabela.Faixa faixa) => faixa switch
    {
        CopaTabela.Faixa.Quartas => "quartas",
        CopaTabela.Faixa.Playoff => "playoff",
        _ => "eliminado"
    };

    private static string? NomeDaZona(ZonaClassificacao zona) => zona switch
    {
        ZonaClassificacao.Campeao => "campeao",
        ZonaClassificacao.CampeaoComAcesso => "campeao-acesso",
        ZonaClassificacao.AcessoDireto => "acesso",
        ZonaClassificacao.PlayoffAcesso => "playoff-acesso",
        ZonaClassificacao.PlayoffRebaixamento => "playoff-rebaixamento",
        ZonaClassificacao.Rebaixamento => "rebaixamento",
        _ => null
    };

    // ── Aposentadoria, hat-trick, campeão, acesso e artilharia ───────────────

    private async Task ProcurarMaisAsync(DateTime desde, HashSet<string> chaves, List<PedidoArte> novos, CancellationToken ct)
    {
        void Pedir(TipoPedidoArte tipo, string chave, Guid referencia, string titulo)
        {
            if (chaves.Add(chave)) novos.Add(Novo(tipo, chave, referencia, titulo));
        }

        // Aposentadoria: quem se aposentou na virada depois de ligar.
        var aposentados = await _db.Players.AsNoTracking()
            .Where(p => p.AposentadoEm != null && p.AposentadoEm >= desde && p.AposentadoNaTemporada != null)
            .Select(p => new { p.PlayerGuid, p.PlayerId, p.Name, p.AposentadoNaTemporada })
            .ToListAsync(ct);
        foreach (var p in aposentados.OrderBy(p => p.Name))
            Pedir(TipoPedidoArte.Aposentadoria, $"aposentadoria:{p.PlayerId}:{p.AposentadoNaTemporada}", p.PlayerGuid,
                $"Aposentadoria · {p.Name}");

        // Hat-trick: 3+ gols (gol contra não conta) num jogo encerrado depois de ligar.
        var hatTricks = await _db.LigaEventos.AsNoTracking().SemBase()
            .Where(e => e.Tipo == TipoEvento.Gol && e.Partida.Status == PartidaStatus.Encerrada && e.Partida.EncerradaEm >= desde)
            .GroupBy(e => new { e.PartidaId, e.JogadorId })
            .Where(g => g.Count() >= 3)
            .Select(g => new { g.Key.PartidaId, g.Key.JogadorId, Gols = g.Count() })
            .ToListAsync(ct);
        if (hatTricks.Count > 0)
        {
            var ids = hatTricks.Select(h => h.JogadorId).Distinct().ToList();
            var nomes = await _db.Players.AsNoTracking().Where(p => ids.Contains(p.PlayerId)).ToDictionaryAsync(p => p.PlayerId, p => p.Name, ct);
            foreach (var h in hatTricks)
                Pedir(TipoPedidoArte.HatTrick, $"hattrick:{h.PartidaId}:{h.JogadorId}", h.PartidaId,
                    $"Hat-trick · {nomes.GetValueOrDefault(h.JogadorId, "?")} ({h.Gols} gols)");
        }

        // Campeão: a entrada automática do Hall da Fama (a competição encerrou com campeão).
        var titulos = await _db.HallOfFame.AsNoTracking()
            .Where(h => h.LigaId != null && h.CriadoEm >= desde)
            .Join(_db.Ligas.SemBase(), h => h.LigaId, l => l.LigaId, (h, l) => new { l.LigaId, l.Nome, h.TimeCampeao, l.Temporada, l.Divisao })
            .ToListAsync(ct);
        foreach (var t in titulos)
            Pedir(TipoPedidoArte.Campeao, $"campeao:{t.LigaId}", t.LigaId, $"Campeão · {t.Nome} · {t.TimeCampeao}");

        // Acesso e rebaixamento: temporada com a Série A ou a B encerrada depois de ligar e tudo decidido.
        if (_temporadas is not null)
        {
            foreach (var temporada in titulos.Where(t => t.Divisao != null && t.Temporada != null).Select(t => t.Temporada!.Value).Distinct())
            {
                var chave = $"acesso:{temporada}";
                if (chaves.Contains(chave)) continue;
                var resumo = await _temporadas.GetResumoAsync(temporada, ct);
                if (resumo?.SerieA is null || resumo.SerieB is null) continue;
                if (resumo.SerieA.Status != LigaStatus.Encerrada || resumo.SerieB.Status != LigaStatus.Encerrada) continue;
                if (resumo.Times.Any(x => x.DivisaoProxima == null)) continue; // playoff sem decisão
                Pedir(TipoPedidoArte.Acesso, chave, resumo.SerieA.LigaId, $"Acesso e rebaixamento · temporada {temporada}");
            }
        }

        // Artilheiro e garçom: prêmios de estatística pagos depois de ligar (PagoEm é hora de Brasília).
        var desdeLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(desde, DateTimeKind.Utc), HorarioDeBrasilia.Fuso);
        var pagos = await _db.PremiosEstatistica.AsNoTracking()
            .Where(p => p.LigaId != null && p.Categoria != CategoriaEstatistica.CleanSheets && p.PagoEm >= desdeLocal)
            .Select(p => new { LigaId = p.LigaId!.Value, Liga = p.Liga!.Nome })
            .Distinct()
            .ToListAsync(ct);
        foreach (var p in pagos)
            Pedir(TipoPedidoArte.Artilharia, $"artilharia:{p.LigaId}", p.LigaId, $"Artilheiro e garçom · {p.Liga}");

        // Hall da Fama: jogador que a organização colocou lá depois de ligar (a turma sai em ordem: 3º, 2º, 1º).
        var hof = await _db.Set<HallDaFamaJogador>().AsNoTracking()
            .Where(h => h.CriadoEm >= desde)
            .Select(h => new { h.HallDaFamaJogadorId, h.Player.Name, h.Temporada, h.Colocacao })
            .ToListAsync(ct);
        foreach (var h in hof.OrderBy(h => h.Temporada).ThenByDescending(h => h.Colocacao))
            Pedir(TipoPedidoArte.HallDaFama, $"halldafama:{h.HallDaFamaJogadorId}", h.HallDaFamaJogadorId,
                $"Hall da Fama · {h.Name} ({h.Colocacao}º da turma de {h.Temporada})");
    }

    private async Task<string?> FotoAsync(int playerId, CancellationToken ct) =>
        await _db.FotosJogadores.AnyAsync(f => f.PlayerId == playerId, ct) ? $"/fotos/jogadores/{playerId}" : null;

    private async Task<string?> NomeDoTimeAsync(Guid? timeId, CancellationToken ct) =>
        timeId is Guid id ? await _db.Teams.AsNoTracking().Where(t => t.TeamId == id).Select(t => t.TeamName).FirstOrDefaultAsync(ct) : null;

    private async Task<PedidoArteDto?> MontarAposentadoriaAsync(PedidoArte pedido, CancellationToken ct)
    {
        var p = await _db.Players.AsNoTracking()
            .Where(x => x.PlayerGuid == pedido.ReferenciaId && x.AposentadoEm != null)
            .Select(x => new { x.PlayerId, x.Name, x.Age, x.TimeAoSeAposentar, x.AposentadoNaTemporada, x.NumeroAoSeAposentar })
            .FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var carreira = await new LigaPublicService(_db).GetCarreiraJogadorAsync(p.PlayerId, ct);
        var est = carreira?.Estatisticas;
        var competicoes = est?.Competicoes ?? [];
        var clubes = competicoes.OrderBy(c => c.Temporada ?? 0).Select(c => c.TimeNome).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        var ultimo = await NomeDoTimeAsync(p.TimeAoSeAposentar, ct) ?? clubes.LastOrDefault();
        if (ultimo is not null && !clubes.Contains(ultimo)) clubes.Add(ultimo);
        var titulos = (est?.Titulos ?? []).Select(t => t.Competicao).Distinct().ToList();
        // Ídolo que se aposenta vira lenda: a arte muda, e a camisa fica aposentada no clube em que ele se aposentou.
        var idoloDe = await _db.Idolos.AsNoTracking()
            .Where(i => i.JogadorId == p.PlayerId)
            .Select(i => new { i.TimeId, i.Time.TeamName })
            .ToListAsync(ct);
        var camisa = idoloDe.Any(i => i.TimeId == p.TimeAoSeAposentar) ? p.NumeroAoSeAposentar : null;
        var dto = new AposentadoriaArteDto(p.Name, ultimo, p.Age,
            competicoes.Select(c => c.Temporada).Where(t => t != null).Distinct().Count(),
            est?.Jogos ?? 0, est?.Gols ?? 0, est?.Assistencias ?? 0, clubes, titulos,
            await FotoAsync(p.PlayerId, ct), p.AposentadoNaTemporada ?? 0,
            idoloDe.Select(i => i.TeamName).ToList(), camisa);
        return new PedidoArteDto(pedido.PedidoArteId, "aposentadoria", pedido.Titulo, null, null, Aposentadoria: dto);
    }

    private async Task<PedidoArteDto?> MontarHallDaFamaAsync(PedidoArte pedido, CancellationToken ct)
    {
        var h = await _db.Set<HallDaFamaJogador>().AsNoTracking()
            .Where(x => x.HallDaFamaJogadorId == pedido.ReferenciaId)
            .Select(x => new
            {
                x.PlayerId, x.Player.Name, x.Temporada, x.Colocacao, x.Motivo,
                Aposentado = x.Player.AposentadoNaTemporada != null,
                Time = x.Player.AposentadoNaTemporada != null ? x.Player.TimeAoSeAposentar : x.Player.CurrentTeamId,
                x.Player.NumeroAoSeAposentar
            })
            .FirstOrDefaultAsync(ct);
        if (h is null) return null;

        var carreira = await new LigaPublicService(_db).GetCarreiraJogadorAsync(h.PlayerId, ct);
        var est = carreira?.Estatisticas;
        var competicoes = est?.Competicoes ?? [];
        var clubes = competicoes.OrderBy(c => c.Temporada ?? 0).Select(c => c.TimeNome).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        var clube = await NomeDoTimeAsync(h.Time, ct) ?? clubes.LastOrDefault();
        if (clube is not null && !clubes.Contains(clube)) clubes.Add(clube);
        var titulos = (est?.Titulos ?? []).Select(t => t.Competicao).Distinct().ToList();
        int? numero = h.Aposentado ? h.NumeroAoSeAposentar : h.Time is Guid timeId ? await NumeroAsync(h.PlayerId, timeId, ct) : null;

        var dto = new HallDaFamaArteDto(h.Name, clube, h.Temporada, h.Colocacao, h.Motivo, h.Aposentado,
            competicoes.Select(c => c.Temporada).Where(t => t != null).Distinct().Count(),
            est?.Jogos ?? 0, est?.Gols ?? 0, est?.Assistencias ?? 0, clubes, titulos, numero,
            await FotoAsync(h.PlayerId, ct));
        return new PedidoArteDto(pedido.PedidoArteId, "halldafama", pedido.Titulo, null, null, HallDaFama: dto);
    }

    private async Task<PedidoArteDto?> MontarHatTrickAsync(PedidoArte pedido, CancellationToken ct)
    {
        if (!int.TryParse(pedido.Chave.Split(':').Last(), out var jogadorId)) return null;
        var partida = await _db.LigaPartidas.AsNoTracking()
            .Where(x => x.PartidaId == pedido.ReferenciaId)
            .Select(x => new
            {
                Casa = x.TimeCasa.TeamName,
                Fora = x.TimeFora.TeamName,
                x.GolsCasa,
                x.GolsFora,
                Rodada = x.Rodada.Numero,
                Liga = x.Rodada.Liga.Nome,
                x.Rodada.Liga.Tipo,
                x.Rodada.Liga.Temporada
            })
            .FirstOrDefaultAsync(ct);
        if (partida is null) return null;
        var gols = await _db.LigaEventos.AsNoTracking()
            .Where(e => e.PartidaId == pedido.ReferenciaId && e.JogadorId == jogadorId && e.Tipo == TipoEvento.Gol)
            .OrderBy(e => e.Minuto)
            .Select(e => new { e.Minuto, e.TimeId, Nome = e.Jogador.Name, Time = e.Time.TeamName })
            .ToListAsync(ct);
        if (gols.Count < 3) return null;
        var competicao = partida.Tipo == TipoCompetition.Liga && partida.Rodada > 0 ? $"{partida.Liga} · {partida.Rodada}ª rodada" : partida.Liga;
        var dto = new HatTrickArteDto(gols[0].Nome, gols[0].Time, gols.Count, gols.Select(g => g.Minuto).ToList(),
            partida.Casa, partida.Fora, partida.GolsCasa, partida.GolsFora, competicao,
            await NumeroAsync(jogadorId, gols[0].TimeId, ct), await FotoAsync(jogadorId, ct), partida.Temporada);
        return new PedidoArteDto(pedido.PedidoArteId, "hattrick", pedido.Titulo, null, null, HatTrick: dto);
    }

    private async Task<PedidoArteDto?> MontarCampeaoAsync(PedidoArte pedido, CancellationToken ct)
    {
        var liga = await _db.Ligas.AsNoTracking()
            .Where(l => l.LigaId == pedido.ReferenciaId && l.CampeaoTimeId != null)
            .Select(l => new { l.Nome, l.Temporada, TimeId = l.CampeaoTimeId!.Value, Clube = l.Campeao!.TeamName })
            .FirstOrDefaultAsync(ct);
        if (liga is null) return null;

        // campanha: os jogos encerrados do campeão nesta competição (pênaltis contam como empate)
        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(x => x.Rodada.LigaId == pedido.ReferenciaId && x.Status == PartidaStatus.Encerrada
                        && (x.TimeCasaId == liga.TimeId || x.TimeForaId == liga.TimeId))
            .Select(x => new { Pro = x.TimeCasaId == liga.TimeId ? x.GolsCasa : x.GolsFora, Contra = x.TimeCasaId == liga.TimeId ? x.GolsFora : x.GolsCasa })
            .ToListAsync(ct);
        var campanha = jogos.Count == 0 ? null : new CampanhaDto(
            jogos.Count(j => j.Pro > j.Contra), jogos.Count(j => j.Pro == j.Contra), jogos.Count(j => j.Pro < j.Contra),
            jogos.Sum(j => j.Pro), jogos.Sum(j => j.Contra));

        // jogadores: o artilheiro do time na competição primeiro, depois os de maior overall do elenco
        var artilheiros = await _db.LigaEventos.AsNoTracking()
            .Where(e => e.Tipo == TipoEvento.Gol && e.TimeId == liga.TimeId && e.Partida.Rodada.LigaId == pedido.ReferenciaId)
            .GroupBy(e => new { e.JogadorId, e.Jogador.Name })
            .Select(g => new { g.Key.JogadorId, g.Key.Name, Gols = g.Count() })
            .OrderByDescending(g => g.Gols)
            .Take(1)
            .ToListAsync(ct);
        var elenco = await _db.TeamRosters.AsNoTracking()
            .Where(r => r.TeamId == liga.TimeId)
            .OrderByDescending(r => r.Player.Overall)
            .Select(r => new { r.PlayerId, r.Player.Name })
            .Take(8)
            .ToListAsync(ct);
        var ids = artilheiros.Select(a => (a.JogadorId, a.Name)).Concat(elenco.Select(e => (e.PlayerId, e.Name)))
            .DistinctBy(x => x.Item1).Take(5).ToList();
        var jogadores = new List<JogadorCampeaoDto>();
        foreach (var (id, nome) in ids)
            jogadores.Add(new JogadorCampeaoDto(nome, await NumeroAsync(id, liga.TimeId, ct), await FotoAsync(id, ct)));
        var destaque = artilheiros.FirstOrDefault() is { Gols: > 0 } a0 ? $"Artilheiro do time: {a0.Name}, {a0.Gols} gol{(a0.Gols == 1 ? "" : "s")}" : null;

        var dto = new CampeaoArteDto(liga.Nome, liga.Temporada, liga.Clube, jogadores, campanha, destaque);
        return new PedidoArteDto(pedido.PedidoArteId, "campeao", pedido.Titulo, null, null, Campeao: dto);
    }

    private async Task<PedidoArteDto?> MontarAcessoAsync(PedidoArte pedido, CancellationToken ct)
    {
        if (_temporadas is null || !int.TryParse(pedido.Chave.Split(':').Last(), out var temporada)) return null;
        var resumo = await _temporadas.GetResumoAsync(temporada, ct);
        if (resumo is null) return null;
        TimeMovimentoDto Movimento(TemporadaTimeDto t, string divisao) =>
            new(t.Nome, t.Zona == ZonaClassificacao.CampeaoComAcesso ? "Campeão da Série B" : $"{t.Posicao}º da {divisao}");
        var sobem = resumo.Times.Where(t => t.Divisao == Divisao.SerieB && t.DivisaoProxima == Divisao.SerieA)
            .OrderBy(t => t.Posicao).Select(t => Movimento(t, "Série B")).ToList();
        var caem = resumo.Times.Where(t => t.Divisao == Divisao.SerieA && t.DivisaoProxima == Divisao.SerieB)
            .OrderByDescending(t => t.Posicao).Select(t => Movimento(t, "Série A")).ToList();
        if (sobem.Count == 0 && caem.Count == 0) return null;
        return new PedidoArteDto(pedido.PedidoArteId, "acesso", pedido.Titulo, null, null,
            Acesso: new AcessoArteDto(temporada, sobem, caem));
    }

    private async Task<PedidoArteDto?> MontarArtilhariaAsync(PedidoArte pedido, CancellationToken ct)
    {
        var linhas = await _db.PremiosEstatistica.AsNoTracking()
            .Where(p => p.LigaId == pedido.ReferenciaId && p.Categoria != CategoriaEstatistica.CleanSheets && p.Posicao <= 3)
            .OrderBy(p => p.Posicao).ThenByDescending(p => p.Numero)
            .Select(p => new { p.Categoria, p.Posicao, p.Numero, p.PlayerId, Nome = p.Player.Name, p.TimeId, Clube = p.Time != null ? p.Time.TeamName : null, Liga = p.Liga!.Nome, p.Temporada })
            .ToListAsync(ct);
        if (linhas.Count == 0) return null;
        async Task<List<DestaqueEstatDto>> Lista(CategoriaEstatistica categoria)
        {
            var lista = new List<DestaqueEstatDto>();
            foreach (var l in linhas.Where(l => l.Categoria == categoria).Take(3))
                lista.Add(new DestaqueEstatDto(l.Posicao, l.Nome, l.Clube, l.Numero,
                    l.TimeId is Guid t ? await NumeroAsync(l.PlayerId, t, ct) : null, await FotoAsync(l.PlayerId, ct)));
            return lista;
        }
        var dto = new ArtilhariaArteDto(linhas[0].Liga, linhas[0].Temporada,
            await Lista(CategoriaEstatistica.Artilharia), await Lista(CategoriaEstatistica.Assistencias));
        return new PedidoArteDto(pedido.PedidoArteId, "artilharia", pedido.Titulo, null, null, Artilharia: dto);
    }

    /// <summary>O número da camisa no clube (aba Camisas); nulo se ainda não escolheram.</summary>
    private async Task<int?> NumeroAsync(int playerId, Guid teamId, CancellationToken ct) =>
        await _db.TeamRosters.AsNoTracking()
            .Where(r => r.PlayerId == playerId && r.TeamId == teamId)
            .Select(r => (int?)r.NumeroCamisa)
            .FirstOrDefaultAsync(ct);

    // ── Admin ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PedidoArteResumoDto>> ListarAsync(int quantos, CancellationToken ct) =>
        await _db.PedidosArte.AsNoTracking()
            .OrderByDescending(p => p.CriadoEmUtc)
            .Take(quantos)
            .Select(p => new PedidoArteResumoDto(p.PedidoArteId, p.Tipo, p.Titulo, p.Situacao, p.Tentativas, p.Erro,
                p.CriadoEmUtc, p.EntregueEmUtc, p.ConcluidoEmUtc))
            .ToListAsync(ct);

    public async Task RefazerAsync(Guid pedidoId, CancellationToken ct)
    {
        var pedido = await AcharAsync(pedidoId, ct);
        pedido.Situacao = SituacaoPedidoArte.Pendente;
        pedido.Tentativas = 0;
        pedido.Refeito++;
        pedido.Erro = null;
        pedido.ConcluidoEmUtc = null;
        await _db.SaveChangesAsync(ct);
    }

    public async Task DescartarAsync(Guid pedidoId, CancellationToken ct)
    {
        var pedido = await AcharAsync(pedidoId, ct);
        pedido.Situacao = SituacaoPedidoArte.Descartado;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<ArtesConfigDto> ConfigAsync(CancellationToken ct)
    {
        var cfg = await _db.ArtesConfig.AsNoTracking().FirstOrDefaultAsync(ct) ?? new ArtesConfig();
        return new ArtesConfigDto(cfg.Ligado, cfg.ValorMinimo, cfg.OverMinimo, cfg.TransferenciasDesdeUtc);
    }

    public async Task SalvarConfigAsync(bool ligado, decimal valorMinimo, int overMinimo, CancellationToken ct)
    {
        if (valorMinimo < 0) throw new InvalidOperationException("O valor mínimo não pode ser negativo.");
        if (overMinimo is < 40 or > 99) throw new InvalidOperationException("O over mínimo vai de 40 a 99.");

        var cfg = await _db.ArtesConfig.FirstOrDefaultAsync(ct);
        if (cfg is null)
        {
            cfg = new ArtesConfig { Id = 1 };
            _db.ArtesConfig.Add(cfg);
        }

        cfg.Ligado = ligado;
        cfg.ValorMinimo = valorMinimo;
        cfg.OverMinimo = overMinimo;
        // Liga pela primeira vez: as contratações contam a partir de agora.
        if (ligado && cfg.TransferenciasDesdeUtc is null) cfg.TransferenciasDesdeUtc = AgoraUtc;
        await _db.SaveChangesAsync(ct);
    }

    private async Task<PedidoArte> AcharAsync(Guid id, CancellationToken ct) =>
        await _db.PedidosArte.FirstOrDefaultAsync(p => p.PedidoArteId == id, ct)
        ?? throw new KeyNotFoundException("Pedido de arte não encontrado.");

    private static string Cortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];
}
