using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Extensions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

public class LigaPublicService : ILigaPublicService
{
    private readonly DraftDbContext _db;

    public LigaPublicService(DraftDbContext db) => _db = db;

    public async Task<LigaDto?> GetAtualAsync(CancellationToken ct)
    {
        // Liga de base nunca é a "liga atual" (só vitrine do draft).
        var liga = await OrdenarPorRelevancia(_db.Ligas.AsNoTracking().SemBase().Include(x => x.Campeao).Where(x => x.Status != LigaStatus.Encerrada))
            .FirstOrDefaultAsync(ct)
            ?? await OrdenarPorRelevancia(_db.Ligas.AsNoTracking().SemBase().Include(x => x.Campeao))
                .FirstOrDefaultAsync(ct);

        return liga is null ? null : ToDto(liga);
    }

    /// <summary>
    /// Temporada mais recente primeiro; dentro dela, Liga antes de Copa e Série A antes da B.
    /// Assim a "liga atual" não depende de qual competição foi cadastrada por último.
    /// </summary>
    private static IQueryable<Liga> OrdenarPorRelevancia(IQueryable<Liga> ligas) =>
        ligas
            .OrderByDescending(x => x.Temporada ?? 0)
            .ThenBy(x => x.Tipo)
            .ThenBy(x => x.Divisao ?? Divisao.SerieA)
            .ThenByDescending(x => x.CriadoEm);

    public async Task<LigaDto?> GetByIdAsync(Guid ligaId, CancellationToken ct)
    {
        var liga = await _db.Ligas.AsNoTracking().Include(x => x.Campeao).FirstOrDefaultAsync(x => x.LigaId == ligaId, ct);
        return liga is null ? null : ToDto(liga);
    }

    public async Task<IReadOnlyList<LigaDto>> ListAtivasAsync(CancellationToken ct)
    {
        var ligas = await OrdenarPorRelevancia(_db.Ligas.AsNoTracking().Include(x => x.Campeao).Where(x => x.Status != LigaStatus.Encerrada))
            .ToListAsync(ct);

        return ligas.Select(ToDto).ToArray();
    }

    public async Task<IReadOnlyList<LigaEdicaoDto>> ListEdicoesAsync(CancellationToken ct)
    {
        // O formato de cada edição sai dos próprios dados dela (times, grupos, rodadas e fases),
        // porque a competição mudou de formato de uma temporada para outra.
        var ligas = await OrdenarPorRelevancia(_db.Ligas.AsNoTracking())
            .Select(l => new
            {
                l.LigaId,
                l.Nome,
                l.Temporada,
                l.Tipo,
                l.Divisao,
                l.Status,
                l.CampeaoTimeId,
                CampeaoNome = l.Campeao != null ? l.Campeao.TeamName : null,
                l.VagasDiretas,
                l.VagasPlayoff,
                l.DataInicio,
                l.DataFim,
                TimesInscritos = _db.LigaTimes.Count(t => t.LigaId == l.LigaId),
                TimesNaTabela = _db.LigaClassificacoes.Count(c => c.LigaId == l.LigaId),
                TimesNosGrupos = _db.LigaGruposTimes.Count(g => g.LigaId == l.LigaId),
                Grupos = _db.LigaGruposTimes.Where(g => g.LigaId == l.LigaId).Select(g => g.Grupo).Distinct().Count(),
                Rodadas = _db.LigaRodadas.Count(r => r.LigaId == l.LigaId && r.Numero > 0 && !r.Desempate),
                PartidasTotal = _db.LigaPartidas.Count(p => p.Rodada.LigaId == l.LigaId),
                PartidasJogadas = _db.LigaPartidas.Count(p => p.Rodada.LigaId == l.LigaId && p.Status == PartidaStatus.Encerrada)
            })
            .ToListAsync(ct);

        var fasesPorLiga = (await _db.LigaKnockoutJogos
                .AsNoTracking()
                .Select(k => new { k.LigaId, k.Fase })
                .Distinct()
                .ToListAsync(ct))
            .GroupBy(k => k.LigaId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<FaseKnockout>)g.Select(x => x.Fase).OrderBy(FasesKnockout.Ordem).ToArray());

        // Edições antigas foram encerradas sem gravar o campeão: nesses casos ele vem
        // do vencedor da final e, se a edição não teve mata-mata, do 1º da tabela.
        var campeaoDaFinal = (await _db.LigaKnockoutJogos
                .AsNoTracking()
                .Where(k => k.Fase == FaseKnockout.Final && k.VencedorId != null)
                .Select(k => new { k.LigaId, TimeId = k.VencedorId!.Value, Nome = k.Vencedor!.TeamName })
                .ToListAsync(ct))
            .GroupBy(k => k.LigaId)
            .ToDictionary(g => g.Key, g => (g.First().TimeId, g.First().Nome));

        var liderDaTabela = (await _db.LigaClassificacoes
                .AsNoTracking()
                .Where(c => c.Posicao == 1)
                .Select(c => new { c.LigaId, c.TimeId, Nome = c.Time.TeamName })
                .ToListAsync(ct))
            .GroupBy(c => c.LigaId)
            // Vários "1º" na mesma liga = grupos da Copa ou empate no topo: não define campeão.
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => (g.First().TimeId, g.First().Nome));

        (Guid? Id, string? Nome) Campeao(Guid ligaId, Guid? gravadoId, string? gravadoNome, LigaStatus status)
        {
            if (gravadoId is not null) return (gravadoId, gravadoNome);
            if (status != LigaStatus.Encerrada) return (null, null);
            if (campeaoDaFinal.TryGetValue(ligaId, out var daFinal)) return (daFinal.Item1, daFinal.Item2);
            return liderDaTabela.TryGetValue(ligaId, out var lider) ? (lider.Item1, lider.Item2) : (null, null);
        }

        return ligas.Select(l =>
        {
            var campeao = Campeao(l.LigaId, l.CampeaoTimeId, l.CampeaoNome, l.Status);

            return new LigaEdicaoDto(
                l.LigaId,
                l.Nome,
                l.Temporada,
                l.Tipo,
                l.Divisao,
                l.Status,
                campeao.Id,
                campeao.Nome,
                Math.Max(l.TimesInscritos, Math.Max(l.TimesNaTabela, l.TimesNosGrupos)),
                l.Grupos,
                l.Rodadas,
                l.PartidasJogadas,
                l.PartidasTotal,
                fasesPorLiga.GetValueOrDefault(l.LigaId, Array.Empty<FaseKnockout>()),
                l.VagasDiretas ?? 0,
                l.VagasPlayoff ?? 0,
                l.DataInicio,
                l.DataFim);
        }).ToArray();
    }

    public async Task<IReadOnlyList<LigaClassificacaoItemDto>> GetClassificacaoAsync(Guid ligaId, CancellationToken ct)
    {
        var classifs = await _db.LigaClassificacoes
            .AsNoTracking()
            .Where(x => x.LigaId == ligaId)
            .Include(x => x.Time)
            .OrderBy(x => x.Posicao)
            .ThenByDescending(x => x.Pontos)
            .ToListAsync(ct);

        var punicoes = await _db.LigaPunicoes
            .AsNoTracking()
            .Where(x => x.LigaId == ligaId)
            .GroupBy(x => x.TimeId)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(p => p.PontosSubtraidos), ct);

        return classifs.Select(c => new LigaClassificacaoItemDto(
            c.Posicao, c.TimeId, c.Time.TeamName,
            c.Pontos, c.Jogos, c.Vitorias, c.Empates, c.Derrotas,
            c.GolsPro, c.GolsContra, c.SaldoGols,
            c.CartoesAmarelos, c.CartoesVermelhos,
            punicoes.GetValueOrDefault(c.TimeId, 0),
            c.Grupo)).ToArray();
    }

    public async Task<IReadOnlyList<TimeTrajetoriaDto>> GetTrajetoriaTimeAsync(Guid timeId, CancellationToken ct)
    {
        var participacoes = await _db.LigaClassificacoes
            .AsNoTracking()
            .Where(c => c.TimeId == timeId
                        && c.Liga.Tipo == TipoCompetition.Liga
                        && c.Liga.Divisao != null
                        && c.Liga.Temporada != null)
            .Select(c => new
            {
                c.LigaId,
                Temporada = c.Liga.Temporada!.Value,
                Divisao = c.Liga.Divisao!.Value,
                c.Liga.Nome,
                c.Liga.Status,
                c.Liga.VagasDiretas,
                c.Liga.VagasPlayoff,
                CampeaoGravado = c.Liga.CampeaoTimeId == timeId,
                c.Posicao,
                TotalTimes = _db.LigaClassificacoes.Count(x => x.LigaId == c.LigaId)
            })
            .OrderBy(c => c.Temporada)
            .ToListAsync(ct);

        // Nas edições com mata-mata a tabela é só a fase regular: a posição que vale é a final.
        var posicoesFinais = await PosicoesFinaisAsync(participacoes.Select(p => p.LigaId), ct);

        var trajetoria = new List<TimeTrajetoriaDto>(participacoes.Count);

        for (int i = 0; i < participacoes.Count; i++)
        {
            var p = participacoes[i];
            var regra = LigaRegraZonas.De(TipoCompetition.Liga, p.Divisao, p.VagasDiretas, p.VagasPlayoff);
            var encerrada = p.Status == LigaStatus.Encerrada;

            var posicao = posicoesFinais.TryGetValue(p.LigaId, out var daLiga) && daLiga.TryGetValue(timeId, out var final)
                ? final
                : p.Posicao;

            // Subiu ou desceu = comparação com a divisão da temporada anterior do próprio time.
            var anterior = i > 0 ? participacoes[i - 1] : null;
            var movimento = anterior is null || anterior.Divisao == p.Divisao
                ? null
                : anterior.Divisao == Divisao.SerieB ? "Promovido" : "Rebaixado";

            trajetoria.Add(new TimeTrajetoriaDto(
                p.Temporada, p.Divisao, p.Nome, posicao, p.TotalTimes, encerrada,
                p.CampeaoGravado || (encerrada && posicao == 1),
                encerrada ? LigaZonas.Zona(regra, posicao, p.TotalTimes) : ZonaClassificacao.Nenhuma,
                movimento));
        }

        trajetoria.Reverse();
        return trajetoria;
    }

    public async Task<IReadOnlyList<TimeTituloCopaDto>> GetTitulosCopasTimeAsync(Guid timeId, CancellationToken ct)
    {
        return await _db.Ligas
            .AsNoTracking()
            .Where(l => (l.Tipo == TipoCompetition.Copa || l.Tipo == TipoCompetition.Supercopa)
                        && l.Status == LigaStatus.Encerrada
                        && l.CampeaoTimeId == timeId)
            .OrderByDescending(l => l.Temporada)
            .ThenByDescending(l => l.Tipo)
            .Select(l => new TimeTituloCopaDto(l.Temporada, l.Tipo, l.Nome))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Classificação final de cada liga: igual à tabela quando não houve mata-mata, e saída do
    /// chaveamento quando houve (o campeão é quem venceu a final).
    /// </summary>
    private async Task<Dictionary<Guid, IReadOnlyDictionary<Guid, int>>> PosicoesFinaisAsync(
        IEnumerable<Guid> ligaIds, CancellationToken ct)
    {
        var ids = ligaIds.Distinct().ToList();
        var resultado = new Dictionary<Guid, IReadOnlyDictionary<Guid, int>>();
        if (ids.Count == 0) return resultado;

        var jogos = (await _db.LigaKnockoutJogos.AsNoTracking()
                .Where(k => ids.Contains(k.LigaId))
                .Select(k => new { k.LigaId, k.Fase, k.TimeCasaId, k.TimeForaId, k.VencedorId })
                .ToListAsync(ct))
            .GroupBy(k => k.LigaId)
            .ToDictionary(g => g.Key, g => g.Select(k => new JogoKnockoutInput(k.Fase, k.TimeCasaId, k.TimeForaId, k.VencedorId)).ToList());

        if (jogos.Count == 0) return resultado;

        var tabelas = (await _db.LigaClassificacoes.AsNoTracking()
                .Where(c => ids.Contains(c.LigaId) && c.Grupo == null)
                .Select(c => new { c.LigaId, c.TimeId, c.Posicao })
                .ToListAsync(ct))
            .GroupBy(c => c.LigaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<Guid, int>)g.ToDictionary(c => c.TimeId, c => c.Posicao));

        foreach (var (ligaId, doMataMata) in jogos)
        {
            if (!tabelas.TryGetValue(ligaId, out var tabela)) continue;
            resultado[ligaId] = PosicaoFinalLiga.Calcular(tabela, doMataMata);
        }

        return resultado;
    }

    public async Task<IReadOnlyList<RankingClubeDto>> GetRankingClubesAsync(CancellationToken ct)
    {
        // Liga de base e os times dela ficam fora do ranking (só vitrine do draft).
        var nomes = await _db.Teams.AsNoTracking().SemBase()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        // Todo jogo encerrado conta: rodadas, mata-mata, jogo decisivo, mini liga e playoff de acesso.
        var partidas = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada)
            .Select(p => new RankingPartidaInput(p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora))
            .ToListAsync(ct);

        // Mesmo critério de campeão da página de Edições (inclui as edições antigas sem campeão gravado).
        var titulos = (await ListEdicoesAsync(ct))
            .Where(e => e.CampeaoTimeId is not null && e.Divisao != Divisao.Base)
            .Select(e => new RankingTituloInput(e.CampeaoTimeId!.Value, e.Tipo, e.Divisao))
            .ToList();

        var chaves = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => (k.Fase == FaseKnockout.Semi1 || k.Fase == FaseKnockout.Semi2 || k.Fase == FaseKnockout.Final)
                        && k.Liga.Divisao != Divisao.Base)
            .Select(k => new { k.Fase, k.TimeCasaId, k.TimeForaId })
            .ToListAsync(ct);

        // Na Supercopa quem entra em campo disputou uma final — menos na semifinal (rodada 1 das que têm 3 inscritos).
        var supercopasComSemifinal = await SupercopasComSemifinalAsync(ct);
        var supercopas = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => p.Rodada.Liga.Tipo == TipoCompetition.Supercopa)
                .Select(p => new { p.TimeCasaId, p.TimeForaId, p.Rodada.LigaId, p.Rodada.Numero })
                .ToListAsync(ct))
            .Select(p => new { p.TimeCasaId, p.TimeForaId, Final = !(supercopasComSemifinal.Contains(p.LigaId) && p.Numero == 1) })
            .ToList();

        var fases = chaves
            .SelectMany(k => new[] { k.TimeCasaId, k.TimeForaId }
                .Where(id => id is not null)
                .Select(id => new RankingFaseInput(id!.Value, k.Fase == FaseKnockout.Final)))
            .Concat(supercopas.SelectMany(p => new[]
            {
                new RankingFaseInput(p.TimeCasaId, p.Final),
                new RankingFaseInput(p.TimeForaId, p.Final)
            }))
            .ToList();

        // Posição só vale quando a liga acaba; durante a temporada contam os jogos.
        var tabelas = await _db.LigaClassificacoes.AsNoTracking().SemBase()
            .Where(c => c.Liga.Tipo == TipoCompetition.Liga
                        && c.Liga.Status == LigaStatus.Encerrada
                        && c.Grupo == null)
            .Select(c => new { c.LigaId, c.Liga.Divisao, c.TimeId, c.Posicao })
            .ToListAsync(ct);

        // Nas edições com mata-mata vale a classificação final, não a da fase regular.
        var posicoesFinais = await PosicoesFinaisAsync(tabelas.Select(c => c.LigaId), ct);

        var posicoes = tabelas
            .GroupBy(c => c.LigaId)
            .SelectMany(g => g.Select(c => new RankingPosicaoInput(
                c.TimeId,
                c.Divisao,
                posicoesFinais.TryGetValue(c.LigaId, out var daLiga) && daLiga.TryGetValue(c.TimeId, out var final) ? final : c.Posicao,
                g.Count())))
            .ToList();

        return RankingClubes.Calcular(nomes, partidas, titulos, fases, posicoes);
    }

    private const string SemTimeLabel = "Sem time";

    /// <summary>
    /// Time atual de cada jogador (elenco vigente), e nao o time pelo qual o evento
    /// foi registrado — assim quem foi transferido aparece no clube novo e quem foi
    /// dispensado aparece como "Sem time".
    /// </summary>
    private async Task<Dictionary<int, (Guid TimeId, string TimeNome)>> GetTimesAtuaisAsync(
        IReadOnlyCollection<int> jogadorIds, CancellationToken ct)
    {
        if (jogadorIds.Count == 0) return new Dictionary<int, (Guid, string)>();

        var rosters = await _db.TeamRosters
            .AsNoTracking()
            .Where(r => jogadorIds.Contains(r.PlayerId))
            .Select(r => new { r.PlayerId, r.TeamId, r.Team.TeamName })
            .ToListAsync(ct);

        return rosters
            .GroupBy(r => r.PlayerId)
            .ToDictionary(g => g.Key, g =>
            {
                var r = g.First();
                return (r.TeamId, r.TeamName);
            });
    }

    /// <summary>
    /// Time de cada jogador nas estatísticas de uma competição: o atual quando ele joga essa competição
    /// (transferido na Copa aparece no clube novo); se o clube novo está em outra (da Série B para a A),
    /// segue no último time pelo qual teve lance nela. Dispensado continua "Sem time".
    /// </summary>
    private async Task<Dictionary<int, (Guid TimeId, string TimeNome)>> GetTimesNaCompeticaoAsync(
        Guid ligaId, IReadOnlyCollection<(int JogadorId, Guid TimeId, DateTime Quando)> lances, CancellationToken ct)
    {
        var times = await GetTimesAtuaisAsync(lances.Select(l => l.JogadorId).Distinct().ToArray(), ct);

        var daCompeticao = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => p.Rodada.LigaId == ligaId)
                .Select(p => new { p.TimeCasaId, p.TimeForaId })
                .ToListAsync(ct))
            .SelectMany(p => new[] { p.TimeCasaId, p.TimeForaId })
            .ToHashSet();

        var antigos = lances
            .Where(l => times.TryGetValue(l.JogadorId, out var atual) && !daCompeticao.Contains(atual.TimeId))
            .GroupBy(l => l.JogadorId)
            .ToDictionary(g => g.Key, g => g.MaxBy(l => l.Quando).TimeId);
        if (antigos.Count == 0) return times;

        var ids = antigos.Values.Distinct().ToList();
        var nomes = await _db.Teams.AsNoTracking()
            .Where(t => ids.Contains(t.TeamId))
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
        foreach (var (jogadorId, timeId) in antigos)
            times[jogadorId] = (timeId, nomes.GetValueOrDefault(timeId, "?"));
        return times;
    }

    private static (Guid TimeId, string TimeNome) ResolveTimeAtual(
        IReadOnlyDictionary<int, (Guid TimeId, string TimeNome)> timesAtuais, int jogadorId) =>
        timesAtuais.TryGetValue(jogadorId, out var time) ? time : (Guid.Empty, SemTimeLabel);

    public async Task<CalendarioTemporadaDto?> GetCalendarioAtualAsync(CancellationToken ct)
    {
        var temporada = await _db.Ligas.AsNoTracking().SemBase()
            .Where(l => l.Temporada != null && l.Tipo == TipoCompetition.Liga)
            .MaxAsync(l => l.Temporada, ct);
        if (temporada is not int t) return null;

        var datas = await CalendarioDaTemporada.MontarComDatasGravadasAsync(_db, t, ct);
        return new CalendarioTemporadaDto(t, await CalendarioDaTemporada.AberturaAsync(_db, t, ct), datas ?? Array.Empty<DataDaTemporada>());
    }

    public async Task<PowerRankingDto> GetPowerRankingAsync(CancellationToken ct)
    {
        // Entram os times com elenco; a divisão é a da liga em andamento.
        var elencos = await _db.TeamRosters.AsNoTracking()
            .Select(r => new { r.TeamId, r.Team.TeamName, r.Player.Overall })
            .ToListAsync(ct);

        var divisoes = await _db.LigaTimes.AsNoTracking()
            .Where(t => t.Liga.Tipo == TipoCompetition.Liga && t.Liga.Status != LigaStatus.Encerrada)
            .Select(t => new { t.TimeId, t.Liga.Divisao })
            .ToListAsync(ct);
        var divisaoPorTime = divisoes
            .GroupBy(d => d.TimeId)
            .ToDictionary(g => g.Key, g => g.Min(d => d.Divisao));

        var times = elencos
            .GroupBy(e => (e.TeamId, e.TeamName))
            .Select(g => new PowerRankingTimeInput(
                g.Key.TeamId, g.Key.TeamName, divisaoPorTime.GetValueOrDefault(g.Key.TeamId),
                g.Select(e => e.Overall).ToList()))
            .ToList();

        // W.O. não diz nada sobre a força do time e fica de fora.
        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Status == PartidaStatus.Encerrada && !p.IsWO)
            .Select(p => new
            {
                p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.EncerradaEm,
                p.Rodada.DataHora, p.Rodada.Numero, Temporada = p.Rodada.Liga.Temporada, LigaCriadaEm = p.Rodada.Liga.CriadoEm
            })
            .ToListAsync(ct);

        var inputs = partidas
            .Select(p =>
            {
                var quando = p.EncerradaEm ?? p.DataHora ?? p.LigaCriadaEm.AddMinutes(p.Numero);
                // Brasília é UTC-3 o ano todo (sem horário de verão desde 2019).
                return new PowerRankingPartidaInput(
                    p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora,
                    p.Temporada ?? p.LigaCriadaEm.Year, DateOnly.FromDateTime(quando.AddHours(-3)), quando);
            })
            .ToList();

        return PowerRanking.Calcular(times, inputs);
    }

    public async Task<IReadOnlyList<LigaArtilheiroDto>> GetArtilheirosAsync(Guid ligaId, CancellationToken ct)
    {
        // O playoff de acesso fica guardado na Série A, mas não conta nas estatísticas dela (só no histórico).
        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(x => x.Partida.Rodada.LigaId == ligaId && x.Partida.Rodada.Numero != NumeroPlayoffAcesso)
            .Include(x => x.Jogador)
            .ToListAsync(ct);

        var timesAtuais = await GetTimesNaCompeticaoAsync(ligaId,
            eventos.Where(e => e.Tipo == TipoEvento.Gol).Select(e => (e.JogadorId, e.TimeId, e.CriadoEm)).ToList(), ct);

        var gols = eventos
            .Where(e => e.Tipo == TipoEvento.Gol)
            .GroupBy(e => e.JogadorId)
            .Select(g =>
            {
                var primeiro = g.First();
                var assistencias = eventos.Count(e => e.Tipo == TipoEvento.Gol && e.AssistenteId == primeiro.JogadorId);
                var (timeId, timeNome) = ResolveTimeAtual(timesAtuais, primeiro.JogadorId);
                return new LigaArtilheiroDto(
                    primeiro.JogadorId,
                    primeiro.Jogador.Name,
                    timeId,
                    timeNome,
                    g.Count(),
                    assistencias);
            })
            .OrderByDescending(x => x.Gols)
            .ThenByDescending(x => x.Assistencias)
            .ToArray();

        return gols;
    }

    public async Task<IReadOnlyList<LigaArtilheiroDto>> GetAssistenciasAsync(Guid ligaId, CancellationToken ct)
    {
        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(x => x.Tipo == TipoEvento.Gol && x.AssistenteId != null
                        && x.Partida.Rodada.LigaId == ligaId && x.Partida.Rodada.Numero != NumeroPlayoffAcesso)
            .Include(x => x.Assistente)
            .ToListAsync(ct);

        var timesAtuais = await GetTimesNaCompeticaoAsync(ligaId,
            eventos.Select(e => (e.AssistenteId!.Value, e.TimeId, e.CriadoEm)).ToList(), ct);

        return eventos
            .GroupBy(e => e.AssistenteId!.Value)
            .Select(g =>
            {
                var player = g.First().Assistente!;
                var (timeId, timeNome) = ResolveTimeAtual(timesAtuais, player.PlayerId);
                return new LigaArtilheiroDto(
                    player.PlayerId,
                    player.Name,
                    timeId,
                    timeNome,
                    0,
                    g.Count());
            })
            .OrderByDescending(x => x.Assistencias)
            .ThenBy(x => x.JogadorNome)
            .ToArray();
    }

    public async Task<MomentosDosGolsDto> GetMomentosDosGolsAsync(Guid ligaId, CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        var fases = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => k.LigaId == ligaId && k.PartidaId != null)
            .ToDictionaryAsync(k => k.PartidaId!.Value, k => k.Fase, ct);

        var partidas = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => p.Rodada.LigaId == ligaId && p.Status == PartidaStatus.Encerrada && !p.IsWO)
                .OrderBy(p => p.EncerradaEm)
                .Select(p => new { p.PartidaId, p.Rodada.Numero, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora })
                .ToListAsync(ct))
            .Select(p => new MomentoPartidaInput(
                p.PartidaId, RotuloDoJogo(p.Numero, fases.TryGetValue(p.PartidaId, out var fase) ? fase : null),
                p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora))
            .ToList();

        var gols = await _db.LigaEventos.AsNoTracking()
            .Where(e => e.Partida.Rodada.LigaId == ligaId && (e.Tipo == TipoEvento.Gol || e.Tipo == TipoEvento.GolContra))
            .Select(e => new MomentoGolInput(e.PartidaId, e.TimeId, e.JogadorId, e.Jogador.Name, e.Minuto, e.CriadoEm,
                e.Tipo == TipoEvento.GolContra))
            .ToListAsync(ct);

        return MomentosDosGols.Calcular(partidas, gols, nomes);
    }

    /// <summary>"3ª rodada", a fase do mata-mata ou "Jogo extra" (mini liga, decisivo, playoff).</summary>
    private static string RotuloDoJogo(int numeroDaRodada, FaseKnockout? fase) =>
        fase is FaseKnockout f ? FasesKnockout.Nome(f)
            : numeroDaRodada > 0 ? $"{numeroDaRodada}ª rodada" : "Jogo extra";

    /// <summary>Gols (sem os contra) e os jogos deles, de uma competição ou de todas.</summary>
    private async Task<(List<LanceGolInput> Gols, List<JogoGolInput> Jogos)> GolsComJogosAsync(Guid? ligaId, int? temporada, CancellationToken ct)
    {
        var eventos = _db.LigaEventos.AsNoTracking().Where(e => e.Tipo == TipoEvento.Gol);
        if (ligaId is not null)
            eventos = eventos.Where(e => e.Partida.Rodada.LigaId == ligaId);
        else
            eventos = eventos.SemBase(); // Liga de base fica fora do histórico geral (só vitrine do draft).
        if (temporada is not null)
            eventos = eventos.Where(e => e.Partida.Rodada.Liga.Temporada == temporada);

        var gols = await eventos
            .Select(e => new LanceGolInput(e.PartidaId, e.TimeId, e.JogadorId, e.Jogador.Name,
                e.AssistenteId, e.Assistente != null ? e.Assistente.Name : null, e.Minuto, e.CriadoEm))
            .ToListAsync(ct);

        var ids = gols.Select(g => g.PartidaId).Distinct().ToList();
        var fases = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => k.PartidaId != null && ids.Contains(k.PartidaId.Value))
            .ToDictionaryAsync(k => k.PartidaId!.Value, k => k.Fase, ct);
        var jogos = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => ids.Contains(p.PartidaId))
                .Select(p => new
                {
                    p.PartidaId, Competicao = p.Rodada.Liga.Nome, p.Rodada.Numero, p.TimeCasaId, p.TimeForaId,
                    p.GolsCasa, p.GolsFora, Quando = p.EncerradaEm ?? p.DataHora ?? p.Rodada.DataHora
                })
                .ToListAsync(ct))
            .Select(p => new JogoGolInput(p.PartidaId, p.Competicao,
                RotuloDoJogo(p.Numero, fases.TryGetValue(p.PartidaId, out var fase) ? fase : null),
                p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.Quando))
            .ToList();

        return (gols, jogos);
    }

    public async Task<IReadOnlyList<DuplaDto>> GetDuplasAsync(Guid? ligaId, int? temporada, CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking().ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
        var (gols, jogos) = await GolsComJogosAsync(ligaId, temporada, ct);
        return DuplasECarrascos.Duplas(gols, jogos, nomes);
    }

    public async Task<IReadOnlyList<CarrascoDto>> GetCarrascosAsync(int? temporada, CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking().ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
        var (gols, jogos) = await GolsComJogosAsync(null, temporada, ct);
        return DuplasECarrascos.Carrascos(gols, jogos, nomes);
    }

    public async Task<IReadOnlyList<LigaCartaoEstatDto>> GetCartoesEstatAsync(Guid ligaId, CancellationToken ct)
    {
        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(x => (x.Tipo == TipoEvento.CartaoAmarelo || x.Tipo == TipoEvento.CartaoVermelho)
                        && x.Partida.Rodada.LigaId == ligaId && x.Partida.Rodada.Numero != NumeroPlayoffAcesso)
            .Include(x => x.Jogador)
            .ToListAsync(ct);

        var timesAtuais = await GetTimesNaCompeticaoAsync(ligaId,
            eventos.Select(e => (e.JogadorId, e.TimeId, e.CriadoEm)).ToList(), ct);

        return eventos
            .GroupBy(e => e.JogadorId)
            .Select(g =>
            {
                var primeiro = g.First();
                var (timeId, timeNome) = ResolveTimeAtual(timesAtuais, primeiro.JogadorId);
                return new LigaCartaoEstatDto(
                    primeiro.JogadorId,
                    primeiro.Jogador.Name,
                    timeId,
                    timeNome,
                    g.Count(e => e.Tipo == TipoEvento.CartaoAmarelo),
                    g.Count(e => e.Tipo == TipoEvento.CartaoVermelho));
            })
            .OrderByDescending(x => x.CartoesVermelhos)
            .ThenByDescending(x => x.CartoesAmarelos)
            .ToArray();
    }

    public async Task<IReadOnlyList<LigaKnockoutJogoDto>> GetKnockoutAsync(Guid ligaId, CancellationToken ct)
    {
        var jogos = await _db.LigaKnockoutJogos
            .AsNoTracking()
            .Where(x => x.LigaId == ligaId)
            .Include(x => x.TimeCasa)
            .Include(x => x.TimeFora)
            .Include(x => x.Vencedor)
            .Include(x => x.Partida)
            .Include(x => x.Liga)
            .ToListAsync(ct);

        return jogos.OrderBy(x => FasesKnockout.Ordem(x.Fase)).Select(ToKnockoutJogoDto).ToArray();
    }

    public async Task<IReadOnlyList<LigaGrupoTimeDto>> GetGruposAsync(Guid ligaId, CancellationToken ct)
    {
        var grupos = await _db.LigaGruposTimes
            .AsNoTracking()
            .Where(x => x.LigaId == ligaId)
            .Include(x => x.Time)
            .OrderBy(x => x.Grupo)
            .ThenBy(x => x.Time.TeamName)
            .ToListAsync(ct);

        return grupos.Select(g => new LigaGrupoTimeDto(g.LigaId, g.TimeId, g.Time.TeamName, g.Grupo)).ToArray();
    }

    public async Task<IReadOnlyList<LigaRodadaComPartidasDto>> GetRodadasComPartidasAsync(Guid ligaId, CancellationToken ct)
    {
        var rodadas = await _db.LigaRodadas
            .AsNoTracking()
            .Where(x => x.LigaId == ligaId && x.Numero > 0)
            .Include(x => x.Partidas).ThenInclude(p => p.TimeCasa)
            .Include(x => x.Partidas).ThenInclude(p => p.TimeFora)
            .OrderBy(x => x.Numero)
            .ToListAsync(ct);

        // Supercopa com semifinal (3 inscritos): rodada 1 é a semifinal e a 2 é a final.
        var comSemifinal = (await SupercopasComSemifinalAsync(ct)).Contains(ligaId);
        return rodadas.Select(r => RodadaComPartidas(r, comSemifinal ? (r.Numero == 1 ? "Semifinal" : "Final") : null)).ToArray();
    }

    /// <summary>Supercopas com semifinal: as que têm 3 inscritos (o mesmo time ganhou a Série A e a Copa).</summary>
    private async Task<HashSet<Guid>> SupercopasComSemifinalAsync(CancellationToken ct) =>
        (await _db.LigaTimes.AsNoTracking()
            .Where(t => t.Liga.Tipo == TipoCompetition.Supercopa)
            .GroupBy(t => t.LigaId)
            .Where(g => g.Count() > 2)
            .Select(g => g.Key)
            .ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<SelecaoRodadaJogadorDto>>> GetSelecoesDasRodadasAsync(Guid ligaId, CancellationToken ct)
    {
        // Posicao = onde ele jogou na partida (na regra nova); senão, a do cadastro.
        var selecoes = await SelecoesDasRodadas.MontarAsync(_db, n => n.Partida.Rodada.LigaId == ligaId, ct);
        return selecoes.ToDictionary(
            s => s.Key,
            s => (IReadOnlyList<SelecaoRodadaJogadorDto>)s.Value.Escolhidos
                .Select(e => new SelecaoRodadaJogadorDto(
                    e.Jogador.JogadorId, e.Jogador.Nome, e.Jogador.PositionId.ToPositionSigla(), e.Jogador.TimeId,
                    e.Jogador.TimeNome, e.Jogador.Nota, e.Jogador.MelhorEmCampo, e.Linha, s.Value.RegraNova))
                .ToList());
    }

    public async Task<IReadOnlyList<NotaMediaJogadorDto>> GetMediasNotasAsync(Guid ligaId, CancellationToken ct)
    {
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => n.Partida.Rodada.LigaId == ligaId && n.Partida.Rodada.Numero != NumeroPlayoffAcesso)
            .Select(n => new
            {
                n.JogadorId, n.Jogador.Name, n.Jogador.PositionId, TimeNome = n.Time.TeamName,
                n.Nota, n.MelhorEmCampo, Quando = n.Partida.EncerradaEm ?? n.Partida.IniciadaEm
            })
            .ToListAsync(ct);

        return notas
            .GroupBy(n => n.JogadorId)
            .Select(g =>
            {
                var ultimo = g.OrderByDescending(n => n.Quando).First();
                return new NotaMediaJogadorDto(
                    g.Key, ultimo.Name, ((int)ultimo.PositionId).ToPositionSigla(), ultimo.TimeNome,
                    g.Count(), MediaDeNotas.SemAPior(g.Select(n => n.Nota)), g.Max(n => n.Nota), g.Count(n => n.MelhorEmCampo));
            })
            .OrderByDescending(m => m.Media)
            .ThenByDescending(m => m.Jogos)
            .ThenBy(m => m.JogadorNome)
            .ToList();
    }

    public async Task<IReadOnlyList<LigaRodadaComPartidasDto>> GetJogosExtrasAsync(Guid ligaId, CancellationToken ct)
    {
        var liga = await _db.Ligas.AsNoTracking().FirstOrDefaultAsync(l => l.LigaId == ligaId, ct);
        if (liga is null || liga.Tipo != TipoCompetition.Liga) return Array.Empty<LigaRodadaComPartidasDto>();

        // O playoff de acesso fica na Série A; na página da Série B aparece o mesmo jogo.
        var serieAId = liga.Divisao == Divisao.SerieB && liga.Temporada is int temporada
            ? await _db.Ligas.AsNoTracking()
                .Where(l => l.Temporada == temporada && l.Tipo == TipoCompetition.Liga && l.Divisao == Divisao.SerieA)
                .Select(l => (Guid?)l.LigaId)
                .FirstOrDefaultAsync(ct)
            : null;

        var rodadas = await _db.LigaRodadas
            .AsNoTracking()
            .Where(x => ((x.LigaId == ligaId && x.Numero <= 0) || (x.LigaId == serieAId && x.Numero == NumeroPlayoffAcesso))
                        && x.Partidas.Any())
            .Include(x => x.Partidas).ThenInclude(p => p.TimeCasa)
            .Include(x => x.Partidas).ThenInclude(p => p.TimeFora)
            .ToListAsync(ct);

        // Mini liga (0) e decisão do título (-1) antes do playoff (-2); as rodadas da mini liga na
        // ordem em que foram jogadas.
        var ordenadas = rodadas
            .OrderByDescending(r => r.Numero)
            .ThenBy(r => r.DataHora ?? r.Partidas.Min(p => p.IniciadaEm) ?? DateTime.MaxValue)
            .ThenBy(r => r.RodadaId)
            .ToList();

        var rodadasDaMiniLiga = ordenadas.Count(r => r.Numero == NumeroMiniLiga);
        var miniLiga = 0;
        return ordenadas.Select(r => RodadaComPartidas(r, r.Numero switch
        {
            NumeroMiniLiga => rodadasDaMiniLiga > 1 ? $"Mini liga do título · {++miniLiga}ª rodada" : "Mini liga do título",
            NumeroJogoDecisivo => "Jogo decisivo do título",
            _ => "Playoff de acesso"
        })).ToArray();
    }

    // Rodadas sentinela da Liga (LigaAdminService / LigaTemporadaService).
    private const int NumeroMiniLiga = 0;
    private const int NumeroJogoDecisivo = -1;
    private const int NumeroPlayoffAcesso = -2;

    private static LigaRodadaComPartidasDto RodadaComPartidas(LigaRodada r, string? titulo = null) => new(
        r.RodadaId, r.LigaId, r.Numero,
        // Na ordem em que os jogos saem (as estreias são uma depois da outra).
        r.Partidas
            .OrderBy(p => p.DataHora ?? r.DataHora ?? DateTime.MaxValue)
            .Select(p => new LigaPartidaDto(
                p.PartidaId, p.RodadaId, r.Numero,
                p.TimeCasaId, p.TimeCasa?.TeamName ?? "?",
                p.TimeForaId, p.TimeFora?.TeamName ?? "?",
                p.GolsCasa, p.GolsFora, p.Status, p.IsWO,
                p.TemPenaltis, p.PenaltisVencedorId, p.IniciadaEm, p.EncerradaEm, p.YoutubeVideoId,
                p.DataHora ?? r.DataHora, p.DataHora is not null)).ToArray(),
        r.Desempate, r.DataHora, titulo);

    public async Task<IReadOnlyList<LigaEventoDto>> GetGolsRodadaAsync(Guid rodadaId, CancellationToken ct)
    {
        return await _db.LigaEventos
            .AsNoTracking()
            .Where(x => x.Partida.RodadaId == rodadaId
                        && (x.Tipo == TipoEvento.Gol || x.Tipo == TipoEvento.GolContra))
            .OrderBy(x => x.Minuto)
            .ThenBy(x => x.CriadoEm)
            .Select(e => new LigaEventoDto(
                e.EventoId,
                e.PartidaId,
                e.Tipo,
                e.TimeId,
                e.Time.TeamName,
                e.JogadorId,
                e.Jogador.Name,
                e.AssistenteId,
                e.Assistente != null ? e.Assistente.Name : null,
                e.Minuto,
                e.CriadoEm,
                null,
                null))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LigaEventoDto>> GetEventosPartidaAsync(Guid partidaId, CancellationToken ct)
    {
        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(x => x.PartidaId == partidaId)
            .Include(x => x.Jogador)
            .Include(x => x.Time)
            .Include(x => x.Assistente)
            .Include(x => x.JogadorSaiu)
            .OrderBy(x => x.Minuto)
            .ThenBy(x => x.CriadoEm)
            .ToListAsync(ct);

        return eventos.Select(e => new LigaEventoDto(
            e.EventoId,
            e.PartidaId,
            e.Tipo,
            e.TimeId,
            e.Time?.TeamName ?? "?",
            e.JogadorId,
            e.Jogador?.Name ?? "?",
            e.AssistenteId,
            e.Assistente?.Name,
            e.Minuto,
            e.CriadoEm,
            e.JogadorSaiuId,
            e.JogadorSaiu?.Name)).ToArray();
    }

    public async Task<TelaoJogoDto?> GetTelaoJogoAsync(Guid partidaId, CancellationToken ct)
    {
        var p = await _db.LigaPartidas
            .AsNoTracking()
            .Include(x => x.Rodada).ThenInclude(r => r.Liga)
            .Include(x => x.TimeCasa)
            .Include(x => x.TimeFora)
            .Include(x => x.PenaltisVencedor)
            .FirstOrDefaultAsync(x => x.PartidaId == partidaId, ct);
        if (p is null) return null;

        var liga = p.Rodada.Liga;
        var fase = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => k.PartidaId == partidaId)
            .Select(k => (FaseKnockout?)k.Fase)
            .FirstOrDefaultAsync(ct);

        var supercopaComSemifinal = liga.Tipo == TipoCompetition.Supercopa
                                    && await _db.LigaTimes.CountAsync(t => t.LigaId == liga.LigaId, ct) > 2;
        var rotulo = fase is not null ? FasesKnockout.Rotulo(fase.Value, liga.FormatoCopa == FormatoCopa.FaseDeLiga && liga.Tipo == TipoCompetition.Copa)
            : supercopaComSemifinal ? (p.Rodada.Numero == 1 ? "Semifinal" : "Final")
            : liga.Tipo == TipoCompetition.Supercopa ? "Jogo único"
            : p.Rodada.Desempate ? "Jogo decisivo"
            : $"Rodada {p.Rodada.Numero}";

        return new TelaoJogoDto(
            p.PartidaId, liga.LigaId, liga.Nome, liga.Tipo, rotulo,
            p.TimeCasaId, p.TimeCasa?.TeamName ?? "?",
            p.TimeForaId, p.TimeFora?.TeamName ?? "?",
            p.Status, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedor?.TeamName,
            p.DataHora ?? p.Rodada.DataHora, p.YoutubeVideoId);
    }

    public async Task<PartidaEscalacoesDto?> GetEscalacoesPartidaAsync(Guid partidaId, CancellationToken ct)
    {
        var partida = await _db.LigaPartidas
            .AsNoTracking()
            .Include(p => p.TimeCasa)
            .Include(p => p.TimeFora)
            .FirstOrDefaultAsync(p => p.PartidaId == partidaId, ct);
        if (partida is null) return null;

        var linhas = await EscalacaoPartidaLoader.CarregarAsync(_db, partida, ct);
        var eventos = await GetEventosPartidaAsync(partidaId, ct);
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => n.PartidaId == partidaId)
            .ToDictionaryAsync(n => n.JogadorId, ct);
        decimal? Nota(int jogadorId) => notas.TryGetValue(jogadorId, out var n) ? n.Nota : null;
        bool Melhor(int jogadorId) => notas.TryGetValue(jogadorId, out var n) && n.MelhorEmCampo;

        PartidaEscalacaoTimeDto Montar(Guid timeId, string timeNome)
        {
            var jogadores = linhas
                .Where(l => l.TimeId == timeId)
                .OrderByDescending(l => l.Titular)
                .ThenBy(l => l.Ordem)
                .Select(l => new PartidaEscalacaoJogadorDto(
                    l.JogadorId, l.JogadorNome, ((int)l.PositionId).ToPositionSigla(), l.Titular, l.Ordem,
                    Nota(l.JogadorId), Melhor(l.JogadorId), l.SlotCode, l.PositionId))
                .ToList();

            // Quem entrou sem estar no banco registrado ainda aparece entre os reservas.
            var conhecidos = jogadores.Select(j => j.JogadorId).ToHashSet();
            var ordem = jogadores.Count == 0 ? 0 : jogadores.Max(j => j.Ordem);
            foreach (var sub in eventos.Where(e => e.Tipo == TipoEvento.Substituicao && e.TimeId == timeId))
            {
                if (conhecidos.Add(sub.JogadorId))
                    jogadores.Add(new PartidaEscalacaoJogadorDto(sub.JogadorId, sub.JogadorNome, "", false, ++ordem,
                        Nota(sub.JogadorId), Melhor(sub.JogadorId)));
            }

            return new PartidaEscalacaoTimeDto(timeId, timeNome, !linhas.Any(l => l.TimeId == timeId), jogadores);
        }

        return new PartidaEscalacoesDto(
            partidaId,
            Montar(partida.TimeCasaId, partida.TimeCasa.TeamName),
            Montar(partida.TimeForaId, partida.TimeFora.TeamName),
            eventos);
    }

    private sealed record GolFlat(
        int JogadorId, string JogadorNome, int? AssistenteId, string? AssistenteNome,
        Guid LigaId, string LigaNome, TipoCompetition LigaTipo);

    private sealed record ParticipacaoFlat(int JogadorId, Guid TimeId, Guid PartidaId, Guid LigaId);

    /// <summary>
    /// Participações em partidas: titulares retratados no encerramento + quem entrou
    /// por substituição. Distintas por (jogador, time, partida) — cada uma vale 1 jogo.
    /// </summary>
    private async Task<List<ParticipacaoFlat>> GetParticipacoesAsync(Guid[]? ligaIds, Guid? timeId, CancellationToken ct)
    {
        IQueryable<LigaEscalacaoPartida> titulares = _db.LigaEscalacoes.AsNoTracking().Where(t => t.Titular);
        IQueryable<LigaEventoPartida> substitutos = _db.LigaEventos.AsNoTracking()
            .Where(e => e.Tipo == TipoEvento.Substituicao);

        if (ligaIds is not null)
        {
            titulares = titulares.Where(t => ligaIds.Contains(t.Partida.Rodada.LigaId));
            substitutos = substitutos.Where(e => ligaIds.Contains(e.Partida.Rodada.LigaId));
        }
        else if (timeId is null)
        {
            // Visão geral (todas as competições): a liga de base fica fora (só vitrine do draft).
            titulares = titulares.SemBase();
            substitutos = substitutos.SemBase();
        }
        if (timeId is not null)
        {
            titulares = titulares.Where(t => t.TimeId == timeId);
            substitutos = substitutos.Where(e => e.TimeId == timeId);
        }

        var lista = await titulares
            .Select(t => new ParticipacaoFlat(t.JogadorId, t.TimeId, t.PartidaId, t.Partida.Rodada.LigaId))
            .ToListAsync(ct);
        lista.AddRange(await substitutos
            .Select(e => new ParticipacaoFlat(e.JogadorId, e.TimeId, e.PartidaId, e.Partida.Rodada.LigaId))
            .ToListAsync(ct));
        return lista.Distinct().ToList();
    }

    private sealed record JogosAnotadosFlat(int JogadorId, Guid LigaId, Guid TimeId, int Jogos);

    /// <summary>
    /// Jogos anotados à mão (competições anteriores ao contador). Quem usa descarta os das competições que têm
    /// contador, onde o número sai das escalações.
    /// </summary>
    private async Task<List<JogosAnotadosFlat>> GetJogosAnotadosAsync(Guid[]? ligaIds, CancellationToken ct)
    {
        var query = _db.JogosAnotados.AsNoTracking();
        if (ligaIds is not null)
            query = query.Where(j => ligaIds.Contains(j.LigaId));
        return await query.Select(j => new JogosAnotadosFlat(j.JogadorId, j.LigaId, j.TimeId, j.Jogos)).ToListAsync(ct);
    }

    private sealed record JogosFlat(int JogadorId, Guid TimeId, Guid LigaId, int Jogos);

    /// <summary>Competições que já tinham o contador de jogos (alguma escalação registrada).</summary>
    private async Task<HashSet<Guid>> GetLigasComContagemAsync(CancellationToken ct) =>
        (await _db.Ligas.AsNoTracking()
            .Where(l => _db.LigaEscalacoes.Any(e => e.Partida.Rodada.LigaId == l.LigaId))
            .Select(l => l.LigaId)
            .ToListAsync(ct))
        .ToHashSet();

    /// <summary>
    /// Jogos por (jogador, time, competição): pelas escalações onde há contador e pelos anotados à mão onde não há.
    /// </summary>
    private async Task<List<JogosFlat>> GetJogosAsync(Guid[]? ligaIds, Guid? timeId, HashSet<Guid> comContagem, CancellationToken ct)
    {
        var lista = (await GetParticipacoesAsync(ligaIds, timeId, ct))
            .GroupBy(p => (p.JogadorId, p.TimeId, p.LigaId))
            .Select(g => new JogosFlat(g.Key.JogadorId, g.Key.TimeId, g.Key.LigaId, g.Select(p => p.PartidaId).Distinct().Count()))
            .ToList();

        lista.AddRange((await GetJogosAnotadosAsync(ligaIds, ct))
            .Where(a => !comContagem.Contains(a.LigaId) && (timeId is null || a.TimeId == timeId))
            .Select(a => new JogosFlat(a.JogadorId, a.TimeId, a.LigaId, a.Jogos)));
        return lista;
    }

    public async Task<IReadOnlyList<HistoricoArtilheiroDto>> GetHistoricoArtilheirosAsync(int? temporada, CancellationToken ct)
    {
        // Projeta apenas os campos necessários dos gols (evita carregar entidades inteiras).
        var gols = await _db.LigaEventos
            .AsNoTracking()
            .SemBase()
            .Where(e => e.Tipo == TipoEvento.Gol
                        && (temporada == null || e.Partida.Rodada.Liga.Temporada == temporada))
            .Select(e => new GolFlat(
                e.JogadorId,
                e.Jogador.Name,
                e.AssistenteId,
                e.Assistente == null ? null : e.Assistente.Name,
                e.Partida.Rodada.LigaId,
                e.Partida.Rodada.Liga.Nome,
                e.Partida.Rodada.Liga.Tipo))
            .ToListAsync(ct);

        var nomesPorJogador = new Dictionary<int, string>();
        foreach (var g in gols)
        {
            nomesPorJogador[g.JogadorId] = g.JogadorNome;
            if (g.AssistenteId.HasValue && g.AssistenteNome is not null)
                nomesPorJogador[g.AssistenteId.Value] = g.AssistenteNome;
        }

        var ligaInfoPorId = gols
            .Select(g => (g.LigaId, g.LigaNome, g.LigaTipo))
            .Distinct()
            .ToDictionary(x => x.LigaId, x => (x.LigaNome, x.LigaTipo));

        var golsPorJogadorLiga = gols
            .GroupBy(g => (g.JogadorId, g.LigaId))
            .ToDictionary(g => g.Key, g => g.Count());

        var assistPorJogadorLiga = gols
            .Where(g => g.AssistenteId.HasValue)
            .GroupBy(g => (JogadorId: g.AssistenteId!.Value, g.LigaId))
            .ToDictionary(g => g.Key, g => g.Count());

        // Jogos: pelo contador onde ele existe, anotados à mão onde não; sem os dois fica null.
        var ligasComContagem = await GetLigasComContagemAsync(ct);
        var jogosPorJogadorLiga = (await GetJogosAsync(await LigasDaTemporadaAsync(temporada, ct), null, ligasComContagem, ct))
            .GroupBy(j => (j.JogadorId, j.LigaId))
            .ToDictionary(g => g.Key, g => g.Sum(j => j.Jogos));

        // União das chaves (jogador, liga) vindas de gols OU assistências, para não
        // perder competições em que o jogador só deu assistência (sem marcar gol).
        // Quem está na lista também mostra as competições em que jogou sem marcar nem dar assistência.
        var naLista = golsPorJogadorLiga.Keys.Concat(assistPorJogadorLiga.Keys).Select(k => k.JogadorId).ToHashSet();
        var chavesJogadorLiga = golsPorJogadorLiga.Keys.Concat(assistPorJogadorLiga.Keys)
            .Concat(jogosPorJogadorLiga.Where(j => j.Value > 0 && naLista.Contains(j.Key.JogadorId)).Select(j => j.Key))
            .Distinct()
            .ToList();

        var semNome = chavesJogadorLiga.Select(k => k.LigaId).Where(id => !ligaInfoPorId.ContainsKey(id)).Distinct().ToList();
        foreach (var l in await _db.Ligas.AsNoTracking().Where(l => semNome.Contains(l.LigaId))
                     .Select(l => new { l.LigaId, l.Nome, l.Tipo }).ToListAsync(ct))
            ligaInfoPorId[l.LigaId] = (l.Nome, l.Tipo);

        var resultado = chavesJogadorLiga
            .GroupBy(k => k.JogadorId)
            .Select(pg =>
            {
                var jogadorId = pg.Key;
                var competicoes = pg
                    .Select(k =>
                    {
                        var (ligaNome, ligaTipo) = ligaInfoPorId[k.LigaId];
                        return new ArtilheiroCompetitionDetalheDto(
                            k.LigaId,
                            ligaNome,
                            ligaTipo,
                            golsPorJogadorLiga.GetValueOrDefault(k, 0),
                            assistPorJogadorLiga.GetValueOrDefault(k, 0),
                            ligasComContagem.Contains(k.LigaId)
                                ? jogosPorJogadorLiga.GetValueOrDefault(k, 0)
                                : jogosPorJogadorLiga.TryGetValue(k, out var anotado) ? anotado : null);
                    })
                    .OrderByDescending(x => x.Gols)
                    .ThenByDescending(x => x.Assistencias)
                    .ThenByDescending(x => x.Jogos)
                    .ToArray();

                return new HistoricoArtilheiroDto(
                    jogadorId,
                    nomesPorJogador.GetValueOrDefault(jogadorId, "?"),
                    competicoes.Sum(c => c.Gols),
                    competicoes.Sum(c => c.Assistencias),
                    competicoes,
                    competicoes.Sum(c => c.Jogos ?? 0),
                    competicoes.Any(c => c.Jogos is null));
            })
            .OrderByDescending(x => x.TotalGols)
            .ThenByDescending(x => x.TotalAssistencias)
            .ToArray();

        return resultado;
    }

    /// <summary>
    /// Competições de uma temporada (sem a liga de base); nulo (todas, também sem a base) quando a temporada não é informada.
    /// </summary>
    private async Task<Guid[]?> LigasDaTemporadaAsync(int? temporada, CancellationToken ct) =>
        temporada is null
            ? null
            : await _db.Ligas.AsNoTracking().SemBase().Where(l => l.Temporada == temporada).Select(l => l.LigaId).ToArrayAsync(ct);

    /// <summary>Temporadas que já têm competição, da mais recente para a mais antiga.</summary>
    public async Task<IReadOnlyList<int>> GetTemporadasAsync(CancellationToken ct) =>
        await _db.Ligas.AsNoTracking()
            .Where(l => l.Temporada != null)
            .Select(l => l.Temporada!.Value)
            .Distinct()
            .OrderByDescending(t => t)
            .ToListAsync(ct);

    private sealed record CleanSheetFlat(int JogadorId, string JogadorNome, Guid TimeId, Guid PartidaId, Guid LigaId);

    /// <summary>
    /// Um clean sheet por goleiro que esteve em campo (titular, entrou ou tem nota) num jogo encerrado em que o time
    /// não sofreu gol; W.O. não conta. Nos jogos antigos, sem escalação, vale o goleiro apontado à mão.
    /// </summary>
    private async Task<List<CleanSheetFlat>> GetCleanSheetsDeGoleirosAsync(Guid[]? ligaIds, CancellationToken ct)
    {
        var partidas = _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Status == PartidaStatus.Encerrada && !p.IsWO && (p.GolsCasa == 0 || p.GolsFora == 0));
        partidas = ligaIds is not null
            ? partidas.Where(p => ligaIds.Contains(p.Rodada.LigaId))
            : partidas.SemBase(); // todas as competições, menos a liga de base

        var semSofrer = (await partidas
                .Select(p => new { p.PartidaId, p.Rodada.LigaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora })
                .ToListAsync(ct))
            .SelectMany(p => new[] { (p.PartidaId, Time: p.TimeCasaId, Sofreu: p.GolsFora, p.LigaId), (p.PartidaId, Time: p.TimeForaId, Sofreu: p.GolsCasa, p.LigaId) })
            .Where(x => x.Sofreu == 0)
            .ToDictionary(x => (x.PartidaId, x.Time), x => x.LigaId);
        if (semSofrer.Count == 0) return new List<CleanSheetFlat>();

        var ids = semSofrer.Keys.Select(k => k.PartidaId).Distinct().ToList();
        var emCampo = (await GetParticipacoesAsync(ligaIds, null, ct))
            .Select(p => (p.PartidaId, p.TimeId, p.JogadorId))
            .Concat((await _db.LigaNotasJogadores.AsNoTracking()
                    .Where(n => ids.Contains(n.PartidaId))
                    .Select(n => new { n.PartidaId, n.TimeId, n.JogadorId })
                    .ToListAsync(ct))
                .Select(n => (n.PartidaId, n.TimeId, n.JogadorId)))
            .Concat((await _db.LigaGoleirosPartida.AsNoTracking()
                    .Where(g => ids.Contains(g.PartidaId))
                    .Select(g => new { g.PartidaId, g.TimeId, g.JogadorId })
                    .ToListAsync(ct))
                .Select(g => (g.PartidaId, g.TimeId, g.JogadorId)))
            .Where(x => semSofrer.ContainsKey((x.PartidaId, x.TimeId)))
            .Distinct()
            .ToList();

        var idsEmCampo = emCampo.Select(x => x.JogadorId).Distinct().ToList();
        var goleiros = await _db.Players.AsNoTracking()
            .Where(p => idsEmCampo.Contains(p.PlayerId) && p.PositionId == (short)PositionType.Goleiro)
            .ToDictionaryAsync(p => p.PlayerId, p => p.Name, ct);

        return emCampo
            .Where(x => goleiros.ContainsKey(x.JogadorId))
            .Select(x => new CleanSheetFlat(x.JogadorId, goleiros[x.JogadorId], x.TimeId, x.PartidaId, semSofrer[(x.PartidaId, x.TimeId)]))
            .ToList();
    }

    public async Task<IReadOnlyList<LigaCleanSheetDto>> GetCleanSheetsAsync(Guid ligaId, CancellationToken ct)
    {
        var ligaIds = new[] { ligaId };
        var cleanSheets = await GetCleanSheetsDeGoleirosAsync(ligaIds, ct);
        if (cleanSheets.Count == 0) return Array.Empty<LigaCleanSheetDto>();

        var partidaIds = cleanSheets.Select(c => c.PartidaId).Distinct().ToList();
        var quando = await _db.LigaPartidas.AsNoTracking()
            .Where(p => partidaIds.Contains(p.PartidaId))
            .ToDictionaryAsync(p => p.PartidaId, p => p.EncerradaEm ?? DateTime.MinValue, ct);
        var timesAtuais = await GetTimesNaCompeticaoAsync(ligaId,
            cleanSheets.Select(c => (c.JogadorId, c.TimeId, quando.GetValueOrDefault(c.PartidaId))).ToList(), ct);

        var comContagem = await GetLigasComContagemAsync(ct);
        var jogos = (await GetJogosAsync(ligaIds, null, comContagem, ct))
            .GroupBy(j => j.JogadorId)
            .ToDictionary(g => g.Key, g => g.Sum(j => j.Jogos));
        int? JogosDe(int jogadorId) =>
            jogos.TryGetValue(jogadorId, out var n) ? n : comContagem.Contains(ligaId) ? 0 : null;

        return cleanSheets
            .GroupBy(c => c.JogadorId)
            .Select(g =>
            {
                var (timeId, timeNome) = ResolveTimeAtual(timesAtuais, g.Key);
                return new LigaCleanSheetDto(g.Key, g.First().JogadorNome, timeId, timeNome,
                    g.Select(c => c.PartidaId).Distinct().Count(), JogosDe(g.Key));
            })
            .OrderByDescending(x => x.CleanSheets)
            .ThenBy(x => x.Jogos ?? int.MaxValue)
            .ThenBy(x => x.JogadorNome, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<HistoricoGoleiroDto>> GetHistoricoGoleirosAsync(int? temporada, CancellationToken ct)
    {
        var daTemporada = await LigasDaTemporadaAsync(temporada, ct);
        var cleanSheets = await GetCleanSheetsDeGoleirosAsync(daTemporada, ct);
        var goleiroIds = cleanSheets.Select(c => c.JogadorId).ToHashSet();

        // Jogos dos mesmos goleiros, inclusive nas competições em que não fizeram clean sheet.
        var ligasComContagem = await GetLigasComContagemAsync(ct);
        var jogos = (await GetJogosAsync(daTemporada, null, ligasComContagem, ct))
            .Where(j => goleiroIds.Contains(j.JogadorId) && j.Jogos > 0)
            .GroupBy(j => (j.JogadorId, j.LigaId))
            .ToDictionary(g => g.Key, g => g.Sum(j => j.Jogos));

        var ligaIds = cleanSheets.Select(c => c.LigaId).Concat(jogos.Keys.Select(k => k.LigaId)).Distinct().ToList();
        var ligas = await _db.Ligas.AsNoTracking()
            .Where(l => ligaIds.Contains(l.LigaId))
            .ToDictionaryAsync(l => l.LigaId, l => (l.Nome, l.Tipo), ct);

        int? JogosNa(int jogadorId, Guid ligaId) =>
            jogos.TryGetValue((jogadorId, ligaId), out var n) ? n : ligasComContagem.Contains(ligaId) ? 0 : null;

        return cleanSheets
            .GroupBy(c => c.JogadorId)
            .Select(g =>
            {
                var porLiga = g.GroupBy(c => c.LigaId).ToDictionary(l => l.Key, l => l.Count());
                var competicoes = porLiga.Keys
                    .Concat(jogos.Keys.Where(k => k.JogadorId == g.Key).Select(k => k.LigaId))
                    .Distinct()
                    .Select(l => new GoleiroCompeticaoDetalheDto(
                        l, ligas[l].Nome, ligas[l].Tipo, porLiga.GetValueOrDefault(l), JogosNa(g.Key, l)))
                    .OrderByDescending(l => l.CleanSheets)
                    .ThenByDescending(l => l.Jogos)
                    .ThenBy(l => l.NomeCompeticao, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                return new HistoricoGoleiroDto(
                    g.Key,
                    g.First().JogadorNome,
                    g.Count(),
                    competicoes,
                    competicoes.Sum(c => c.Jogos ?? 0),
                    competicoes.Any(c => c.Jogos is null));
            })
            .OrderByDescending(g => g.CleanSheets)
            .ThenBy(g => g.JogadorNome, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<HistoricoArtilheiroDto?> GetHistoricoArtilheiroDetalheAsync(int jogadorId, CancellationToken ct)
    {
        var historico = await GetHistoricoArtilheirosAsync(null, ct);
        return historico.FirstOrDefault(h => h.JogadorId == jogadorId);
    }

    private sealed record EventoTimeFlat(
        TipoEvento Tipo, int JogadorId, string JogadorNome,
        int? AssistenteId, string? AssistenteNome);

    public async Task<TimeHistoricoDto?> GetHistoricoTimeAsync(Guid timeId, CancellationToken ct)
    {
        var timeNome = await _db.Teams
            .AsNoTracking()
            .Where(t => t.TeamId == timeId)
            .Select(t => t.TeamName)
            .FirstOrDefaultAsync(ct);

        if (timeNome is null) return null;

        // O TimeId do evento é o time pelo qual o gol foi marcado, então filtrar
        // por ele já exclui o que o jogador fez em outros times.
        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(e => e.TimeId == timeId && e.Tipo == TipoEvento.Gol)
            .Select(e => new EventoTimeFlat(
                e.Tipo,
                e.JogadorId,
                e.Jogador.Name,
                e.AssistenteId,
                e.Assistente!.Name))
            .ToListAsync(ct);

        var golsPorJogador = eventos
            .GroupBy(e => e.JogadorId)
            .ToDictionary(g => g.Key, g => g.Count());

        var assistPorJogador = eventos
            .Where(e => e.AssistenteId.HasValue)
            .GroupBy(e => e.AssistenteId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        // Nomes vêm do próprio evento — assim quem já saiu do time continua aparecendo.
        var nomes = new Dictionary<int, string>();
        foreach (var e in eventos)
        {
            nomes[e.JogadorId] = e.JogadorNome;
            if (e.AssistenteId.HasValue && e.AssistenteNome is not null)
                nomes[e.AssistenteId.Value] = e.AssistenteNome;
        }

        var elencoAtual = await _db.TeamRosters
            .AsNoTracking()
            .Where(r => r.TeamId == timeId)
            .Select(r => r.PlayerId)
            .ToListAsync(ct);

        var elencoSet = elencoAtual.ToHashSet();

        // Jogos por este time; quem jogou sem marcar nem dar assistência também entra na lista.
        var jogosPorJogador = (await GetJogosAsync(null, timeId, await GetLigasComContagemAsync(ct), ct))
            .GroupBy(j => j.JogadorId)
            .ToDictionary(g => g.Key, g => g.Sum(j => j.Jogos));
        var semNome = jogosPorJogador.Where(j => j.Value > 0 && !nomes.ContainsKey(j.Key)).Select(j => j.Key).ToList();
        foreach (var p in await _db.Players.AsNoTracking().Where(p => semNome.Contains(p.PlayerId))
                     .Select(p => new { p.PlayerId, p.Name }).ToListAsync(ct))
            nomes[p.PlayerId] = p.Name;

        var jogadores = nomes.Keys
            .Select(id => new TimeHistoricoJogadorDto(
                id,
                nomes[id],
                elencoSet.Contains(id),
                golsPorJogador.GetValueOrDefault(id, 0),
                assistPorJogador.GetValueOrDefault(id, 0),
                jogosPorJogador.GetValueOrDefault(id, 0)))
            .OrderByDescending(j => j.Gols + j.Assistencias)
            .ThenByDescending(j => j.Gols)
            .ThenBy(j => j.JogadorNome)
            .ToArray();

        return new TimeHistoricoDto(
            timeId,
            timeNome,
            jogadores.Sum(j => j.Gols),
            jogadores.Sum(j => j.Assistencias),
            jogadores);
    }

    private static readonly short[] PosicoesDefensivas =
    {
        (short)PositionType.Goleiro,
        (short)PositionType.Zagueiro,
        (short)PositionType.LateralEsquerdo,
        (short)PositionType.LateralDireito
    };

    /// <summary>
    /// Competições da temporada atual = a última que já teve jogo encerrado. A encerrada dela continua valendo
    /// (a Liga acaba antes da Copa e os números dela seguem na temporada); a da temporada seguinte, criada e
    /// ainda sem jogo, não tira a atual. Sem temporada marcada, ficam as competições não encerradas.
    /// </summary>
    private async Task<List<Liga>> GetLigasDaTemporadaAtualAsync(CancellationToken ct)
    {
        // Liga de base fica fora (só vitrine do draft): não define a temporada nem entra nos destaques.
        var temporada = await _db.LigaPartidas.AsNoTracking().SemBase()
                            .Where(p => p.Status == PartidaStatus.Encerrada && p.Rodada.Liga.Temporada != null)
                            .MaxAsync(p => p.Rodada.Liga.Temporada, ct)
                        ?? await _db.Ligas.AsNoTracking().SemBase().MaxAsync(l => l.Temporada, ct);
        return await _db.Ligas.AsNoTracking().SemBase()
            .Where(l => temporada != null ? l.Temporada == temporada : l.Status != LigaStatus.Encerrada)
            .ToListAsync(ct);
    }

    public async Task<TimeTemporadaDto?> GetTemporadaTimeAsync(Guid timeId, CancellationToken ct)
    {
        var timeNome = await _db.Teams
            .AsNoTracking()
            .Where(t => t.TeamId == timeId)
            .Select(t => t.TeamName)
            .FirstOrDefaultAsync(ct);

        if (timeNome is null) return null;

        // Temporada = todas as competições da temporada atual, inclusive as já encerradas.
        var ligas = (await GetLigasDaTemporadaAtualAsync(ct))
            .OrderBy(l => l.Tipo)
            .ThenByDescending(l => l.CriadoEm)
            .ToList();

        var ligaIds = ligas.Select(l => l.LigaId).ToArray();

        // Traz a classificação inteira das ligas da temporada: a posição na Copa é
        // relativa ao grupo, então precisamos dos adversários para calculá-la.
        var classifs = await _db.LigaClassificacoes
            .AsNoTracking()
            .Where(c => ligaIds.Contains(c.LigaId))
            .Select(c => new ClassifFlat(
                c.LigaId, c.TimeId, c.Posicao, c.Grupo, c.Pontos, c.Jogos,
                c.Vitorias, c.Empates, c.Derrotas, c.GolsPro, c.GolsContra))
            .ToListAsync(ct);

        var knockouts = await _db.LigaKnockoutJogos
            .AsNoTracking()
            .Where(k => ligaIds.Contains(k.LigaId)
                        && (k.TimeCasaId == timeId || k.TimeForaId == timeId))
            .Select(k => new { k.LigaId, k.Fase, k.VencedorId })
            .ToListAsync(ct);

        // Jogos decisivos encerrados: na Copa, o vencedor fica à frente do empatado.
        var jogosDecisivos = await _db.LigaPartidas
            .AsNoTracking()
            .Where(p => ligaIds.Contains(p.Rodada.LigaId) && p.Rodada.Desempate
                        && p.Status == PartidaStatus.Encerrada)
            .Select(p => new
            {
                p.Rodada.LigaId, p.TimeCasaId, p.TimeForaId,
                p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId
            })
            .ToListAsync(ct);

        var decisivosPorLiga = jogosDecisivos
            .GroupBy(j => j.LigaId)
            .ToDictionary(
                g => g.Key,
                g => new JogosDecisivos(g
                    .Select(j => (Vencedor: LigaDesempate.VencedorDoJogoDecisivo(
                        j.TimeCasaId, j.TimeForaId, j.GolsCasa, j.GolsFora, j.TemPenaltis, j.PenaltisVencedorId),
                        j.TimeCasaId, j.TimeForaId))
                    .Where(x => x.Vencedor is not null)
                    .Select(x => (x.Vencedor!.Value, x.Vencedor == x.TimeCasaId ? x.TimeForaId : x.TimeCasaId))));

        var competicoes = new List<TimeTemporadaCompeticaoDto>();
        foreach (var liga in ligas)
        {
            var c = classifs.FirstOrDefault(x => x.LigaId == liga.LigaId && x.TimeId == timeId);
            if (c is null) continue;

            int? posicao = c.Posicao;
            if (liga.Tipo == TipoCompetition.Copa && c.Grupo is not null)
            {
                // Reordena dentro do grupo para não exibir a posição geral da competição.
                // Empatados em Pts/V/SG dividem a mesma posição (jogo decisivo).
                var decisivos = decisivosPorLiga.GetValueOrDefault(liga.LigaId, JogosDecisivos.Nenhum);

                var faseDeLiga = liga.FormatoCopa == FormatoCopa.FaseDeLiga;
                var doGrupo = CopaTabela.Ordenar(
                    classifs.Where(x => x.LigaId == liga.LigaId && x.Grupo == c.Grupo),
                    faseDeLiga, x => x.TimeId, ClassifFlat.Stats, decisivos);

                var posicoesGrupo = CopaTabela.Posicoes(doGrupo, faseDeLiga, x => x.TimeId, ClassifFlat.Stats, decisivos);

                posicao = posicoesGrupo[doGrupo.FindIndex(x => x.TimeId == timeId)];
            }

            competicoes.Add(new TimeTemporadaCompeticaoDto(
                liga.LigaId, liga.Nome, liga.Tipo, liga.Status,
                posicao, c.Grupo, c.Pontos, c.Jogos,
                c.Vitorias, c.Empates, c.Derrotas,
                c.GolsPro, c.GolsContra, c.GolsPro - c.GolsContra,
                FaseAlcancadaLabel(knockouts
                    .Where(k => k.LigaId == liga.LigaId)
                    .Select(k => (k.Fase, k.VencedorId)), timeId),
                liga.Tipo == TipoCompetition.Copa && liga.FormatoCopa == FormatoCopa.FaseDeLiga));
        }

        // Clean sheet é apurado por partida encerrada do time nas competições da temporada.
        var partidas = await _db.LigaPartidas
            .AsNoTracking()
            .Where(p => ligaIds.Contains(p.Rodada.LigaId)
                        && p.Status == PartidaStatus.Encerrada
                        && (p.TimeCasaId == timeId || p.TimeForaId == timeId))
            .Select(p => new { p.PartidaId, p.TimeCasaId, p.GolsCasa, p.GolsFora })
            .ToListAsync(ct);

        var partidasSemSofrer = partidas
            .Where(p => (p.TimeCasaId == timeId ? p.GolsFora : p.GolsCasa) == 0)
            .Select(p => p.PartidaId)
            .ToList();
        var cleanSheets = partidasSemSofrer.Count;

        var eventos = await _db.LigaEventos
            .AsNoTracking()
            .Where(e => e.TimeId == timeId && ligaIds.Contains(e.Partida.Rodada.LigaId))
            .Select(e => new { e.Tipo, e.JogadorId, e.AssistenteId })
            .ToListAsync(ct);

        var elenco = await _db.TeamRosters
            .AsNoTracking()
            .Where(r => r.TeamId == timeId)
            .Select(r => new { r.PlayerId, r.Player.Name, r.Player.PositionId })
            .ToListAsync(ct);

        var participacoes = await GetParticipacoesAsync(ligaIds, timeId, ct);
        var temContagem = await _db.LigaEscalacoes.AnyAsync(t => ligaIds.Contains(t.Partida.Rodada.LigaId), ct)
                          || participacoes.Count > 0;
        var jogosPorJogador = participacoes
            .GroupBy(p => p.JogadorId)
            .ToDictionary(g => g.Key, g => g.Select(p => p.PartidaId).Distinct().Count());

        // Clean sheet por jogador: só nas partidas em que ele jogou (titular ou entrou).
        // Partidas sem escalação registrada (anteriores ao contador) seguem a regra
        // antiga e contam para todos os defensores do elenco.
        var partidasComEscalacao = await _db.LigaEscalacoes
            .AsNoTracking()
            .Where(e => e.TimeId == timeId && partidasSemSofrer.Contains(e.PartidaId))
            .Select(e => e.PartidaId)
            .Distinct()
            .ToListAsync(ct);
        var cleanSheetsSemEscalacao = partidasSemSofrer.Count - partidasComEscalacao.Count;
        var comEscalacaoSet = partidasComEscalacao.ToHashSet();
        var cleanSheetsPorJogador = participacoes
            .Where(p => comEscalacaoSet.Contains(p.PartidaId))
            .GroupBy(p => p.JogadorId)
            .ToDictionary(g => g.Key, g => g.Select(p => p.PartidaId).Distinct().Count());

        var jogadores = elenco
            .Select(p => new TimeTemporadaJogadorDto(
                p.PlayerId,
                p.Name,
                p.PositionId,
                ((int)p.PositionId).ToPositionName(),
                PosicoesDefensivas.Contains(p.PositionId)
                    ? cleanSheetsSemEscalacao + cleanSheetsPorJogador.GetValueOrDefault(p.PlayerId, 0)
                    : null,
                temContagem ? jogosPorJogador.GetValueOrDefault(p.PlayerId, 0) : null,
                eventos.Count(e => e.Tipo == TipoEvento.Gol && e.JogadorId == p.PlayerId),
                eventos.Count(e => e.Tipo == TipoEvento.Gol && e.AssistenteId == p.PlayerId),
                eventos.Count(e => e.Tipo == TipoEvento.CartaoAmarelo && e.JogadorId == p.PlayerId),
                eventos.Count(e => e.Tipo == TipoEvento.CartaoVermelho && e.JogadorId == p.PlayerId)))
            .OrderBy(p => p.PositionId)
            .ThenBy(p => p.JogadorNome, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new TimeTemporadaDto(
            timeId,
            timeNome,
            competicoes,
            jogadores,
            competicoes.Sum(x => x.Vitorias),
            competicoes.Sum(x => x.Empates),
            competicoes.Sum(x => x.Derrotas),
            competicoes.Sum(x => x.GolsPro),
            competicoes.Sum(x => x.GolsContra),
            partidas.Count,
            cleanSheets);
    }

    /// <summary>Traduz a fase mais avançada que o time alcançou no mata-mata.</summary>
    /// <summary>Linha de classificação achatada, usada no cálculo da posição por grupo.</summary>
    private sealed record ClassifFlat(
        Guid LigaId,
        Guid TimeId,
        int Posicao,
        GrupoCopa? Grupo,
        int Pontos,
        int Jogos,
        int Vitorias,
        int Empates,
        int Derrotas,
        int GolsPro,
        int GolsContra)
    {
        public static DesempateStats Stats(ClassifFlat c) =>
            new(c.Pontos, c.Vitorias, c.GolsPro - c.GolsContra, c.GolsPro);
    }

    private static string? FaseAlcancadaLabel(IEnumerable<(FaseKnockout Fase, Guid? VencedorId)> jogos, Guid timeId)
    {
        var maisAvancado = jogos
            .OrderByDescending(j => FasesKnockout.Ordem(j.Fase))
            .Select(j => (Fase: j.Fase, VencedorId: j.VencedorId))
            .FirstOrDefault();

        if (maisAvancado.Fase == FaseKnockout.None) return null;

        var label = FasesKnockout.Nome(maisAvancado.Fase);

        if (maisAvancado.VencedorId is null)
            return $"Disputando: {label}";

        if (maisAvancado.Fase == FaseKnockout.Final)
            return maisAvancado.VencedorId == timeId ? "Campeão" : "Vice-campeão";

        return maisAvancado.VencedorId == timeId
            ? $"Classificado — {label}"
            : $"Eliminado — {label}";
    }

    public async Task<IReadOnlyList<ArtilheiroDoConfrontoDto>> GetArtilheirosDasPartidasAsync(
        IReadOnlyCollection<Guid> partidaIds, CancellationToken ct)
    {
        if (partidaIds.Count == 0) return Array.Empty<ArtilheiroDoConfrontoDto>();

        var gols = await _db.LigaEventos.AsNoTracking()
            .Where(e => partidaIds.Contains(e.PartidaId) && e.Tipo == TipoEvento.Gol)
            .GroupBy(e => new { e.JogadorId, e.Jogador.Name, e.TimeId, e.Time.TeamName })
            .Select(g => new { g.Key.JogadorId, g.Key.Name, g.Key.TimeId, g.Key.TeamName, Gols = g.Count() })
            .ToListAsync(ct);

        return gols
            .OrderByDescending(a => a.Gols)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .Select(a => new ArtilheiroDoConfrontoDto(a.JogadorId, a.Name, a.TimeId, a.TeamName, a.Gols))
            .ToList();
    }

    public async Task<TimePerfilDto> GetPerfilTimeAsync(Guid timeId, CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        return TimePerfil.Calcular(timeId, await CarregarPartidasPerfilAsync(timeId, ct), nomes);
    }

    public async Task<RecordesLigaDto> GetRecordesAsync(CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        var partidas = await CarregarPartidasPerfilAsync(null, ct);

        // Liga de base fica fora dos recordes (só vitrine do draft).
        var gols = await _db.LigaEventos.AsNoTracking().SemBase()
            .Where(e => e.Tipo == TipoEvento.Gol)
            .Select(e => new RecordeGolInput(
                e.PartidaId, e.Partida.Rodada.LigaId, e.Partida.Rodada.Liga.Nome, e.TimeId,
                e.JogadorId, e.Jogador.Name, e.AssistenteId, e.Assistente != null ? e.Assistente.Name : null))
            .ToListAsync(ct);

        // Campanha = tabela final da fase de pontos das ligas já encerradas.
        var campanhas = await _db.LigaClassificacoes.AsNoTracking().SemBase()
            .Where(c => c.Liga.Tipo == TipoCompetition.Liga && c.Liga.Status == LigaStatus.Encerrada && c.Grupo == null)
            .Select(c => new RecordeCampanhaInput(
                c.TimeId, c.Liga.Nome, c.Pontos, c.Jogos, c.Vitorias, c.Empates, c.Derrotas, c.GolsPro, c.GolsContra))
            .ToListAsync(ct);

        var jogos = (await GetJogosAsync(null, null, await GetLigasComContagemAsync(ct), ct))
            .GroupBy(j => j.JogadorId)
            .Select(g => (JogadorId: g.Key, Jogos: g.Sum(j => j.Jogos)))
            .Where(j => j.Jogos > 0)
            .OrderByDescending(j => j.Jogos)
            .Take(RecordesLiga.TopJogadores)
            .ToList();
        var ids = jogos.Select(j => j.JogadorId).ToList();
        var nomesJogadores = await _db.Players.AsNoTracking()
            .Where(p => ids.Contains(p.PlayerId))
            .ToDictionaryAsync(p => p.PlayerId, p => p.Name, ct);

        return RecordesLiga.Calcular(partidas, gols, campanhas, nomes) with
        {
            MaisJogos = jogos
                .Select(j => new RecordeJogadorDto(j.JogadorId, nomesJogadores.GetValueOrDefault(j.JogadorId, "?"), j.Jogos))
                .ToList()
        };
    }

    public async Task<DestaquesDto> GetDestaquesAsync(CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        var daTemporada = (await GetLigasDaTemporadaAtualAsync(ct))
            .OrderBy(l => l.Divisao)
            .ThenByDescending(l => l.CriadoEm)
            .ToList();
        var ativaIds = daTemporada.Select(l => l.LigaId).ToList();

        // Líder de cada liga (na Copa a tabela é por grupo; na Supercopa não há tabela); a já encerrada mostra o campeão.
        var lideres = new List<DestaqueLiderDto>();
        foreach (var liga in daTemporada.Where(l => l.Tipo == TipoCompetition.Liga))
        {
            var tabela = await GetClassificacaoAsync(liga.LigaId, ct);
            var encerrada = liga.Status == LigaStatus.Encerrada;
            var lider = (encerrada && liga.CampeaoTimeId is Guid campeao ? tabela.FirstOrDefault(c => c.TimeId == campeao) : null)
                        ?? tabela.FirstOrDefault();
            if (lider is null || lider.Jogos == 0) continue;
            // Ponta empatada em tudo (Pts, V, SG e GP) não tem líder sozinho: aparecem todos, como na tabela.
            List<LigaClassificacaoItemDto> times = encerrada
                ? [lider]
                : tabela.Where(c => c.Pontos == lider.Pontos && c.Vitorias == lider.Vitorias
                                    && c.SaldoGols == lider.SaldoGols && c.GolsPro == lider.GolsPro).ToList();
            lideres.Add(new DestaqueLiderDto(liga.LigaId, liga.Nome,
                times.Select(c => new DestaqueTimeDto(c.TimeId, c.TimeNome)).ToList(), lider.Pontos, lider.Jogos, encerrada));
        }

        // Melhor fase: maior invencibilidade atual; empatados aparecem todos, mais vitórias primeiro.
        var timesAtivos = await _db.LigaClassificacoes.AsNoTracking()
            .Where(c => ativaIds.Contains(c.LigaId))
            .Select(c => c.TimeId)
            .Distinct()
            .ToListAsync(ct);
        var partidas = await CarregarPartidasPerfilAsync(null, ct);
        DestaqueFaseDto Sequencia(Guid timeId, IReadOnlyList<string> resultados, Func<string, bool> condicao)
        {
            // resultados vem do mais recente para o mais antigo; a capa mostra na ordem em que os jogos aconteceram.
            var jogos = resultados.TakeWhile(condicao).ToList();
            return new DestaqueFaseDto(timeId, nomes.GetValueOrDefault(timeId, "?"), jogos.Count,
                jogos.Count(r => r == "V"), jogos.Count(r => r == "E"), jogos.Count(r => r == "D"),
                Enumerable.Reverse(jogos).ToList());
        }
        var resultadosPorTime = timesAtivos
            .Select(t => (TimeId: t, Resultados: TimePerfil.ResultadosRecentes(t, partidas)))
            .Where(t => t.Resultados.Count > 0)
            .ToList();

        var invictos = resultadosPorTime.Select(t => Sequencia(t.TimeId, t.Resultados, r => r != "D")).Where(f => f.Jogos >= 2).ToList();
        var maisInvicto = invictos.Count == 0 ? 0 : invictos.Max(f => f.Jogos);
        var melhorFase = invictos
            .Where(f => f.Jogos == maisInvicto)
            .OrderByDescending(f => f.Vitorias)
            .ThenBy(f => f.TimeNome, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Pior fase: mais jogos sem vencer agora, todos os empatados (mais derrotas primeiro); nunca quem está na melhor fase.
        var naMelhor = melhorFase.Select(f => f.TimeId).ToHashSet();
        var semVencer = resultadosPorTime
            .Where(t => !naMelhor.Contains(t.TimeId))
            .Select(t => Sequencia(t.TimeId, t.Resultados, r => r != "V"))
            .Where(f => f.Jogos >= 2)
            .ToList();
        var maisSemVencer = semVencer.Count == 0 ? 0 : semVencer.Max(f => f.Jogos);
        var piorFase = semVencer
            .Where(f => f.Jogos == maisSemVencer)
            .OrderByDescending(f => f.Derrotas)
            .ThenBy(f => f.TimeNome, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Artilheiro e garçom da temporada = gols e assistências nas competições da temporada.
        var golsTemporada = await _db.LigaEventos.AsNoTracking()
            .Where(e => e.Tipo == TipoEvento.Gol && ativaIds.Contains(e.Partida.Rodada.LigaId))
            .Select(e => new
            {
                e.JogadorId, e.Jogador.Name, e.TimeId,
                e.AssistenteId, AssistenteNome = e.Assistente != null ? e.Assistente.Name : null
            })
            .ToListAsync(ct);
        var artilheiros = LideresDaContagem(golsTemporada.Select(g => (g.JogadorId, g.Name, g.TimeId)), nomes);
        var garcons = LideresDaContagem(golsTemporada
            .Where(g => g.AssistenteId is not null)
            .Select(g => (g.AssistenteId!.Value, g.AssistenteNome ?? "?", g.TimeId)), nomes);

        // Melhor nota: média de quem jogou ao menos metade dos jogos de quem mais jogou (evita a nota de um
        // jogo só); aparece já desde a 1ª rodada, e na 2ª só quem jogou as duas. Só jogos encerrados.
        // A partir de 3 jogos a pior nota fica de fora (MediaDeNotas).
        var notasTemporada = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => ativaIds.Contains(n.Partida.Rodada.LigaId) && n.Partida.Status == PartidaStatus.Encerrada)
            .Select(n => new { n.JogadorId, n.Jogador.Name, n.TimeId, n.Nota, Quando = n.Partida.EncerradaEm ?? n.Partida.IniciadaEm })
            .ToListAsync(ct);
        var medias = notasTemporada
            .GroupBy(n => n.JogadorId)
            .Select(g => new DestaqueNotaDto(g.Key, g.First().Name,
                nomes.GetValueOrDefault(g.OrderByDescending(n => n.Quando).First().TimeId, "?"),
                MediaDeNotas.SemAPior(g.Select(n => n.Nota)), g.Count()))
            .ToList();
        var maisJogos = medias.Count == 0 ? 0 : medias.Max(m => m.Jogos);
        var minimoJogos = maisJogos <= 2 ? maisJogos : (int)Math.Ceiling(maisJogos / 2.0);
        var melhorNota = medias
            .Where(m => m.Jogos >= minimoJogos)
            .OrderByDescending(m => m.Media)
            .ThenByDescending(m => m.Jogos)
            .ThenBy(m => m.Nome, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.JogadorId)
            .FirstOrDefault();

        // Paredão: goleiro com mais clean sheets nas competições da temporada.
        var paredoes = LideresDaContagem((await GetCleanSheetsDeGoleirosAsync(ativaIds.ToArray(), ct))
            .Select(c => (c.JogadorId, c.JogadorNome, c.TimeId)), nomes);

        return new DestaquesDto(lideres, melhorFase, piorFase, artilheiros, garcons, melhorNota, paredoes);
    }

    /// <summary>Quem tem a maior contagem (todos os empatados), cada um com o time pelo qual mais contou.</summary>
    private static List<DestaqueJogadorDto> LideresDaContagem(
        IEnumerable<(int JogadorId, string Nome, Guid TimeId)> lances, IReadOnlyDictionary<Guid, string> nomes)
    {
        var porJogador = lances
            .GroupBy(l => l.JogadorId)
            .Select(g => new DestaqueJogadorDto(g.Key, g.First().Nome,
                nomes.GetValueOrDefault(g.GroupBy(x => x.TimeId).OrderByDescending(x => x.Count()).First().Key, "?"),
                g.Count()))
            .ToList();
        var maximo = porJogador.Count == 0 ? 0 : porJogador.Max(j => j.Total);
        return porJogador
            .Where(j => j.Total == maximo && maximo > 0)
            .OrderBy(j => j.Nome, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<PlantaoNoticiaDto>> GetPlantaoAsync(CancellationToken ct)
    {
        var nomes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        // Liga de base fica fora do Plantão (só vitrine do draft).
        var partidas = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada && p.EncerradaEm != null)
            .Select(p => new
            {
                p.PartidaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora,
                p.IsWO, p.TemPenaltis, p.PenaltisVencedorId, EncerradaEm = p.EncerradaEm!.Value,
                p.Rodada.Numero, p.Rodada.Desempate, p.Rodada.DataHora, p.Rodada.LigaId,
                LigaNome = p.Rodada.Liga.Nome, LigaTipo = p.Rodada.Liga.Tipo
            })
            .ToListAsync(ct);

        var supercopasComSemifinal = await SupercopasComSemifinalAsync(ct);
        var fases = (await _db.LigaKnockoutJogos.AsNoTracking()
                .Where(k => k.PartidaId != null)
                .Select(k => new { PartidaId = k.PartidaId!.Value, k.Fase })
                .ToListAsync(ct))
            .ToDictionary(k => k.PartidaId, k => k.Fase);

        var inputs = partidas
            .Select(p =>
            {
                var etapa = EtapaLabel(p.LigaTipo, p.Numero, p.Desempate, fases.TryGetValue(p.PartidaId, out var f) ? f : null,
                    supercopasComSemifinal.Contains(p.LigaId) && p.Numero == 1);
                return new PlantaoPartidaInput(p.PartidaId, p.LigaId, p.LigaNome, etapa, etapa == "Final",
                    p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.IsWO, p.TemPenaltis, p.PenaltisVencedorId, p.EncerradaEm);
            })
            .ToList();

        var gols = await _db.LigaEventos.AsNoTracking().SemBase()
            .Where(e => e.Tipo == TipoEvento.Gol || e.Tipo == TipoEvento.GolContra)
            .Select(e => new PlantaoGolInput(e.PartidaId, e.TimeId, e.JogadorId, e.Jogador.Name, e.Minuto, e.Tipo == TipoEvento.GolContra))
            .ToListAsync(ct);

        // Mesmo critério de campeão da página de Edições.
        var edicoes = (await ListEdicoesAsync(ct)).Where(e => e.Divisao != Divisao.Base).ToList();
        var campeaoPorLiga = edicoes.ToDictionary(e => e.LigaId, e => e.CampeaoTimeId);

        // Liga decidida na tabela (sem final): o título sai no último jogo dela.
        var ligasComFinal = inputs.Where(i => i.Final).Select(i => i.LigaId).ToHashSet();
        var titulosNaTabela = edicoes
            .Where(e => e.CampeaoTimeId is not null && !ligasComFinal.Contains(e.LigaId))
            .Select(e => new
            {
                Edicao = e,
                Ultimo = inputs.Where(i => i.LigaId == e.LigaId).Select(i => (DateTime?)i.EncerradaEm).Max()
            })
            .Where(x => x.Ultimo is not null)
            .Select(x => new PlantaoTituloInput(x.Edicao.LigaId, x.Edicao.Nome, x.Edicao.CampeaoTimeId!.Value, x.Ultimo!.Value))
            .ToList();

        var transferencias = await _db.TransferHistories.AsNoTracking()
            .Where(t => t.Type == TransferType.MarketAuction || t.Type == TransferType.TeamSale || t.Type == TransferType.TeamTrade
                        || t.Type == TransferType.Loan || t.Type == TransferType.LoanPurchase)
            .Where(t => t.Player.InativoEm == null)
            .Select(t => new PlantaoTransferenciaInput(t.PerformedAtUtc, t.Type, t.PlayerId, t.Player.Name, t.FromTeamId, t.ToTeamId, t.Amount))
            .ToListAsync(ct);

        return PlantaoCbfv.Gerar(inputs, gols, transferencias, titulosNaTabela, campeaoPorLiga, nomes);
    }

    /// <summary>
    /// Partidas no formato do perfil (com competição e etapa já rotuladas). Com <paramref name="timeId"/>,
    /// só as daquele time; sem, todas.
    /// </summary>
    private async Task<List<TimePerfilPartidaInput>> CarregarPartidasPerfilAsync(Guid? timeId, CancellationToken ct)
    {
        var query = _db.LigaPartidas.AsNoTracking();
        if (timeId is Guid id)
            query = query.Where(p => p.TimeCasaId == id || p.TimeForaId == id);
        else
            query = query.SemBase(); // visão geral (recordes, destaques): liga de base fica fora

        var partidas = await query
            .Select(p => new
            {
                p.PartidaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.Status,
                p.IsWO, p.TemPenaltis, p.PenaltisVencedorId, p.EncerradaEm,
                p.Rodada.Numero, p.Rodada.Desempate, p.Rodada.DataHora,
                p.Rodada.LigaId, LigaNome = p.Rodada.Liga.Nome, LigaTipo = p.Rodada.Liga.Tipo,
                LigaStatus = p.Rodada.Liga.Status, LigaCriadaEm = p.Rodada.Liga.CriadoEm
            })
            .ToListAsync(ct);

        var partidaIds = partidas.Select(p => p.PartidaId).ToHashSet();
        var supercopasComSemifinal = await SupercopasComSemifinalAsync(ct);
        var fases = (await _db.LigaKnockoutJogos.AsNoTracking()
                .Where(k => k.PartidaId != null)
                .Select(k => new { PartidaId = k.PartidaId!.Value, k.Fase })
                .ToListAsync(ct))
            .Where(k => partidaIds.Contains(k.PartidaId))
            .ToDictionary(k => k.PartidaId, k => k.Fase);

        // Agenda: competição criada antes vem primeiro; dentro dela, a ordem das rodadas.
        var ordemLiga = partidas
            .Select(p => (p.LigaId, p.LigaCriadaEm))
            .Distinct()
            .OrderBy(l => l.LigaCriadaEm)
            .Select((l, i) => (l.LigaId, Indice: i))
            .ToDictionary(l => l.LigaId, l => l.Indice);

        return partidas
            // Jogo pendente de competição já encerrada não vai acontecer.
            .Where(p => p.Status == PartidaStatus.Encerrada || p.LigaStatus != LigaStatus.Encerrada)
            .Select(p => new TimePerfilPartidaInput(
                p.PartidaId,
                p.LigaNome,
                EtapaLabel(p.LigaTipo, p.Numero, p.Desempate, fases.TryGetValue(p.PartidaId, out var fase) ? fase : null,
                    supercopasComSemifinal.Contains(p.LigaId) && p.Numero == 1),
                p.TimeCasaId,
                p.TimeForaId,
                p.GolsCasa,
                p.GolsFora,
                p.Status,
                p.IsWO,
                p.TemPenaltis,
                p.PenaltisVencedorId,
                p.EncerradaEm,
                ordemLiga[p.LigaId] * 10_000L + p.Numero,
                p.DataHora))
            .ToList();
    }

    /// <param name="semifinalDaSupercopa">Rodada 1 de uma Supercopa com semifinal.</param>
    private static string EtapaLabel(TipoCompetition tipo, int rodada, bool desempate, FaseKnockout? fase, bool semifinalDaSupercopa = false) => fase switch
    {
        FaseKnockout.PlayIn_A or FaseKnockout.PlayIn_B or FaseKnockout.PlayIn_C => "Play-In",
        FaseKnockout.PO1 or FaseKnockout.PO2 or FaseKnockout.PO3 or FaseKnockout.PO4 => "Playoff",
        FaseKnockout.QF1 or FaseKnockout.QF2 or FaseKnockout.QF3 or FaseKnockout.QF4 => "Quartas de final",
        FaseKnockout.Semi1 or FaseKnockout.Semi2 => "Semifinal",
        FaseKnockout.Final => "Final",
        _ when tipo == TipoCompetition.Supercopa => semifinalDaSupercopa ? "Semifinal" : "Final",
        _ when desempate => "Jogo decisivo",
        _ => $"Rodada {rodada}"
    };

    public Task<DisciplinaDto?> GetDisciplinaAsync(Guid ligaId, CancellationToken ct) =>
        DisciplinaDaCompeticao.CalcularAsync(_db, ligaId, ct);

    public async Task<ExtratoTimeDto?> GetExtratoTimeAsync(Guid timeId, CancellationToken ct)
    {
        var saldo = await _db.Teams.AsNoTracking()
            .Where(t => t.TeamId == timeId)
            .Select(t => (decimal?)t.Budget)
            .FirstOrDefaultAsync(ct);
        if (saldo is not decimal caixa) return null;

        var lancamentos = await _db.BudgetLedgers.AsNoTracking()
            .Where(l => l.TeamId == timeId)
            .OrderByDescending(l => l.DataUtc)
            .ThenByDescending(l => l.Tipo) // no mesmo instante, a saída aparece antes da entrada
            .Select(l => new { l.DataUtc, l.Origem, l.Descricao, Valor = l.Tipo == "CREDIT" ? l.Valor : -l.Valor })
            .ToListAsync(ct);

        // Saldo depois de cada lançamento, voltando a partir do caixa de hoje.
        var itens = new List<ExtratoLancamentoDto>(lancamentos.Count);
        var depois = caixa;
        foreach (var l in lancamentos)
        {
            // timestamptz chega em hora local (Npgsql em modo legado): normaliza para UTC.
            var dataUtc = l.DataUtc.Kind == DateTimeKind.Local ? l.DataUtc.ToUniversalTime() : l.DataUtc;
            itens.Add(new ExtratoLancamentoDto(dataUtc, l.Origem, l.Descricao, l.Valor, depois));
            depois -= l.Valor;
        }

        return new ExtratoTimeDto(
            caixa,
            lancamentos.Where(l => l.Valor > 0).Sum(l => l.Valor),
            -lancamentos.Where(l => l.Valor < 0).Sum(l => l.Valor),
            depois,
            itens);
    }

    public async Task<TimeTransferenciasDto> GetTransferenciasTimeAsync(Guid timeId, CancellationToken ct)
    {
        var historico = await _db.TransferHistories.AsNoTracking()
            .Where(t => t.FromTeamId == timeId || t.ToTeamId == timeId)
            .OrderByDescending(t => t.PerformedAtUtc)
            .Select(t => new
            {
                t.PerformedAtUtc, t.Type, t.PlayerId, JogadorNome = t.Player.Name, Inativo = t.Player.InativoEm != null,
                t.FromTeamId, FromNome = t.FromTeam != null ? t.FromTeam.TeamName : null,
                ToNome = t.ToTeam != null ? t.ToTeam.TeamName : null,
                t.Amount
            })
            .ToListAsync(ct);

        var movimentacoes = historico
            .Select(t =>
            {
                var entrada = t.FromTeamId != timeId;
                return new TimeTransferenciaDto(
                    t.PerformedAtUtc, t.Type, t.PlayerId, t.JogadorNome, entrada,
                    entrada ? t.FromNome : t.ToNome, t.Amount);
            })
            .ToList();

        // Na troca o valor é a avaliação dos jogadores, não dinheiro: fica fora do gasto e do recebido.
        // No empréstimo quem paga a taxa pode ser qualquer um dos dois lados, então ela também fica de fora.
        var gasto = movimentacoes
            .Where(m => m.Entrada && m.Tipo is TransferType.MarketAuction or TransferType.TeamSale or TransferType.LoanPurchase)
            .Sum(m => m.Valor ?? 0m);
        var recebido = movimentacoes
            .Where(m => !m.Entrada && m.Tipo is TransferType.TeamSale or TransferType.QuickSell or TransferType.ExpansionDraft or TransferType.LoanPurchase)
            .Sum(m => m.Valor ?? 0m);

        // Jogador inativado some da lista, mas o dinheiro dele continua nos totais do clube.
        var visiveis = movimentacoes.Where((_, i) => !historico[i].Inativo).ToList();
        return new TimeTransferenciasDto(
            visiveis.Count(m => m.Entrada),
            visiveis.Count(m => !m.Entrada),
            gasto,
            recebido,
            visiveis);
    }

    public async Task<JogadorCarreiraDto?> GetCarreiraJogadorAsync(int jogadorId, CancellationToken ct)
    {
        var jogador = await _db.Players.AsNoTracking()
            .Where(p => p.PlayerId == jogadorId && p.InativoEm == null)
            .Select(p => new
            {
                p.PlayerId, p.Name, p.PositionId, PositionName = p.Position.Name, p.Overall, p.Age,
                Time = p.TeamRosters.Select(r => new { r.TeamId, r.Team.TeamName }).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (jogador is null) return null;

        var nomesTimes = await _db.Teams.AsNoTracking()
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        // Jogos da liga de base ficam fora da carreira (só vitrine do draft; terão página própria).
        var eventos = await _db.LigaEventos.AsNoTracking().SemBase()
            .Where(e => (e.JogadorId == jogadorId || e.AssistenteId == jogadorId)
                        && (e.Tipo == TipoEvento.Gol || e.Tipo == TipoEvento.CartaoAmarelo || e.Tipo == TipoEvento.CartaoVermelho))
            .Select(e => new CarreiraEventoInput(e.Tipo, e.JogadorId, e.AssistenteId, e.TimeId, e.PartidaId, e.Partida.Rodada.LigaId))
            .ToListAsync(ct);

        // Mesmo critério do contador de jogos: titular no encerramento ou entrou por substituição.
        // Clean sheet só conta com o jogo encerrado e sem W.O., como no Paredão da temporada.
        var titular = await _db.LigaEscalacoes.AsNoTracking().SemBase()
            .Where(t => t.JogadorId == jogadorId && t.Titular)
            .Select(t => new
            {
                t.TimeId, t.PartidaId, t.Partida.Rodada.LigaId,
                GolsSofridos = t.TimeId == t.Partida.TimeCasaId ? t.Partida.GolsFora : t.Partida.GolsCasa,
                Valida = t.Partida.Status == PartidaStatus.Encerrada && !t.Partida.IsWO
            })
            .ToListAsync(ct);
        var entrou = await _db.LigaEventos.AsNoTracking().SemBase()
            .Where(e => e.JogadorId == jogadorId && e.Tipo == TipoEvento.Substituicao)
            .Select(e => new
            {
                e.TimeId, e.PartidaId, e.Partida.Rodada.LigaId,
                GolsSofridos = e.TimeId == e.Partida.TimeCasaId ? e.Partida.GolsFora : e.Partida.GolsCasa,
                Valida = e.Partida.Status == PartidaStatus.Encerrada && !e.Partida.IsWO
            })
            .ToListAsync(ct);
        var participacoes = titular.Concat(entrou)
            .Select(p => new CarreiraParticipacaoInput(p.TimeId, p.PartidaId, p.LigaId, p.Valida && p.GolsSofridos == 0))
            .ToList();

        var picks = await _db.DraftPicks.AsNoTracking()
            .Where(p => p.PlayerId == jogadorId)
            .Select(p => new
            {
                p.PickedAtUtc, DraftCriadoEm = p.Draft.CreatedAtUtc, DraftNome = p.Draft.Name, p.Draft.Tipo, p.RoundNumber, p.PickInRound,
                p.TeamId, p.FromTeamId, p.Compensacao, p.Automatica
            })
            .ToListAsync(ct);

        var todasTransferencias = await _db.TransferHistories.AsNoTracking()
            .Where(t => t.PlayerId == jogadorId)
            .Select(t => new { t.PerformedAtUtc, t.Type, t.FromTeamId, t.ToTeamId, t.Amount, t.OldOverall, t.NewOverall })
            .ToListAsync(ct);

        // Em que time ele estava em cada período. A escolha do draft de expansão já é uma transferência.
        var vinculos = CarreiraJogador.Vinculos(
            todasTransferencias.Select(t => new CarreiraMovimentoInput(t.PerformedAtUtc, t.FromTeamId, t.ToTeamId))
                .Concat(picks.Where(p => p.Tipo != DraftTipo.Expansao)
                    .Select(p => new CarreiraMovimentoInput(p.PickedAtUtc ?? p.DraftCriadoEm, p.FromTeamId, p.TeamId))),
            jogador.Time?.TeamId);
        var timesDoJogador = vinculos.Select(v => v.TimeId).Distinct().ToList();

        // Período e participantes de cada competição, pelos jogos encerrados dos times por onde ele passou.
        var jogosDosTimes = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada && p.EncerradaEm != null
                        && (timesDoJogador.Contains(p.TimeCasaId) || timesDoJogador.Contains(p.TimeForaId)))
            .Select(p => new { p.Rodada.LigaId, p.TimeCasaId, p.TimeForaId, EncerradaEm = p.EncerradaEm!.Value })
            .ToListAsync(ct);
        var periodoLiga = jogosDosTimes.GroupBy(p => p.LigaId).ToDictionary(g => g.Key, g => (
            Inicio: g.Min(p => p.EncerradaEm),
            Fim: g.Max(p => p.EncerradaEm),
            Participantes: (IReadOnlyCollection<Guid>)g.SelectMany(p => new[] { p.TimeCasaId, p.TimeForaId }).ToHashSet()));

        // Jogos anotados à mão nas competições sem contador.
        var jogosAnotados = (await _db.JogosAnotados.AsNoTracking()
                .Where(j => j.JogadorId == jogadorId)
                .Select(j => new { j.LigaId, j.TimeId, j.Jogos })
                .ToListAsync(ct))
            .ToDictionary(j => (j.LigaId, j.TimeId), j => j.Jogos);

        var ligaIds = eventos.Select(e => e.LigaId).Concat(participacoes.Select(p => p.LigaId))
            .Concat(periodoLiga.Keys).Concat(jogosAnotados.Keys.Select(k => k.LigaId)).Distinct().ToList();
        var ligasComContagem = (await _db.LigaEscalacoes.AsNoTracking()
                .Where(t => ligaIds.Contains(t.Partida.Rodada.LigaId))
                .Select(t => t.Partida.Rodada.LigaId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        // Campeão pelo mesmo critério da página de Edições (inclui as antigas sem campeão gravado).
        var campeoes = (await ListEdicoesAsync(ct)).ToDictionary(e => e.LigaId, e => e.CampeaoTimeId);

        var ligas = (await _db.Ligas.AsNoTracking()
                .Where(l => ligaIds.Contains(l.LigaId))
                .Select(l => new { l.LigaId, l.Nome, l.Tipo, l.Temporada, l.CriadoEm })
                .ToListAsync(ct))
            .ToDictionary(l => l.LigaId, l => new CarreiraLigaInput(
                l.LigaId, l.Nome, l.Tipo, l.Temporada, l.CriadoEm,
                campeoes.GetValueOrDefault(l.LigaId),
                ligasComContagem.Contains(l.LigaId),
                periodoLiga.TryGetValue(l.LigaId, out var per) ? per.Inicio : null,
                per.Participantes is null ? null : per.Fim,
                per.Participantes));

        var estatisticas = CarreiraJogador.Calcular(
            jogadorId, PosicoesDefensivas.Contains(jogador.PositionId), ligas, eventos, participacoes, nomesTimes, vinculos,
            jogosAnotados);

        // A escolha do draft de expansão também vira transferência: aparece só como escolha.
        var transferencias = todasTransferencias.Where(t => t.Type != TransferType.ExpansionDraft).ToList();

        string? Nome(Guid? id) => id is Guid g && nomesTimes.TryGetValue(g, out var n) ? n : null;

        var trajetoria = picks
            .Select(p => new JogadorMovimentoDto(
                p.PickedAtUtc ?? p.DraftCriadoEm,
                p.Tipo == DraftTipo.Expansao ? "Draft de expansão" : "Draft",
                Nome(p.FromTeamId),
                Nome(p.TeamId),
                p.Compensacao,
                $"{p.DraftNome} · rodada {p.RoundNumber}, escolha {p.PickInRound}{(p.Automatica ? " · 🤖 automática" : "")}"))
            .Concat(transferencias.Select(t => new JogadorMovimentoDto(
                t.PerformedAtUtc,
                t.Type.ToDisplayName(),
                Nome(t.FromTeamId),
                Nome(t.ToTeamId),
                t.Amount,
                t.OldOverall is int antes && t.NewOverall is int depois && antes != depois
                    ? $"overall {antes} → {depois}"
                    : null)))
            .OrderByDescending(m => m.Data)
            .ToList();

        return new JogadorCarreiraDto(
            jogador.PlayerId,
            jogador.Name,
            jogador.PositionId,
            jogador.PositionName,
            jogador.Overall,
            jogador.Age,
            jogador.Time?.TeamId,
            jogador.Time?.TeamName,
            estatisticas,
            trajetoria);
    }

    private static LigaDto ToDto(Liga l) =>
        new(l.LigaId, l.Nome, l.TotalRodadas, l.DataInicio, l.DataFim, l.Status, l.Tipo, l.CriadoEm, l.AtualizadoEm,
            l.CampeaoTimeId, l.Campeao?.TeamName, l.Temporada, l.Divisao, l.VagasDiretas, l.VagasPlayoff,
            l.ConfrontoFinalTimeAId, l.ConfrontoFinalTimeBId, l.FormatoCopa);

    private static LigaKnockoutJogoDto ToKnockoutJogoDto(LigaKnockoutJogo j) =>
        new(j.KnockoutJogoId, j.Fase, FasesKnockout.Rotulo(j.Fase, j.Liga?.FormatoCopa == FormatoCopa.FaseDeLiga),
            j.TimeCasaId, j.TimeCasa?.TeamName,
            j.TimeForaId, j.TimeFora?.TeamName,
            j.VencedorId, j.Vencedor?.TeamName,
            j.PartidaId,
            // Partida agendada ainda não tem placar: o 0 x 0 dela não é resultado.
            j.Partida is { Status: not PartidaStatus.Agendada } ? j.Partida.GolsCasa : null,
            j.Partida is { Status: not PartidaStatus.Agendada } ? j.Partida.GolsFora : null,
            j.Partida is null ? null : (PartidaStatus?)j.Partida.Status,
            j.Partida?.TemPenaltis ?? false,
            j.Partida?.YoutubeVideoId);
}
