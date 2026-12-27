using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// As pessoas da liga e por onde passaram. O nome do treinador e do auxiliar que aparece no
/// time sai daqui: sempre que uma passagem muda, o cadastro do clube acompanha.
/// </summary>
public class TreinadorService : ITreinadorService
{
    /// <summary>Rodada do playoff de acesso dentro da Série A (ver LigaTemporadaService).</summary>
    private const int NumeroPlayoffAcesso = -2;

    private readonly DraftDbContext _db;
    private readonly TimeProvider _time;

    public TreinadorService(DraftDbContext db, TimeProvider? time = null)
    {
        _db = db;
        _time = time ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<TreinadorDto>> ListAsync(bool incluirInativos, CancellationToken ct)
    {
        var query = _db.Treinadores.AsNoTracking().Include(t => t.Passagens).ThenInclude(p => p.Time).AsQueryable();
        if (!incluirInativos) query = query.Where(t => t.Ativo);

        var treinadores = await query.OrderBy(t => t.Nome).ToListAsync(ct);
        return treinadores.Select(ToDto).ToArray();
    }

    public async Task<TreinadorDto?> GetAsync(Guid treinadorId, CancellationToken ct)
    {
        var treinador = await _db.Treinadores.AsNoTracking()
            .Include(t => t.Passagens).ThenInclude(p => p.Time)
            .FirstOrDefaultAsync(t => t.TreinadorId == treinadorId, ct);

        return treinador is null ? null : ToDto(treinador);
    }

    public async Task<TreinadorDto?> GetPorTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        var limpo = token.Trim();
        var treinador = await _db.Treinadores.AsNoTracking()
            .Include(t => t.Passagens).ThenInclude(p => p.Time)
            .FirstOrDefaultAsync(t => t.Token.ToUpper() == limpo.ToUpper(), ct);

        // O administrador entra com o token dele, que não é de treinador. Se esse token
        // estiver ligado a uma pessoa, é ela que responde — assim o admin também palpita.
        if (treinador is null)
        {
            var doAdmin = await _db.AdminTokens.AsNoTracking()
                .Where(t => t.IsActive && t.TreinadorId != null && t.Token.ToUpper() == limpo.ToUpper())
                .Select(t => t.TreinadorId!.Value)
                .FirstOrDefaultAsync(ct);

            if (doAdmin != Guid.Empty)
                treinador = await _db.Treinadores.AsNoTracking()
                    .Include(t => t.Passagens).ThenInclude(p => p.Time)
                    .FirstOrDefaultAsync(t => t.TreinadorId == doAdmin, ct);
        }

        return treinador is null ? null : ToDto(treinador);
    }

    public async Task<TreinadorDto> SalvarAsync(TreinadorSalvarRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Nome))
            throw new InvalidOperationException("Informe o nome do treinador.");

        var token = string.IsNullOrWhiteSpace(request.Token) ? GerarToken(request.Nome) : request.Token.Trim();

        var repetido = await _db.Treinadores
            .AnyAsync(t => t.Token.ToUpper() == token.ToUpper() && t.TreinadorId != request.TreinadorId, ct);
        // Também não pode bater com o token de um admin de outra pessoa.
        var deAdmin = await _db.AdminTokens
            .AnyAsync(a => a.Token.ToUpper() == token.ToUpper()
                && (request.TreinadorId == null || a.TreinadorId != request.TreinadorId), ct);
        if (repetido || deAdmin)
            throw new InvalidOperationException("Já existe alguém com esse token.");

        Treinador treinador;
        if (request.TreinadorId is Guid id)
        {
            treinador = await _db.Treinadores.Include(t => t.Passagens)
                .FirstOrDefaultAsync(t => t.TreinadorId == id, ct)
                ?? throw new InvalidOperationException("Treinador não encontrado.");
        }
        else
        {
            treinador = new Treinador { TreinadorId = Guid.NewGuid(), CriadoEm = _time.GetUtcNow().UtcDateTime };
            _db.Treinadores.Add(treinador);
        }

        treinador.Nome = request.Nome.Trim();
        treinador.Token = token;
        treinador.Ativo = request.Ativo;
        await SincronizarTokenDoAdminAsync(treinador, ct);

        await _db.SaveChangesAsync(ct);
        await AtualizarNomesDosTimesAsync(treinador.Passagens.Select(p => p.TimeId), ct);

        return (await GetAsync(treinador.TreinadorId, ct))!;
    }

    public async Task<TreinadorDto> RegerarTokenAsync(Guid treinadorId, CancellationToken ct)
    {
        var treinador = await _db.Treinadores
            .FirstOrDefaultAsync(t => t.TreinadorId == treinadorId, ct)
            ?? throw new InvalidOperationException("Treinador não encontrado.");

        treinador.Token = GerarToken(treinador.Nome);
        await SincronizarTokenDoAdminAsync(treinador, ct);
        await _db.SaveChangesAsync(ct);

        return (await GetAsync(treinadorId, ct))!;
    }

    /// <summary>Quem é treinador e admin tem um token só: o admin ligado a ele acompanha o token novo.</summary>
    private async Task SincronizarTokenDoAdminAsync(Treinador treinador, CancellationToken ct)
    {
        var admins = await _db.AdminTokens.Where(a => a.TreinadorId == treinador.TreinadorId).ToListAsync(ct);
        foreach (var admin in admins)
            admin.Token = treinador.Token;
    }

    public async Task ExcluirAsync(Guid treinadorId, CancellationToken ct)
    {
        var treinador = await _db.Treinadores.Include(t => t.Passagens)
            .FirstOrDefaultAsync(t => t.TreinadorId == treinadorId, ct)
            ?? throw new InvalidOperationException("Treinador não encontrado.");

        var times = treinador.Passagens.Select(p => p.TimeId).ToList();
        _db.Treinadores.Remove(treinador);
        await _db.SaveChangesAsync(ct);
        await AtualizarNomesDosTimesAsync(times, ct);
    }

    public async Task<TreinadorDto> RegistrarPassagemAsync(TreinadorPassagemRequest request, CancellationToken ct)
    {
        var treinador = await _db.Treinadores.Include(t => t.Passagens)
            .FirstOrDefaultAsync(t => t.TreinadorId == request.TreinadorId, ct)
            ?? throw new InvalidOperationException("Treinador não encontrado.");

        var time = await _db.Teams.FirstOrDefaultAsync(t => t.TeamId == request.TimeId, ct)
            ?? throw new InvalidOperationException("Time não encontrado.");

        if (request.Ate is DateTime fim && fim < request.Desde)
            throw new InvalidOperationException("A saída não pode ser antes da entrada.");

        // Ninguém em dois clubes ao mesmo tempo: os períodos não podem se cruzar.
        var conflito = treinador.Passagens.FirstOrDefault(p => SePisam(p.Desde, p.Ate, request.Desde, request.Ate));
        if (conflito is not null)
        {
            var nomeDoOutro = await _db.Teams.Where(t => t.TeamId == conflito.TimeId).Select(t => t.TeamName).FirstAsync(ct);
            throw new InvalidOperationException(
                $"{treinador.Nome} já está no {nomeDoOutro} nesse período (desde {conflito.Desde:dd/MM/yyyy}). Encerre essa passagem antes.");
        }

        // Cada clube tem um treinador e até dois auxiliares por vez.
        var ocupado = await _db.TreinadorPassagens
            .Where(p => p.TimeId == request.TimeId && p.Papel == request.Papel && p.TreinadorId != request.TreinadorId)
            .ToListAsync(ct);

        var limite = VagasPorPapel(request.Papel);
        var cruzam = ocupado.Where(p => SePisam(p.Desde, p.Ate, request.Desde, request.Ate)).ToList();

        // A lotação só muda quando alguém chega: basta olhar a entrada dele e as entradas dos outros no período.
        var lotado = cruzam
            .Select(p => p.Desde.Date > request.Desde.Date ? p.Desde.Date : request.Desde.Date)
            .Select(dia => cruzam.Where(p => p.Desde.Date <= dia && dia < (p.Ate?.Date ?? DateTime.MaxValue)).ToList())
            .FirstOrDefault(naquele => naquele.Count >= limite);
        if (lotado is not null)
        {
            var ids = lotado.Select(p => p.TreinadorId).ToList();
            var nomes = await _db.Treinadores.Where(t => ids.Contains(t.TreinadorId)).Select(t => t.Nome).ToListAsync(ct);
            throw new InvalidOperationException(limite == 1
                ? $"O {time.TeamName} já tem {nomes[0]} como {Rotulo(request.Papel)} nesse período."
                : $"O {time.TeamName} já tem {limite} auxiliares nesse período ({string.Join(" e ", nomes)}).");
        }

        _db.TreinadorPassagens.Add(new TreinadorPassagem
        {
            PassagemId = Guid.NewGuid(),
            TreinadorId = request.TreinadorId,
            TimeId = request.TimeId,
            Papel = request.Papel,
            Desde = request.Desde.Date,
            Ate = request.Ate?.Date
        });

        // Técnico novo num clube que já teve outro: o clube fica sabendo (a diretoria recomeça do zero).
        var teveOutro = await _db.TreinadorPassagens.AnyAsync(p =>
            p.TimeId == request.TimeId && p.Papel == PapelTreinador.Treinador && p.TreinadorId != request.TreinadorId, ct);
        if (request.Papel == PapelTreinador.Treinador && request.Ate is null && teveOutro)
            AvisosDoTime.Criar(_db, request.TimeId, AvisosDoTime.Diretoria,
                $"🤝 {treinador.Nome} é o novo técnico do {time.TeamName}. A diretoria recomeça do zero: confiança " +
                $"{DiretoriaCriterios.ConfiancaInicial:0}.", $"/teams/details/{request.TimeId}", _time.GetUtcNow().UtcDateTime);

        await _db.SaveChangesAsync(ct);
        await AtualizarNomesDosTimesAsync(new[] { request.TimeId }, ct);

        return (await GetAsync(request.TreinadorId, ct))!;
    }

    public async Task<TreinadorDto> EncerrarPassagemAsync(Guid passagemId, DateTime ate, CancellationToken ct,
        MotivoSaidaTreinador? motivo = null)
    {
        var passagem = await _db.TreinadorPassagens.Include(p => p.Treinador)
            .FirstOrDefaultAsync(p => p.PassagemId == passagemId, ct)
            ?? throw new InvalidOperationException("Passagem não encontrada.");

        if (ate.Date < passagem.Desde.Date)
            throw new InvalidOperationException("A saída não pode ser antes da entrada.");

        var agora = _time.GetUtcNow().UtcDateTime;
        passagem.Ate = ate.Date;
        passagem.MotivoSaida = motivo ?? MotivoSaidaTreinador.Outro;
        passagem.SaiuEm = agora;

        if (passagem.Papel == PapelTreinador.Treinador)
        {
            // Pedido de demissão da diretoria ainda sem decisão: não há mais o que decidir.
            foreach (var pedido in await _db.PedidosDemissao
                         .Where(p => p.TimeId == passagem.TimeId && p.Status == StatusPedidoDemissao.Pendente)
                         .ToListAsync(ct))
            {
                pedido.Status = StatusPedidoDemissao.Encerrado;
                pedido.DecididoEm = agora;
            }

            var nome = passagem.Treinador.Nome;
            AvisosDoTime.Criar(_db, passagem.TimeId, AvisosDoTime.Diretoria, passagem.MotivoSaida switch
            {
                MotivoSaidaTreinador.PediuDemissao => $"🚪 {nome} pediu demissão e deixou o comando do time.",
                MotivoSaidaTreinador.Demitido => $"🔴 A diretoria demitiu {nome}.",
                MotivoSaidaTreinador.FoiParaOutroClube => $"✈️ {nome} saiu para treinar outro clube e deixou o comando do time.",
                _ => $"👋 {nome} deixou o comando do time."
            } + " Quem chegar começa do zero com a diretoria.", $"/teams/details/{passagem.TimeId}", agora);
        }

        await _db.SaveChangesAsync(ct);
        await AtualizarNomesDosTimesAsync(new[] { passagem.TimeId }, ct);

        return (await GetAsync(passagem.TreinadorId, ct))!;
    }

    public async Task RemoverPassagemAsync(Guid passagemId, CancellationToken ct)
    {
        var passagem = await _db.TreinadorPassagens.FirstOrDefaultAsync(p => p.PassagemId == passagemId, ct)
            ?? throw new InvalidOperationException("Passagem não encontrada.");

        _db.TreinadorPassagens.Remove(passagem);
        await _db.SaveChangesAsync(ct);
        await AtualizarNomesDosTimesAsync(new[] { passagem.TimeId }, ct);
    }

    public async Task<TreinadorCarreiraDto?> GetCarreiraAsync(Guid treinadorId, CancellationToken ct)
    {
        var treinador = await GetAsync(treinadorId, ct);
        if (treinador is null) return null;

        // Uma temporada entra na carreira quando ele comandou o clube em jogos da competição.
        var ligas = await _db.Ligas.AsNoTracking()
            .Where(l => l.Temporada != null)
            .Select(l => new { l.LigaId, l.Nome, l.Tipo, l.Divisao, l.Status, l.Temporada, l.DataInicio, l.DataFim, l.CampeaoTimeId, l.VagasDiretas, l.VagasPlayoff, l.FormatoCopa })
            .ToListAsync(ct);

        var classificacoes = await _db.LigaClassificacoes.AsNoTracking()
            .Select(c => new { c.LigaId, c.TimeId, c.Posicao })
            .ToListAsync(ct);

        var totalPorLiga = classificacoes.GroupBy(c => c.LigaId).ToDictionary(g => g.Key, g => g.Count());

        // Quando a competição acabou de verdade: o último jogo disputado. A DataFim é só o
        // que estava previsto, e quase nunca bate com o que aconteceu. Jogos de mata-mata
        // antigos ficaram sem data de encerramento, então a de início também serve.
        var ultimoJogo = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.EncerradaEm != null || p.IniciadaEm != null)
            .GroupBy(p => p.Rodada.LigaId)
            .Select(g => new { LigaId = g.Key, Fim = g.Max(p => p.EncerradaEm ?? p.IniciadaEm) })
            .ToDictionaryAsync(x => x.LigaId, x => x.Fim!.Value, ct);

        // A galeria sai do Hall of Fame, que é onde os títulos ficam registrados de verdade
        // (inclusive os das temporadas antigas). O troféu na tabela de temporadas continua
        // vindo da liga, para marcar a linha do ano em que ele foi campeão.
        var doHallOfFame = await _db.HallOfFame.AsNoTracking()
            .Where(e => e.TreinadorId == treinadorId)
            .OrderByDescending(e => e.Ano)
            .Select(e => new { e.Descricao, e.Temporada, e.Ano, e.TimeCampeao })
            .ToListAsync(ct);

        var titulos = doHallOfFame
            .Select(e => $"{e.Temporada ?? e.Ano?.ToString() ?? "—"} · {e.Descricao} ({e.TimeCampeao})")
            .ToList();

        // Os jogos que ele comandou: só partida encerrada, e só dentro do período dele.
        var timeIds = treinador.Passagens.Select(p => p.TimeId).Distinct().ToList();

        // O jogo é de quem estava no comando quando ele começou.
        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(p => (p.EncerradaEm != null || p.IniciadaEm != null)
                        && (timeIds.Contains(p.TimeCasaId) || timeIds.Contains(p.TimeForaId)))
            .Select(p => new Jogo(p.Rodada.LigaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora,
                (p.IniciadaEm ?? p.EncerradaEm)!.Value))
            .ToListAsync(ct);

        // As passagens de todo mundo nesses clubes: a chegada dele é a hora em que o anterior saiu.
        var doClube = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => timeIds.Contains(p.TimeId))
            .Select(p => new ComandoDoJogo.Periodo(p.PassagemId, p.TimeId, p.Papel, p.Desde, p.Ate, p.SaiuEm))
            .ToListAsync(ct);
        var janelas = doClube
            .Where(p => treinador.Passagens.Any(t => t.PassagemId == p.PassagemId))
            .ToDictionary(p => p.PassagemId, p => ComandoDoJogo.Janela(p, doClube));

        List<Jogo> JogosDa(TreinadorPassagemDto passagem) =>
            jogos.Where(j =>
                (j.CasaId == passagem.TimeId || j.ForaId == passagem.TimeId)
                && ComandoDoJogo.Comandou(janelas[passagem.PassagemId], j.Quando)).ToList();

        var passagensComRetrospecto = treinador.Passagens
            .Select(p => p with { Retrospecto = Retrospecto(JogosDa(p), p.TimeId) })
            .ToArray();

        // Na Copa e na Supercopa não existe posição na tabela: o que conta é onde ele parou.
        var mataMata = await _db.LigaKnockoutJogos.AsNoTracking()
            .Select(k => new { k.LigaId, k.Fase, k.TimeCasaId, k.TimeForaId, k.VencedorId })
            .ToListAsync(ct);

        // Nas temporadas decididas no mata-mata, a tabela é só a fase regular: quem perdeu a
        // final é vice, não o quinto colocado. Mesma conta da trajetória do time e do ranking.
        var posicoesFinais = new Dictionary<Guid, IReadOnlyDictionary<Guid, int>>();

        IReadOnlyDictionary<Guid, int> PosicaoFinalDa(Guid ligaId)
        {
            if (posicoesFinais.TryGetValue(ligaId, out var pronta)) return pronta;

            var tabela = classificacoes
                .Where(c => c.LigaId == ligaId && c.Posicao > 0)
                .ToDictionary(c => c.TimeId, c => c.Posicao);

            var doMataMata = mataMata
                .Where(k => k.LigaId == ligaId)
                .Select(k => new JogoKnockoutInput(k.Fase, k.TimeCasaId, k.TimeForaId, k.VencedorId));

            var mapa = PosicaoFinalLiga.Calcular(tabela, doMataMata);
            posicoesFinais[ligaId] = mapa;
            return mapa;
        }

        string? FaseDoTime(Guid ligaId, Guid timeId, bool campeao)
        {
            if (campeao) return "Campeão";

            var doTime = mataMata
                .Where(k => k.LigaId == ligaId && (k.TimeCasaId == timeId || k.TimeForaId == timeId))
                .ToList();

            if (doTime.Count == 0)
                return mataMata.Any(k => k.LigaId == ligaId)
                    ? ligas.Any(l => l.LigaId == ligaId && l.FormatoCopa == FormatoCopa.FaseDeLiga && l.Tipo == TipoCompetition.Copa)
                        ? "Fase de liga" : "Fase de grupos"
                    : null;

            var maisLonge = doTime.MaxBy(k => FasesKnockout.Ordem(k.Fase))!.Fase;
            if (FasesKnockout.EhPlayoff(maisLonge)) return "Playoff";
            return maisLonge switch
            {
                FaseKnockout.Final => "Vice",
                FaseKnockout.Semi1 or FaseKnockout.Semi2 => "Semifinal",
                FaseKnockout.QF1 or FaseKnockout.QF2 or FaseKnockout.QF3 or FaseKnockout.QF4 => "Quartas",
                FaseKnockout.PlayIn_A or FaseKnockout.PlayIn_B or FaseKnockout.PlayIn_C => "Repescagem",
                _ => null
            };
        }

        // Guarda a data da passagem para a carreira sair na ordem em que ele viveu.
        // Subiu ou caiu? Quem responde é a divisão em que o clube apareceu na temporada seguinte.
        var divisoesPorTemporada = ligas
            .Where(l => l.Tipo == TipoCompetition.Liga && l.Divisao != null)
            .SelectMany(l => classificacoes.Where(c => c.LigaId == l.LigaId)
                .Select(c => new { c.TimeId, Temporada = l.Temporada!.Value, Divisao = l.Divisao!.Value }))
            .ToLookup(x => (x.TimeId, x.Temporada), x => x.Divisao);

        // Enquanto a temporada seguinte não foi montada, quem responde é a tabela: a zona em que o
        // clube terminou e, para quem caiu no playoff, o resultado dele. Mesma regra da virada.
        var playoffSerieA = ligas
            .Where(l => l.Tipo == TipoCompetition.Liga && l.Divisao == Divisao.SerieA)
            .Select(l => l.LigaId)
            .ToList();

        var playoffs = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => playoffSerieA.Contains(p.Rodada.LigaId) && p.Rodada.Numero == NumeroPlayoffAcesso
                            && p.Status == PartidaStatus.Encerrada)
                .Select(p => new { p.Rodada.LigaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId })
                .ToListAsync(ct))
            .Select(p => new
            {
                Temporada = ligas.First(l => l.LigaId == p.LigaId).Temporada!.Value,
                p.TimeCasaId,
                p.TimeForaId,
                Vencedor = LigaDesempate.VencedorDoJogoDecisivo(p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId)
            })
            .Where(p => p.Vencedor != null)
            .ToList();

        string? PelaTabela(Guid ligaId, Guid timeId, int temporada, Divisao divisao, int? vagasDiretas, int? vagasPlayoff)
        {
            var tabela = classificacoes.Where(c => c.LigaId == ligaId && c.Posicao > 0).ToList();
            var doTime = tabela.FirstOrDefault(c => c.TimeId == timeId);
            if (doTime is null) return null;

            var regra = LigaRegraZonas.De(TipoCompetition.Liga, divisao, vagasDiretas, vagasPlayoff);
            switch (LigaZonas.Zona(regra, doTime.Posicao, tabela.Count))
            {
                case ZonaClassificacao.Rebaixamento: return "Rebaixado";
                case ZonaClassificacao.AcessoDireto or ZonaClassificacao.CampeaoComAcesso: return "Acesso";
                case ZonaClassificacao.PlayoffRebaixamento or ZonaClassificacao.PlayoffAcesso:
                    var jogo = playoffs.FirstOrDefault(p => p.Temporada == temporada && (p.TimeCasaId == timeId || p.TimeForaId == timeId));
                    if (jogo is null) return null;
                    var venceu = jogo.Vencedor == timeId;
                    return divisao == Divisao.SerieA
                        ? (venceu ? null : "Rebaixado")
                        : (venceu ? "Acesso" : null);
                default: return null;
            }
        }

        string? DesfechoDaTemporada(Guid ligaId, Guid timeId, int temporada, Divisao? divisao, int? vagasDiretas, int? vagasPlayoff)
        {
            if (divisao is null) return null;

            var seguinte = divisoesPorTemporada[(timeId, temporada + 1)].ToList();
            if (seguinte.Count == 0) return PelaTabela(ligaId, timeId, temporada, divisao.Value, vagasDiretas, vagasPlayoff);

            if (divisao == Divisao.SerieA && seguinte.All(d => d == Divisao.SerieB)) return "Rebaixado";
            if (divisao == Divisao.SerieB && seguinte.Any(d => d == Divisao.SerieA)) return "Acesso";
            return null;
        }

        var temporadas = new List<(DateTime Desde, TipoCompetition Tipo, TreinadorTemporadaDto Linha)>();

        foreach (var passagem in treinador.Passagens)
        {
            // A competição entra quando ele comandou o clube em algum jogo dela: quem assume
            // no meio da temporada também a disputou, e o período só encostar nela não basta
            // (troca de clube no meio da temporada não leva as competições do outro clube).
            var dele = JogosDa(passagem);

            foreach (var liga in ligas.Where(l => dele.Any(j => j.LigaId == l.LigaId)))
            {
                var comecou = liga.DataInicio.Date;
                var acabou = (ultimoJogo.TryGetValue(liga.LigaId, out var fim) ? fim : liga.DataFim).Date;

                var campeao = liga.CampeaoTimeId == passagem.TimeId;
                var naTabela = liga.Tipo == TipoCompetition.Liga;

                // A posição só vale quando a competição acabou (durante a temporada ela ainda muda).
                var encerrada = liga.Status == LigaStatus.Encerrada;

                var campanha = Retrospecto(dele.Where(j => j.LigaId == liga.LigaId), passagem.TimeId);

                var posicaoFinal = naTabela && encerrada && PosicaoFinalDa(liga.LigaId).TryGetValue(passagem.TimeId, out var lugar)
                    ? lugar
                    : (int?)null;

                temporadas.Add((passagem.Desde, liga.Tipo, new TreinadorTemporadaDto(
                    liga.Temporada!.Value,
                    passagem.TimeId,
                    passagem.TimeNome,
                    passagem.Papel,
                    LigaLabels.Competicao(liga.Tipo, liga.Divisao),
                    posicaoFinal,
                    naTabela ? totalPorLiga.GetValueOrDefault(liga.LigaId) : null,
                    campeao,
                    Movimento(passagem, comecou, acabou, encerrada),
                    campanha,
                    naTabela ? null : FaseDoTime(liga.LigaId, passagem.TimeId, campeao),
                    naTabela && encerrada ? DesfechoDaTemporada(liga.LigaId, passagem.TimeId, liga.Temporada!.Value, liga.Divisao, liga.VagasDiretas, liga.VagasPlayoff) : null)));
            }
        }

        return new TreinadorCarreiraDto(
            treinador.TreinadorId,
            treinador.Nome,
            treinador.Ativo,
            passagensComRetrospecto,
            temporadas
                .OrderByDescending(t => t.Linha.Temporada)
                .ThenByDescending(t => t.Desde)
                .ThenBy(t => t.Tipo)
                .Select(t => t.Linha)
                .ToArray(),
            titulos,
            Somar(passagensComRetrospecto.Select(p => p.Retrospecto!)));
    }

    public async Task<IReadOnlyList<TreinadorConfrontoDto>> GetConfrontosAsync(Guid treinadorId, CancellationToken ct)
    {
        // Todas as passagens, de técnico e de auxiliar: as dele dizem os clubes, as dos outros dizem quem estava
        // do outro lado.
        var passagens = await _db.TreinadorPassagens.AsNoTracking()
            .Select(p => new ConfrontoTreinadores.Passagem(p.TreinadorId,
                new ComandoDoJogo.Periodo(p.PassagemId, p.TimeId, p.Papel, p.Desde, p.Ate, p.SaiuEm)))
            .ToListAsync(ct);

        var timeIds = passagens.Where(p => p.TreinadorId == treinadorId).Select(p => p.Periodo.TimeId).Distinct().ToList();
        if (timeIds.Count == 0) return Array.Empty<TreinadorConfrontoDto>();

        // O mata-mata de 2008 tem vencedor, mas as partidas ficaram "em andamento": o vencedor na chave também vale
        // como jogo encerrado.
        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(p => (p.Status == PartidaStatus.Encerrada
                         || _db.LigaKnockoutJogos.Any(k => k.PartidaId == p.PartidaId && k.VencedorId != null))
                        && (p.IniciadaEm != null || p.EncerradaEm != null)
                        && (timeIds.Contains(p.TimeCasaId) || timeIds.Contains(p.TimeForaId)))
            .Select(p => new ConfrontoTreinadores.Jogo(p.PartidaId, p.Rodada.Liga.Nome,
                p.TimeCasaId, p.TimeCasa.TeamName, p.TimeForaId, p.TimeFora.TeamName,
                p.GolsCasa, p.GolsFora, p.IsWO, (p.IniciadaEm ?? p.EncerradaEm)!.Value))
            .ToListAsync(ct);

        var nomes = await _db.Treinadores.AsNoTracking().ToDictionaryAsync(t => t.TreinadorId, t => t.Nome, ct);

        return ConfrontoTreinadores.Calcular(treinadorId, jogos, passagens, nomes);
    }

    /// <summary>Os nomes que aparecem no cadastro do time saem das passagens que estão valendo.</summary>
    private async Task AtualizarNomesDosTimesAsync(IEnumerable<Guid> timeIds, CancellationToken ct)
    {
        var ids = timeIds.Distinct().ToList();
        if (ids.Count == 0) return;

        var times = await _db.Teams.Where(t => ids.Contains(t.TeamId)).ToListAsync(ct);
        var atuais = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => ids.Contains(p.TimeId) && p.Ate == null)
            .Select(p => new { p.TimeId, p.Papel, p.Treinador.Nome })
            .ToListAsync(ct);

        foreach (var time in times)
        {
            var doTime = atuais.Where(a => a.TimeId == time.TeamId).ToList();
            time.OwnerName = doTime.FirstOrDefault(a => a.Papel == PapelTreinador.Treinador)?.Nome ?? time.OwnerName;
            var auxiliares = doTime.Where(a => a.Papel == PapelTreinador.Auxiliar).Select(a => a.Nome).OrderBy(n => n).ToList();
            time.AuxiliarName = auxiliares.Count == 0 ? null : string.Join(" e ", auxiliares);
        }

        await _db.SaveChangesAsync(ct);
    }

    private record Jogo(Guid LigaId, Guid CasaId, Guid ForaId, int GolsCasa, int GolsFora, DateTime Quando);

    /// <summary>Soma os jogos olhando sempre do lado do clube que ele comandava.</summary>
    private static TreinadorRetrospectoDto Retrospecto(IEnumerable<Jogo> jogos, Guid timeId)
    {
        int j = 0, v = 0, e = 0, d = 0, gp = 0, gc = 0;

        foreach (var jogo in jogos)
        {
            var emCasa = jogo.CasaId == timeId;
            var feitos = emCasa ? jogo.GolsCasa : jogo.GolsFora;
            var sofridos = emCasa ? jogo.GolsFora : jogo.GolsCasa;

            j++;
            gp += feitos;
            gc += sofridos;

            if (feitos > sofridos) v++;
            else if (feitos < sofridos) d++;
            else e++;
        }

        return new TreinadorRetrospectoDto(j, v, e, d, gp, gc);
    }

    private static TreinadorRetrospectoDto Somar(IEnumerable<TreinadorRetrospectoDto> partes) =>
        partes.Aggregate(TreinadorRetrospectoDto.Vazio, (a, b) => new TreinadorRetrospectoDto(
            a.Jogos + b.Jogos, a.Vitorias + b.Vitorias, a.Empates + b.Empates,
            a.Derrotas + b.Derrotas, a.GolsPro + b.GolsPro, a.GolsContra + b.GolsContra));

    /// <summary>Se a pessoa pegou a temporada começada ou saiu antes do fim.</summary>
    private static string? Movimento(TreinadorPassagemDto passagem, DateTime comecou, DateTime acabou, bool encerrada)
    {
        var assumiuNoMeio = passagem.Desde.Date > comecou;
        var saiuNoMeio = passagem.Ate is DateTime saida && encerrada && saida.Date < acabou;

        if (assumiuNoMeio && saiuNoMeio) return "Assumiu e saiu no meio";
        if (assumiuNoMeio) return "Assumiu com a temporada em andamento";
        if (saiuNoMeio) return "Saiu no meio da temporada";
        return encerrada ? null : "Em andamento";
    }

    /// <summary>
    /// Os períodos se cruzam quando um começa antes do outro acabar. A data de saída é o dia
    /// em que a pessoa deixa o clube, então o substituto pode entrar nesse mesmo dia.
    /// </summary>
    private static bool SePisam(DateTime desdeA, DateTime? ateA, DateTime desdeB, DateTime? ateB) =>
        desdeA.Date < (ateB?.Date ?? DateTime.MaxValue) && desdeB.Date < (ateA?.Date ?? DateTime.MaxValue);

    private static string Rotulo(PapelTreinador papel) => papel == PapelTreinador.Auxiliar ? "auxiliar" : "treinador";

    /// <summary>Quantos podem estar no clube ao mesmo tempo em cada papel.</summary>
    public static int VagasPorPapel(PapelTreinador papel) => papel == PapelTreinador.Auxiliar ? 2 : 1;

    private static string GerarToken(string nome)
    {
        var limpo = new string(nome.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).Take(10).ToArray());
        return $"{(limpo.Length > 0 ? limpo : "CBFV")}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    public async Task DefinirMotivoSaidaAsync(Guid passagemId, MotivoSaidaTreinador motivo, CancellationToken ct)
    {
        var passagem = await _db.TreinadorPassagens.FirstOrDefaultAsync(p => p.PassagemId == passagemId, ct)
            ?? throw new InvalidOperationException("Passagem não encontrada.");
        if (passagem.Ate is null)
            throw new InvalidOperationException("A passagem ainda está valendo: use Encerrar.");
        passagem.MotivoSaida = motivo;
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Quando a saída aconteceu: o momento registrado ou, nas antigas, a tarde do dia da saída.</summary>
    private static DateTime MomentoDaSaida(DateTime? saiuEm, DateTime ate) => saiuEm ?? ate.Date.AddHours(18);

    public async Task<IReadOnlyList<PlantaoNoticiaDto>> GetNoticiasAsync(CancellationToken ct)
    {
        var passagens = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Papel == PapelTreinador.Treinador)
            .Select(p => new { p.PassagemId, p.TreinadorId, Nome = p.Treinador.Nome, p.TimeId, Time = p.Time.TeamName, p.Desde, p.Ate, p.MotivoSaida, p.SaiuEm })
            .ToListAsync(ct);

        var noticias = new List<PlantaoNoticiaDto>();
        foreach (var p in passagens)
        {
            var link = $"/treinadores/{p.TreinadorId}";
            // Saída: só as registradas com motivo (as antigas não dizem se foi demissão).
            if (p.Ate is DateTime ate && p.MotivoSaida is MotivoSaidaTreinador.PediuDemissao or MotivoSaidaTreinador.Demitido
                    or MotivoSaidaTreinador.FoiParaOutroClube)
            {
                var saiu = MomentoDaSaida(p.SaiuEm, ate);
                noticias.Add(p.MotivoSaida switch
                {
                    MotivoSaidaTreinador.PediuDemissao => new PlantaoNoticiaDto(saiu, PlantaoCategoria.Diretoria, "🚪",
                        $"{p.Nome} pede demissão do {p.Time}", "O clube procura um novo técnico", link, p.Time),
                    MotivoSaidaTreinador.Demitido => new PlantaoNoticiaDto(saiu, PlantaoCategoria.Diretoria, "🔴",
                        $"{p.Time} demite {p.Nome}", "A diretoria perdeu a paciência", link, p.Time),
                    // Para onde foi: a passagem seguinte dele como treinador, aberta a partir da saída.
                    _ => new PlantaoNoticiaDto(saiu, PlantaoCategoria.Diretoria, "✈️", $"{p.Nome} deixa o {p.Time}",
                        passagens.Where(o => o.TreinadorId == p.TreinadorId && o.TimeId != p.TimeId && o.Desde >= ate.AddDays(-7))
                            .OrderBy(o => o.Desde).FirstOrDefault() is { } destino
                            ? $"Vai comandar o {destino.Time}"
                            : "Vai treinar outro clube", link, p.Time)
                });
            }

            // Chegada: técnico novo num clube que já teve outro antes dele.
            var anterior = passagens
                .Where(o => o.TimeId == p.TimeId && o.PassagemId != p.PassagemId && o.Ate is not null && o.Ate <= p.Desde)
                .OrderByDescending(o => o.Ate)
                .FirstOrDefault();
            if (anterior is null || anterior.TreinadorId == p.TreinadorId) continue;
            // Logo depois da saída do anterior, para a notícia da chegada vir depois da notícia da saída.
            var saidaAnterior = MomentoDaSaida(anterior.SaiuEm, anterior.Ate!.Value);
            var quando = saidaAnterior.Date >= p.Desde.Date ? saidaAnterior.AddMinutes(1) : p.Desde.Date.AddHours(18);
            noticias.Add(new PlantaoNoticiaDto(quando, PlantaoCategoria.Diretoria, "🤝", $"{p.Nome} é o novo técnico do {p.Time}",
                $"Chega no lugar de {anterior.Nome}", link, p.Time));
        }

        return noticias.OrderByDescending(n => n.Data).ToArray();
    }

    private static TreinadorDto ToDto(Treinador t) =>
        new(t.TreinadorId, t.Nome, t.Token, t.Ativo,
            t.Passagens
                .OrderByDescending(p => p.Ate is null)
                .ThenByDescending(p => p.Desde)
                .Select(p => new TreinadorPassagemDto(p.PassagemId, p.TimeId, p.Time?.TeamName ?? "?", p.Papel, p.Desde, p.Ate,
                    MotivoSaida: p.MotivoSaida))
                .ToArray());
}
