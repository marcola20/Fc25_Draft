using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Virada de temporada: playoff de acesso (Série A x Série B) e criação das ligas seguintes
/// com promovidos e rebaixados já no lugar.
/// </summary>
public class LigaTemporadaService : ILigaTemporadaService
{
    /// <summary>Rodada sentinela do playoff de acesso: fica na Série A, fora da classificação.</summary>
    private const int NumeroPlayoffAcesso = -2;

    private readonly DraftDbContext _db;
    private readonly ILigaAdminService _ligas;

    public LigaTemporadaService(DraftDbContext db, ILigaAdminService ligas)
    {
        _db = db;
        _ligas = ligas;
    }

    public async Task<IReadOnlyList<int>> ListTemporadasAsync(CancellationToken ct) =>
        await _db.Ligas.AsNoTracking().SemBase()
            .Where(l => l.Temporada != null && l.Tipo == TipoCompetition.Liga)
            .Select(l => l.Temporada!.Value)
            .Distinct()
            .OrderByDescending(t => t)
            .ToListAsync(ct);

    public Task<DateTime?> GetAberturaAsync(int temporada, CancellationToken ct) =>
        CalendarioDaTemporada.AberturaAsync(_db, temporada, ct);

    public async Task<int> DefinirAberturaAsync(int temporada, DateTime abertura, bool reaplicarNasRodadas, CancellationToken ct)
    {
        var registro = await _db.AberturasTemporada.FirstOrDefaultAsync(a => a.Temporada == temporada, ct);
        if (registro is null)
        {
            registro = new AberturaTemporada { Temporada = temporada };
            _db.AberturasTemporada.Add(registro);
        }

        registro.Abertura = abertura.Date;
        registro.AtualizadoEm = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        if (!reaplicarNasRodadas) return 0;

        // Competições da temporada e a Supercopa da anterior, que é o jogo de abertura.
        var ligas = await _db.Ligas.AsNoTracking()
            .Where(l => ((l.Temporada == temporada && l.Tipo != TipoCompetition.Supercopa)
                         || (l.Temporada == temporada - 1 && l.Tipo == TipoCompetition.Supercopa))
                        && l.Rodadas.Any(r => r.Numero > 0 && !r.Desempate))
            .Select(l => l.LigaId)
            .ToListAsync(ct);

        var remarcadas = 0;
        foreach (var ligaId in ligas)
            remarcadas += await _ligas.AplicarCalendarioAsync(ligaId, ct);

        return remarcadas;
    }

    public async Task<DatasEspeciaisDaTemporadaDto?> GetDatasEspeciaisAsync(int temporada, CancellationToken ct) =>
        await _db.AberturasTemporada.AsNoTracking()
            .Where(a => a.Temporada == temporada)
            .Select(a => new DatasEspeciaisDaTemporadaDto(a.JanelaDoMeioAbre, a.JanelaDoMeioFecha, a.PlayoffAcesso, a.FinalDaCopa, a.ComissaoReabertaAte))
            .FirstOrDefaultAsync(ct);

    public async Task DefinirDatasEspeciaisAsync(int temporada, DatasEspeciaisDaTemporadaDto datas, CancellationToken ct)
    {
        var registro = await _db.AberturasTemporada.FirstOrDefaultAsync(a => a.Temporada == temporada, ct)
            ?? throw new InvalidOperationException($"Defina a abertura de {temporada} antes.");

        if (datas.JanelaDoMeioAbre.HasValue != datas.JanelaDoMeioFecha.HasValue)
            throw new InvalidOperationException("Preencha quando a janela do meio abre e quando fecha (ou deixe as duas vazias).");
        if (datas.JanelaDoMeioAbre > datas.JanelaDoMeioFecha)
            throw new InvalidOperationException("A janela do meio precisa abrir antes de fechar.");

        registro.JanelaDoMeioAbre = datas.JanelaDoMeioAbre;
        // A janela fecha no horário dos jogos do dia, como a da pré-temporada.
        registro.JanelaDoMeioFecha = datas.JanelaDoMeioFecha?.Date;
        registro.PlayoffAcesso = datas.PlayoffAcesso?.Date;
        registro.FinalDaCopa = datas.FinalDaCopa?.Date;
        registro.ComissaoReabertaAte = datas.ComissaoReabertaAte?.Date;
        registro.AtualizadoEm = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<TemporadaResumoDto?> GetResumoAsync(int temporada, CancellationToken ct)
    {
        var estado = await CarregarAsync(temporada, ct);
        if (estado is null) return null;

        var playoffs = estado.Playoffs.Select(p => p.Dto).ToList();
        // A liga de base (só vitrine do draft) não conta como temporada seguinte criada.
        var proximaExiste = await _db.Ligas.SemBase().AnyAsync(l => l.Temporada == temporada + 1 && l.Tipo == TipoCompetition.Liga, ct);

        var impedimento = estado.Impedimento(proximaExiste);
        var podeCriarPlayoff = estado.VagasPlayoff > 0 && estado.Playoffs.Count == 0 && estado.LigasEncerradas && estado.SerieB is not null;
        var timesSemDivisao = await ListarTimesSemDivisaoAsync(temporada, ct);

        return new TemporadaResumoDto(
            temporada,
            estado.SerieA is null ? null : ToDto(estado.SerieA),
            estado.SerieB is null ? null : ToDto(estado.SerieB),
            estado.Times,
            playoffs,
            timesSemDivisao,
            podeCriarPlayoff,
            impedimento is null,
            impedimento,
            proximaExiste,
            await CarregarSupercopaAsync(temporada, ct));
    }

    public async Task<IReadOnlyList<TemporadaPlayoffDto>> CriarPlayoffAcessoAsync(int temporada, CancellationToken ct)
    {
        var estado = await CarregarAsync(temporada, ct)
            ?? throw new InvalidOperationException($"Nenhuma liga encontrada na temporada {temporada}.");

        if (estado.SerieA is null || estado.SerieB is null)
            throw new InvalidOperationException("O playoff de acesso precisa de Série A e Série B na mesma temporada.");
        if (!estado.LigasEncerradas)
            throw new InvalidOperationException("Encerre as duas divisões antes de criar o playoff de acesso.");
        if (estado.VagasPlayoff == 0)
            throw new InvalidOperationException("Nenhuma das divisões tem vaga de playoff configurada.");
        if (estado.Playoffs.Count > 0)
            throw new InvalidOperationException("O playoff de acesso já foi criado.");

        var rodada = new LigaRodada
        {
            RodadaId = Guid.NewGuid(),
            LigaId = estado.SerieA.LigaId,
            Numero = NumeroPlayoffAcesso,
            Desempate = true
        };
        _db.LigaRodadas.Add(rodada);

        foreach (var (timeA, timeB) in estado.DuplasDePlayoff())
        {
            rodada.Partidas.Add(new LigaPartida
            {
                PartidaId = Guid.NewGuid(),
                RodadaId = rodada.RodadaId,
                TimeCasaId = timeA,
                TimeForaId = timeB,
                Status = PartidaStatus.Agendada
            });
        }

        await _db.SaveChangesAsync(ct);

        var atualizado = await CarregarAsync(temporada, ct);
        return atualizado!.Playoffs.Select(p => p.Dto).ToList();
    }

    public async Task<LigaDto> CriarSupercopaAsync(int temporada, string? nome, DateTime data, CancellationToken ct)
    {
        var supercopa = await CarregarSupercopaAsync(temporada, ct);
        if (supercopa.LigaId is not null)
            throw new InvalidOperationException("A Supercopa desta temporada já foi criada.");
        if (!supercopa.PodeCriar)
            throw new InvalidOperationException(supercopa.Impedimento ?? "Não é possível criar a Supercopa agora.");

        var criada = await _ligas.CreateAsync(new LigaCreateRequest(
            string.IsNullOrWhiteSpace(nome) ? $"Supercopa CBFV {temporada}" : nome.Trim(),
            data, data, TipoCompetition.Supercopa, temporada), ct);

        var campeaoA = supercopa.CampeaoSerieAId!.Value;
        var campeaoCopa = supercopa.CampeaoCopaId!.Value;
        var (viceA, viceCopa) = await VicesAsync(temporada, ct);

        // Inscritos: 2 = jogo único; 3 = com semifinal (é assim que o resto do site reconhece o formato).
        var (inscritos, casa, fora) = campeaoA != campeaoCopa
            ? (new[] { campeaoA, campeaoCopa }, campeaoA, campeaoCopa)
            : viceA == viceCopa
                // O vice da Série A também foi o vice da Copa: não há semifinal, ele vai direto à final.
                ? (new[] { campeaoA, viceA!.Value }, campeaoA, viceA.Value)
                : (new[] { campeaoA, viceA!.Value, viceCopa!.Value }, viceA.Value, viceCopa.Value);

        await _ligas.ConfigurarTimesLigaAsync(criada.LigaId, inscritos, ct);
        await _ligas.IniciarPrimeiraFaseAsync(criada.LigaId, ct);
        var rodada = await _ligas.CreateRodadaAsync(criada.LigaId, ct);
        await _ligas.CreatePartidaAsync(rodada.RodadaId, new LigaPartidaCreateRequest(casa, fora), ct);

        return (await _ligas.GetByIdAsync(criada.LigaId, ct))!;
    }

    public async Task CriarFinalSupercopaAsync(int temporada, CancellationToken ct)
    {
        var supercopa = await CarregarSupercopaAsync(temporada, ct);
        if (!supercopa.PodeCriarFinal)
            throw new InvalidOperationException(supercopa.ComSemifinal
                ? "A final só pode ser criada com a semifinal encerrada (com vencedor nos pênaltis, se empatou) e uma vez só."
                : "Esta Supercopa é jogo único: não tem final para criar.");

        var semifinal = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Rodada.LigaId == supercopa.LigaId)
            .OrderBy(p => p.Rodada.Numero)
            .FirstAsync(ct);
        var vencedor = LigaDesempate.VencedorDoJogoDecisivo(
            semifinal.TimeCasaId, semifinal.TimeForaId, semifinal.GolsCasa, semifinal.GolsFora,
            semifinal.TemPenaltis, semifinal.PenaltisVencedorId)!.Value;

        var rodada = await _ligas.CreateRodadaAsync(supercopa.LigaId!.Value, ct);
        await _ligas.CreatePartidaAsync(rodada.RodadaId, new LigaPartidaCreateRequest(supercopa.CampeaoSerieAId!.Value, vencedor), ct);
    }

    /// <summary>Vice da Série A (2º da tabela final) e vice da Copa (quem perdeu a final do mata-mata).</summary>
    private async Task<(Guid? ViceSerieA, Guid? ViceCopa)> VicesAsync(int temporada, CancellationToken ct)
    {
        var viceA = await _db.LigaClassificacoes.AsNoTracking()
            .Where(c => c.Liga.Temporada == temporada && c.Liga.Tipo == TipoCompetition.Liga
                        && c.Liga.Divisao == Divisao.SerieA && c.Posicao == 2)
            .Select(c => (Guid?)c.TimeId)
            .FirstOrDefaultAsync(ct);

        var final = await _db.LigaKnockoutJogos.AsNoTracking()
            .Where(k => k.Liga.Temporada == temporada && k.Liga.Tipo == TipoCompetition.Copa
                        && k.Fase == FaseKnockout.Final && k.VencedorId != null)
            .Select(k => new { k.TimeCasaId, k.TimeForaId, k.VencedorId })
            .FirstOrDefaultAsync(ct);
        var viceCopa = final is null ? null : final.VencedorId == final.TimeCasaId ? final.TimeForaId : final.TimeCasaId;

        return (viceA, viceCopa);
    }

    public async Task<IReadOnlyList<LigaDto>> GerarProximaTemporadaAsync(GerarProximaTemporadaRequest request, CancellationToken ct)
    {
        var estado = await CarregarAsync(request.TemporadaOrigem, ct)
            ?? throw new InvalidOperationException($"Nenhuma liga encontrada na temporada {request.TemporadaOrigem}.");

        var proxima = request.TemporadaOrigem + 1;
        var jaExiste = await _db.Ligas.SemBase().AnyAsync(l => l.Temporada == proxima && l.Tipo == TipoCompetition.Liga, ct);
        var impedimento = estado.Impedimento(jaExiste);
        if (impedimento is not null)
            throw new InvalidOperationException(impedimento);

        if (string.IsNullOrWhiteSpace(request.NomeSerieA))
            throw new InvalidOperationException("Informe o nome da Série A da próxima temporada.");
        if (request.CriarSerieB && string.IsNullOrWhiteSpace(request.NomeSerieB))
            throw new InvalidOperationException("Informe o nome da Série B da próxima temporada.");

        var extras = (request.TimesExtrasSerieB ?? Array.Empty<Guid>()).Distinct().ToList();
        var jaNaTemporada = estado.Times.Select(t => t.TimeId).ToHashSet();
        if (extras.Any(id => jaNaTemporada.Contains(id)))
            throw new InvalidOperationException("Um time que já disputou a temporada não pode entrar como time extra.");

        var timesSerieA = estado.Times.Where(t => t.DivisaoProxima == Divisao.SerieA).Select(t => t.TimeId).ToList();
        var timesSerieB = estado.Times.Where(t => t.DivisaoProxima == Divisao.SerieB).Select(t => t.TimeId).Concat(extras).ToList();

        if (timesSerieA.Count < 2)
            throw new InvalidOperationException("A Série A da próxima temporada ficaria com menos de 2 times.");
        if (request.CriarSerieB && timesSerieB.Count < 2)
            throw new InvalidOperationException("A Série B da próxima temporada ficaria com menos de 2 times. Escolha os times novos.");
        if (!request.CriarSerieB && timesSerieB.Count > 0)
            throw new InvalidOperationException("Há times destinados à Série B; crie a Série B ou ajuste as vagas da temporada atual.");

        // Uma transação só: se algo falhar no meio, não sobra liga criada (que bloquearia tentar de novo)
        // nem mercado meio limpo.
        var criadas = new List<LigaDto>();
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            criadas.Clear();
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            var serieA = await _ligas.CreateAsync(new LigaCreateRequest(
                request.NomeSerieA, request.DataInicio, request.DataFim, TipoCompetition.Liga,
                proxima, Divisao.SerieA, request.VagasDiretasSerieA, request.VagasPlayoffSerieA), ct);
            await _ligas.ConfigurarTimesLigaAsync(serieA.LigaId, timesSerieA, ct);
            criadas.Add(serieA);

            if (request.CriarSerieB)
            {
                var serieB = await _ligas.CreateAsync(new LigaCreateRequest(
                    request.NomeSerieB!, request.DataInicio, request.DataFim, TipoCompetition.Liga,
                    proxima, Divisao.SerieB, request.VagasDiretasSerieB, request.VagasPlayoffSerieB), ct);
                await _ligas.ConfigurarTimesLigaAsync(serieB.LigaId, timesSerieB, ct);
                criadas.Add(serieB);
            }

            // Temporada nova: os emprestados voltam para os donos. Os serviços de empréstimo e de
            // configuração são registrados com conexão própria; aqui usam a desta transação.
            await new EmprestimoService(_db).DevolverTodosAsync("fim-de-temporada", ct);
            // Sobe e desce das academias: todos voltam (quem desceu, ao clube; quem subiu, à academia).
            await _db.AcademiaCessoes.Where(c => c.FimEm == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.FimEm, DateTime.UtcNow).SetProperty(c => c.MotivoFim, "VIRADA"), ct);
            await LimparMercadoAsync(request, ct);
            // Compra facilitada das academias: as metas da temporada que acabou são conferidas (multa se não cumpriu).
            await AcademiaNegocios.ConferirMetasAsync(_db, request.TemporadaOrigem, DateTime.UtcNow, HorarioDeBrasilia.Agora(TimeProvider.System), ct);

            // Papel no elenco da temporada nova, pelo que cada um jogou na que acabou (a primeira virada liga a regra).
            await new PapelNoElencoService(_db, new ParticipacaoService(_db)).RefazerNaViradaAsync(request.TemporadaOrigem, ct);

            await tx.CommitAsync(ct);
        });

        return criadas;
    }

    public async Task<TemporadaViradaMercadoDto> GetViradaMercadoAsync(CancellationToken ct)
    {
        var minimos = await _db.Teams.AsNoTracking()
            .Where(t => t.MinRosterSizeOverride != null)
            .OrderBy(t => t.TeamName)
            .Select(t => new { t.TeamName, t.MinRosterSizeOverride })
            .ToListAsync(ct);

        return new TemporadaViradaMercadoDto(
            await _db.Emprestimos.CountAsync(e => e.Status == EmprestimoStatus.Ativo, ct),
            await _db.TransferOffers.CountAsync(o => o.Status == OfferStatus.Pending, ct),
            await _db.TeamRosters.CountAsync(r => r.AskingPrice != null, ct),
            await _db.Teams.CountAsync(t => t.TransferCount != 0 || t.LoanCount != 0 || t.QuickSellCount != 0, ct),
            minimos.Select(t => $"{t.TeamName} ({t.MinRosterSizeOverride})").ToList());
    }

    /// <summary>A janela da temporada nova começa do zero, conforme o que a virada pediu.</summary>
    private async Task LimparMercadoAsync(GerarProximaTemporadaRequest request, CancellationToken ct)
    {
        if (request.ZerarContadores)
        {
            // Transferências e empréstimos zeram juntos; vendas rápidas à parte.
            var transferConfig = new TransferConfigService(_db);
            await transferConfig.ResetTransferCountsAsync(ct);
            await transferConfig.ResetQuickSellCountsAsync(ct);
        }

        if (request.CancelarPropostas)
        {
            var agora = DateTime.UtcNow;
            await _db.TransferOffers
                .Where(o => o.Status == OfferStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, OfferStatus.Cancelled)
                    .SetProperty(o => o.UpdatedAtUtc, agora), ct);
        }

        if (request.LimparListaTransferencias)
        {
            // Quem pediu para sair também sai da lista e as promessas acabam; a contagem de quem pede para sair
            // recomeça (os jogos da temporada que acabou não contam mais).
            await _db.TeamRosters
                .Where(r => r.AskingPrice != null || r.SaidaPedidaEm != null || r.PromessaEm != null || r.PromessaQuebrada)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.AskingPrice, (decimal?)null)
                    .SetProperty(r => r.ListedAtUtc, (DateTime?)null)
                    .SetProperty(r => r.SaidaPedidaEm, (DateTime?)null)
                    .SetProperty(r => r.VariacaoCongelada, (decimal?)null)
                    .SetProperty(r => r.PromessaEm, (DateTime?)null)
                    .SetProperty(r => r.PromessaQuebrada, false), ct);
            var agora = DateTime.UtcNow;
            await _db.TransferConfigs
                .Where(c => c.PedidoDeSaidaDesde != null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.PedidoDeSaidaDesde, agora), ct);
            ParticipacaoService.Esquecer();
        }

        if (request.RemoverMinimosTemporarios)
            await _db.Teams
                .Where(t => t.MinRosterSizeOverride != null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.MinRosterSizeOverride, (int?)null), ct);
    }

    private async Task<TemporadaSupercopaDto> CarregarSupercopaAsync(int temporada, CancellationToken ct)
    {
        var daTemporada = await _db.Ligas.AsNoTracking()
            .Where(l => l.Temporada == temporada)
            .Select(l => new { l.LigaId, l.Nome, l.Tipo, l.Divisao, l.Status, l.CampeaoTimeId, Campeao = l.Campeao != null ? l.Campeao.TeamName : null })
            .ToListAsync(ct);

        var serieA = daTemporada.FirstOrDefault(l => l.Tipo == TipoCompetition.Liga && l.Divisao == Divisao.SerieA);
        var copa = daTemporada.FirstOrDefault(l => l.Tipo == TipoCompetition.Copa);
        var supercopa = daTemporada.FirstOrDefault(l => l.Tipo == TipoCompetition.Supercopa);

        // O mesmo time ganhou a Série A e a Copa: semifinal entre os vices, final contra ele.
        var duploCampeao = serieA?.CampeaoTimeId is not null && serieA.CampeaoTimeId == copa?.CampeaoTimeId;
        var (viceA, viceCopa) = duploCampeao ? await VicesAsync(temporada, ct) : (null, null);
        var nomes = await _db.Teams.AsNoTracking()
            .Where(t => t.TeamId == viceA || t.TeamId == viceCopa)
            .ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);
        string? Nome(Guid? id) => id is Guid g && nomes.TryGetValue(g, out var n) ? n : null;

        int? golsA = null, golsCopa = null;
        var jogos = new List<TemporadaSupercopaJogoDto>();
        var comSemifinal = false;
        var podeCriarFinal = false;
        if (supercopa is not null)
        {
            var partidas = await _db.LigaPartidas.AsNoTracking()
                .Include(p => p.TimeCasa).Include(p => p.TimeFora)
                .Where(p => p.Rodada.LigaId == supercopa.LigaId)
                .OrderBy(p => p.Rodada.Numero)
                .ToListAsync(ct);
            comSemifinal = await _db.LigaTimes.CountAsync(t => t.LigaId == supercopa.LigaId, ct) > 2;

            var partida = partidas.FirstOrDefault();
            if (!comSemifinal && partida is not null && partida.Status != PartidaStatus.Agendada)
            {
                var casaEhSerieA = partida.TimeCasaId == serieA?.CampeaoTimeId;
                golsA = casaEhSerieA ? partida.GolsCasa : partida.GolsFora;
                golsCopa = casaEhSerieA ? partida.GolsFora : partida.GolsCasa;
            }

            for (int i = 0; i < partidas.Count; i++)
            {
                var p = partidas[i];
                var vencedor = p.Status == PartidaStatus.Encerrada
                    ? LigaDesempate.VencedorDoJogoDecisivo(p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId)
                    : null;
                jogos.Add(new TemporadaSupercopaJogoDto(
                    comSemifinal && i == 0 ? "Semifinal" : partidas.Count > 1 || comSemifinal ? "Final" : "Jogo único",
                    p.TimeCasa.TeamName, p.TimeFora.TeamName, p.GolsCasa, p.GolsFora, p.Status,
                    vencedor == p.TimeCasaId ? p.TimeCasa.TeamName : vencedor == p.TimeForaId ? p.TimeFora.TeamName : null));
            }

            podeCriarFinal = comSemifinal && partidas.Count == 1 && partidas[0].Status == PartidaStatus.Encerrada
                             && LigaDesempate.VencedorDoJogoDecisivo(partidas[0].TimeCasaId, partidas[0].TimeForaId,
                                 partidas[0].GolsCasa, partidas[0].GolsFora, partidas[0].TemPenaltis, partidas[0].PenaltisVencedorId) is not null;
        }

        var impedimento =
            serieA?.CampeaoTimeId is null ? "A Série A da temporada ainda não tem campeão."
            : copa is null ? "A temporada não tem Copa cadastrada."
            : copa.CampeaoTimeId is null ? "A Copa da temporada ainda não tem campeão."
            : duploCampeao && viceA is null ? "O mesmo time venceu a Série A e a Copa, e a Série A ainda não tem vice (2º colocado)."
            : duploCampeao && viceCopa is null ? "O mesmo time venceu a Série A e a Copa, e a final da Copa não tem vencedor gravado."
            : null;

        return new TemporadaSupercopaDto(
            supercopa?.LigaId,
            supercopa?.Nome,
            supercopa?.Status,
            serieA?.CampeaoTimeId, serieA?.Campeao,
            copa?.CampeaoTimeId, copa?.Campeao,
            golsA, golsCopa,
            supercopa?.CampeaoTimeId,
            supercopa?.Campeao,
            supercopa is null && impedimento is null,
            impedimento,
            supercopa is not null ? comSemifinal : duploCampeao && viceA != viceCopa,
            Nome(viceA),
            Nome(viceCopa),
            jogos,
            podeCriarFinal);
    }

    // ── Estado da temporada ──────────────────────────────────────────────────

    private sealed record PlayoffJogo(TemporadaPlayoffDto Dto, Guid TimeSerieAId, Guid TimeSerieBId)
    {
        public bool Decidido => Dto.VencedorId is not null;
        public bool SerieAVenceu => Dto.VencedorId == TimeSerieAId;
    }

    private sealed class EstadoTemporada
    {
        public required int Temporada { get; init; }
        public Liga? SerieA { get; init; }
        public Liga? SerieB { get; init; }
        public required List<TemporadaTimeDto> Times { get; init; }
        public required List<PlayoffJogo> Playoffs { get; init; }
        public required List<(Guid A, Guid B)> Duplas { get; init; }
        public int VagasPlayoff => Duplas.Count;

        public bool LigasEncerradas =>
            SerieA?.Status == LigaStatus.Encerrada && (SerieB is null || SerieB.Status == LigaStatus.Encerrada);

        public IReadOnlyList<(Guid A, Guid B)> DuplasDePlayoff() => Duplas;

        /// <summary>Motivo para não dar para gerar a próxima temporada, ou nulo quando está tudo pronto.</summary>
        public string? Impedimento(bool proximaJaExiste)
        {
            if (SerieA is null) return $"A temporada {Temporada} não tem Série A cadastrada.";
            if (!LigasEncerradas) return "Encerre as competições da temporada antes de gerar a próxima.";
            if (proximaJaExiste) return $"A temporada {Temporada + 1} já tem ligas cadastradas.";
            if (Duplas.Count > 0 && Playoffs.Count == 0) return "Crie o playoff de acesso antes de gerar a próxima temporada.";
            if (Playoffs.Any(p => !p.Decidido)) return "O playoff de acesso ainda não terminou (registre o vencedor, inclusive nos pênaltis).";
            return null;
        }
    }

    private async Task<EstadoTemporada?> CarregarAsync(int temporada, CancellationToken ct)
    {
        var ligas = await _db.Ligas.AsNoTracking()
            .Where(l => l.Temporada == temporada && l.Tipo == TipoCompetition.Liga && l.Divisao != null)
            .ToListAsync(ct);

        var serieA = ligas.FirstOrDefault(l => l.Divisao == Divisao.SerieA);
        var serieB = ligas.FirstOrDefault(l => l.Divisao == Divisao.SerieB);
        if (serieA is null && serieB is null) return null;

        var classifA = await ClassificacaoAsync(serieA, ct);
        var classifB = await ClassificacaoAsync(serieB, ct);

        // Vagas de playoff: o que as duas divisões oferecem (a menor manda).
        var vagasPlayoff = serieB is null
            ? 0
            : Math.Min(
                Math.Min(serieA?.VagasPlayoff ?? 0, serieB.VagasPlayoff ?? 0),
                Math.Min(Math.Max(classifA.Count - (serieA?.VagasDiretas ?? 0) - 1, 0), Math.Max(classifB.Count - (serieB.VagasDiretas ?? 0), 0)));

        var duplas = new List<(Guid A, Guid B)>();
        for (int i = 0; i < vagasPlayoff; i++)
        {
            // Série A: logo acima da zona de queda (o melhor da faixa primeiro). Série B: logo abaixo do acesso direto.
            var idxA = classifA.Count - (serieA?.VagasDiretas ?? 0) - vagasPlayoff + i;
            var idxB = (serieB!.VagasDiretas ?? 0) + i;
            duplas.Add((classifA[idxA].TimeId, classifB[idxB].TimeId));
        }

        var playoffs = serieA is null ? new List<PlayoffJogo>() : await CarregarPlayoffsAsync(serieA.LigaId, ct);
        var times = MontarTimes(serieA, serieB, classifA, classifB, duplas, playoffs);

        return new EstadoTemporada
        {
            Temporada = temporada,
            SerieA = serieA,
            SerieB = serieB,
            Times = times,
            Playoffs = playoffs,
            Duplas = duplas
        };
    }

    private async Task<List<LigaClassificacao>> ClassificacaoAsync(Liga? liga, CancellationToken ct) =>
        liga is null
            ? new List<LigaClassificacao>()
            : await _db.LigaClassificacoes.AsNoTracking().Include(c => c.Time)
                .Where(c => c.LigaId == liga.LigaId)
                .OrderBy(c => c.Posicao)
                .ToListAsync(ct);

    private async Task<List<PlayoffJogo>> CarregarPlayoffsAsync(Guid ligaSerieAId, CancellationToken ct)
    {
        var partidas = await _db.LigaPartidas.AsNoTracking()
            .Include(p => p.TimeCasa).Include(p => p.TimeFora)
            .Where(p => p.Rodada.LigaId == ligaSerieAId && p.Rodada.Numero == NumeroPlayoffAcesso)
            .ToListAsync(ct);

        return partidas.Select(p =>
        {
            var vencedorId = p.Status != PartidaStatus.Encerrada
                ? null
                : LigaDesempate.VencedorDoJogoDecisivo(p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.TemPenaltis, p.PenaltisVencedorId);

            var dto = new TemporadaPlayoffDto(
                p.PartidaId,
                p.TimeCasaId, p.TimeCasa.TeamName, p.Status == PartidaStatus.Agendada ? null : p.GolsCasa,
                p.TimeForaId, p.TimeFora.TeamName, p.Status == PartidaStatus.Agendada ? null : p.GolsFora,
                p.Status,
                vencedorId,
                vencedorId is null ? null : vencedorId == p.TimeCasaId ? p.TimeCasa.TeamName : p.TimeFora.TeamName);

            return new PlayoffJogo(dto, p.TimeCasaId, p.TimeForaId);
        }).ToList();
    }

    private static List<TemporadaTimeDto> MontarTimes(
        Liga? serieA, Liga? serieB,
        List<LigaClassificacao> classifA, List<LigaClassificacao> classifB,
        List<(Guid A, Guid B)> duplas, List<PlayoffJogo> playoffs)
    {
        var times = new List<TemporadaTimeDto>();
        times.AddRange(Montar(serieA, classifA, Divisao.SerieA));
        times.AddRange(Montar(serieB, classifB, Divisao.SerieB));
        return times;

        IEnumerable<TemporadaTimeDto> Montar(Liga? liga, List<LigaClassificacao> classif, Divisao divisao)
        {
            if (liga is null) yield break;

            var regra = LigaRegraZonas.De(liga.Tipo, liga.Divisao, liga.VagasDiretas, liga.VagasPlayoff);

            for (int i = 0; i < classif.Count; i++)
            {
                var c = classif[i];
                var zona = LigaZonas.Zona(regra, i + 1, classif.Count);
                var noPlayoff = duplas.Any(d => d.A == c.TimeId || d.B == c.TimeId);
                var jogo = playoffs.FirstOrDefault(p => p.TimeSerieAId == c.TimeId || p.TimeSerieBId == c.TimeId);

                var (proxima, situacao) = (divisao, zona) switch
                {
                    (Divisao.SerieA, ZonaClassificacao.Rebaixamento) => ((Divisao?)Divisao.SerieB, "Rebaixado para a Série B"),
                    (Divisao.SerieB, ZonaClassificacao.CampeaoComAcesso) => (Divisao.SerieA, "Campeão e acesso à Série A"),
                    (Divisao.SerieB, ZonaClassificacao.AcessoDireto) => (Divisao.SerieA, "Acesso à Série A"),
                    _ when noPlayoff => SituacaoPlayoff(divisao, jogo, c.TimeId),
                    _ => (divisao, divisao == Divisao.SerieA ? "Permanece na Série A" : "Permanece na Série B")
                };

                yield return new TemporadaTimeDto(c.TimeId, c.Time.TeamName, divisao, i + 1, zona, proxima, situacao);
            }
        }

        static (Divisao?, string) SituacaoPlayoff(Divisao divisao, PlayoffJogo? jogo, Guid timeId)
        {
            if (jogo is null || !jogo.Decidido)
                return (null, "Playoff de acesso — a disputar");

            var venceu = jogo.Dto.VencedorId == timeId;
            return divisao == Divisao.SerieA
                ? venceu ? (Divisao.SerieA, "Playoff vencido — fica na Série A") : (Divisao.SerieB, "Playoff perdido — cai para a Série B")
                : venceu ? (Divisao.SerieA, "Playoff vencido — sobe para a Série A") : (Divisao.SerieB, "Playoff perdido — fica na Série B");
        }
    }

    private async Task<List<TemporadaTimeLivreDto>> ListarTimesSemDivisaoAsync(int temporada, CancellationToken ct)
    {
        var naTemporada = await _db.LigaTimes.AsNoTracking()
            .Where(lt => lt.Liga.Temporada == temporada && lt.Liga.Tipo == TipoCompetition.Liga && lt.Liga.Divisao != null)
            .Select(lt => lt.TimeId)
            .ToListAsync(ct);

        return await _db.Teams.AsNoTracking().SemBase()
            .Where(t => !naTemporada.Contains(t.TeamId))
            .OrderBy(t => t.TeamName)
            .Select(t => new TemporadaTimeLivreDto(t.TeamId, t.TeamName, t.Roster.Count))
            .ToListAsync(ct);
    }

    private static LigaDto ToDto(Liga l) =>
        new(l.LigaId, l.Nome, l.TotalRodadas, l.DataInicio, l.DataFim, l.Status, l.Tipo, l.CriadoEm, l.AtualizadoEm,
            l.CampeaoTimeId, null, l.Temporada, l.Divisao, l.VagasDiretas, l.VagasPlayoff);
}
