using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Exceptions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

public partial class AdminTransferService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly DraftDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ITransactionLogService _transactionLogService;
    private readonly IMarketBroadcaster? _broadcaster;

    public AdminTransferService(
        DraftDbContext dbContext,
        ITransactionLogService transactionLogService,
        TimeProvider? timeProvider = null,
        IMarketBroadcaster? broadcaster = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _transactionLogService = transactionLogService ?? throw new ArgumentNullException(nameof(transactionLogService));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _broadcaster = broadcaster;
    }

    /// <summary>
    /// Zera os lances de um item ativo do mercado: exclui todos os lances, devolve o valor bloqueado
    /// ao time líder e deixa o item sem líder para receber novos lances.
    /// </summary>
    public async Task<string> ResetMarketBidsAsync(string adminToken, Guid itemId, string? reason, CancellationToken ct)
    {
        if (itemId == Guid.Empty) throw new ArgumentException("Item de mercado inválido.", nameof(itemId));

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        MarketItem? resetItem = null;
        var removedBids = 0;
        string? leaderName = null;
        decimal? releasedAmount = null;

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var item = await _dbContext.MarketItems
                .Include(i => i.Player).ThenInclude(p => p.Position)
                .FirstOrDefaultAsync(i => i.ItemId == itemId, ctoken)
                .ConfigureAwait(false)
                ?? throw new KeyNotFoundException("Item de mercado não encontrado.");

            if (item.Status != MarketItemStatus.Active)
                throw new AdminConflictException("Só é possível zerar lances de itens ativos no mercado.");

            var bids = await _dbContext.MarketBids
                .Where(b => b.ItemId == itemId)
                .ToListAsync(ctoken)
                .ConfigureAwait(false);
            removedBids = bids.Count;

            var previousLeaderId = item.CurrentLeaderTeamId;
            if (previousLeaderId.HasValue)
            {
                var leader = await _dbContext.Teams
                    .FirstOrDefaultAsync(t => t.TeamId == previousLeaderId.Value, ctoken)
                    .ConfigureAwait(false);

                if (leader is not null)
                {
                    var amount = decimal.Round(item.CurrentLeaderAmount ?? 0m, 2, MidpointRounding.AwayFromZero);
                    leader.BudgetBlocked = Math.Max(0m, leader.BudgetBlocked - amount);
                    releasedAmount = amount;
                    leaderName = string.IsNullOrWhiteSpace(leader.TeamName) ? leader.TeamId.ToString() : leader.TeamName;
                }
            }

            if (removedBids == 0 && !previousLeaderId.HasValue)
                throw new AdminConflictException("Este item não possui lances para zerar.");

            _dbContext.MarketBids.RemoveRange(bids);

            item.CurrentLeaderTeamId = null;
            item.CurrentLeaderAmount = null;
            item.CurrentLeaderTeam = null;
            item.LastUpdateUtc = now;

            var notes = leaderName is null
                ? string.Format(culture, "Lances de {0} zerados pelo administrador.", item.Player.Name)
                : string.Format(culture, "Lances de {0} zerados pelo administrador. Valor de {1} devolvido ao caixa disponível de {2}.",
                    item.Player.Name, (releasedAmount ?? 0m).ToString("C", culture), leaderName);
            if (normalizedReason is not null)
                notes += $" Motivo: {normalizedReason}";

            await _transactionLogService.LogMarketAsync(
                item,
                MarketTransactionType.BidsReset,
                null,
                previousLeaderId,
                releasedAmount,
                adminTokenGuid.ToString(),
                notes,
                now,
                ctoken).ConfigureAwait(false);

            var logEntry = new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.ResetMarketItemBids,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new
                {
                    itemId,
                    playerId = item.PlayerId,
                    removedBids,
                    previousLeaderTeamId = previousLeaderId,
                    releasedAmount,
                    reason = normalizedReason
                }, JsonOptions),
                CreatedAtUtc = now
            };
            await _dbContext.AdminActionsLogs.AddAsync(logEntry, ctoken).ConfigureAwait(false);

            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);
            resetItem = item;
        }, ct).ConfigureAwait(false);

        if (_broadcaster is not null && resetItem is not null)
        {
            var vm = MarketService.ToVm(MarketService.ToDto(resetItem));
            await _broadcaster.BidUpdatedAsync(resetItem.CycleId, vm, CancellationToken.None).ConfigureAwait(false);
        }

        return leaderName is null
            ? $"Lances zerados ({removedBids} lance(s) excluído(s))."
            : $"Lances zerados ({removedBids} lance(s) excluído(s)). {(releasedAmount ?? 0m).ToString("C", culture)} devolvido ao caixa disponível de {leaderName}.";
    }

    public async Task AdjustBudgetAsync(string adminToken, Guid teamId, decimal delta, string? reason, CancellationToken ct)
    {
        if (teamId == Guid.Empty) throw new ArgumentException("Time inválido.", nameof(teamId));
        if (delta == 0m) throw new ArgumentException("O ajuste deve ser diferente de zero.", nameof(delta));

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var normalizedDelta = decimal.Round(delta, 2, MidpointRounding.AwayFromZero);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var team = await _dbContext.Teams
                .FirstOrDefaultAsync(t => t.TeamId == teamId, ctoken)
                .ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Time {teamId} não encontrado.");

            team.Budget = decimal.Round(team.Budget + normalizedDelta, 2, MidpointRounding.AwayFromZero);
            ExtratoCaixa.Lancar(_dbContext, team.TeamId, normalizedDelta, ExtratoCaixa.AjusteAdmin,
                string.IsNullOrWhiteSpace(normalizedReason) ? "Ajuste de caixa pela organização" : $"Ajuste de caixa: {normalizedReason}", now);

            var logEntry = new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.AdjustBudget,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { teamId, delta = normalizedDelta, reason = normalizedReason }, JsonOptions),
                CreatedAtUtc = now
            };

            await _dbContext.AdminActionsLogs.AddAsync(logEntry, ctoken).ConfigureAwait(false);
            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    private async Task<int> MaximoDeElencoAsync(CancellationToken ct) =>
        (await _dbContext.TransferConfigs.AsNoTracking().FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? TransferConfig.Default()).MaxRosterSize;

    private static string FormatPlayerList(IReadOnlyCollection<Player> players)
        => players.Count == 0 ? "Sem jogadores" : string.Join(", ", players.Select(p => p.Name));

    public async Task SellAsync(string adminToken, Guid fromTeamId, Guid toTeamId, Guid[] playerIds, decimal amount, string? reason, CancellationToken ct)
    {
        if (fromTeamId == Guid.Empty) throw new ArgumentException("Time de origem inválido.", nameof(fromTeamId));
        if (toTeamId == Guid.Empty) throw new ArgumentException("Time de destino inválido.", nameof(toTeamId));
        if (fromTeamId == toTeamId) throw new ArgumentException("Os times de origem e destino devem ser diferentes.");
        if (playerIds is null || playerIds.Length == 0) throw new ArgumentException("Informe ao menos um jogador.", nameof(playerIds));
        if (playerIds.Any(id => id == Guid.Empty)) throw new ArgumentException("Jogador inválido na lista.", nameof(playerIds));
        var distinctPlayerIds = playerIds.Distinct().ToArray();
        if (distinctPlayerIds.Length != playerIds.Length) throw new ArgumentException("Jogadores duplicados não são permitidos.", nameof(playerIds));
        if (amount < 0m) throw new ArgumentException("O valor não pode ser negativo.", nameof(amount));

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var normalizedAmount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var teams = await _dbContext.Teams
                .Where(t => t.TeamId == fromTeamId || t.TeamId == toTeamId)
                .ToListAsync(ctoken).ConfigureAwait(false);

            var fromTeam = teams.FirstOrDefault(t => t.TeamId == fromTeamId)
                ?? throw new KeyNotFoundException($"Time vendedor {fromTeamId} não encontrado.");
            var toTeam = teams.FirstOrDefault(t => t.TeamId == toTeamId)
                ?? throw new KeyNotFoundException($"Time comprador {toTeamId} não encontrado.");

            var players = await _dbContext.Players
                .Include(p => p.TeamRosters)
                .Where(p => distinctPlayerIds.Contains(p.PlayerGuid))
                .ToListAsync(ctoken).ConfigureAwait(false);

            if (players.Count != distinctPlayerIds.Length)
                throw new InvalidOperationException("Um ou mais jogadores informados não foram encontrados.");
            if (players.Any(p => !PlayerBelongsToTeam(p, fromTeamId)))
                throw new InvalidOperationException("Todos os jogadores devem pertencer ao time de origem.");

            await EnsureNotOnLoanAsync(players.Select(p => p.PlayerId), ctoken).ConfigureAwait(false);

            var playerNumericIds = players.Select(p => p.PlayerId).ToArray();
            var hasActiveListings = await _dbContext.MarketItems.AsNoTracking()
                .AnyAsync(i => playerNumericIds.Contains(i.PlayerId) && i.Status == MarketItemStatus.Active, ctoken)
                .ConfigureAwait(false);
            if (hasActiveListings)
                throw new InvalidOperationException("Remova o jogador do mercado antes de concluir a venda.");

            var maximo = await MaximoDeElencoAsync(ctoken).ConfigureAwait(false);
            var currentBuyerCount = await _dbContext.Players
                .CountAsync(p => p.CurrentTeamId == toTeamId, ctoken).ConfigureAwait(false);
            if (currentBuyerCount + players.Count > maximo)
                throw new InvalidOperationException($"O time comprador excederia o limite de {maximo} jogadores.");

            var availableBudget = decimal.Round(toTeam.Budget - toTeam.BudgetBlocked, 2, MidpointRounding.AwayFromZero);
            if (availableBudget < normalizedAmount)
                throw new InvalidOperationException("Saldo insuficiente no time comprador.");

            toTeam.Budget = decimal.Round(toTeam.Budget - normalizedAmount, 2, MidpointRounding.AwayFromZero);
            fromTeam.Budget = decimal.Round(fromTeam.Budget + normalizedAmount, 2, MidpointRounding.AwayFromZero);
            var descricaoVenda = $"Venda (pela organização) de {FormatPlayerList(players)}: {fromTeam.TeamName} para {toTeam.TeamName}";
            ExtratoCaixa.Lancar(_dbContext, toTeam.TeamId, -normalizedAmount, ExtratoCaixa.VendaAdmin, descricaoVenda, now);
            ExtratoCaixa.Lancar(_dbContext, fromTeam.TeamId, normalizedAmount, ExtratoCaixa.VendaAdmin, descricaoVenda, now);

            foreach (var player in players) player.CurrentTeamId = toTeamId;
            await AcademiaReceitas.PrimeiraTransferenciaAsync(_dbContext,
                players.Select(p => new AcademiaReceitas.Movimento(p, fromTeam, toTeam)).ToList(),
                normalizedAmount, toTeam.TeamId, now, ctoken).ConfigureAwait(false);
            foreach (var player in players)
                await ClausulasDeRevenda.PagarAsync(_dbContext, player.PlayerId, player.Name, fromTeam,
                    normalizedAmount / players.Count, "venda pela organização", now, ctoken).ConfigureAwait(false);
            await PropostasPendentes.CancelarComJogadoresAsync(_dbContext, playerNumericIds, null,
                "a organização transferiu um jogador dela.", now, ctoken).ConfigureAwait(false);

            var rosterEntries = await _dbContext.TeamRosters
                .Where(r => playerNumericIds.Contains(r.PlayerId))
                .ToListAsync(ctoken).ConfigureAwait(false);

            foreach (var entry in rosterEntries)
                if (entry.TeamId != toTeamId) _dbContext.TeamRosters.Remove(entry);

            var buyerRosterSet = rosterEntries.Where(e => e.TeamId == toTeamId).Select(e => e.PlayerId).ToHashSet();
            foreach (var player in players)
                if (!buyerRosterSet.Contains(player.PlayerId))
                    await _dbContext.TeamRosters.AddAsync(new TeamRoster { PlayerId = player.PlayerId, TeamId = toTeamId }, ctoken).ConfigureAwait(false);

            var culture = CultureInfo.GetCultureInfo("pt-BR");
            var formattedAmount = normalizedAmount.ToString("N2", culture);
            var notes = $"Lote de {players.Count} jogadores por R${formattedAmount}";

            var historyEntries = players.Select(player => new TransferHistory
            {
                TransferId = Guid.NewGuid(),
                Type = TransferType.TeamSale,
                PlayerId = player.PlayerId,
                FromTeamId = fromTeamId,
                ToTeamId = toTeamId,
                Amount = normalizedAmount,
                Notes = notes,
                PerformedBy = adminTokenGuid.ToString(),
                PerformedAtUtc = now,
                OldOverall = player.Overall,
                NewOverall = player.Overall
            }).ToList();

            await _dbContext.TransferHistories.AddRangeAsync(historyEntries, ctoken).ConfigureAwait(false);

            var logEntry = new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.SellPlayers,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { fromTeamId, toTeamId, playerIds = distinctPlayerIds, amount = normalizedAmount, reason = normalizedReason }, JsonOptions),
                CreatedAtUtc = now
            };

            await _dbContext.AdminActionsLogs.AddAsync(logEntry, ctoken).ConfigureAwait(false);
            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    public async Task SwapAsync(string adminToken, Guid teamAId, Guid[]? playersFromA, Guid teamBId, Guid[]? playersFromB, decimal cashAdjustFromAToB, string? reason, CancellationToken ct)
    {
        if (teamAId == Guid.Empty) throw new ArgumentException("Time A inválido.", nameof(teamAId));
        if (teamBId == Guid.Empty) throw new ArgumentException("Time B inválido.", nameof(teamBId));
        if (teamAId == teamBId) throw new ArgumentException("Os times devem ser diferentes.");

        var playersFromAIds = playersFromA ?? Array.Empty<Guid>();
        var playersFromBIds = playersFromB ?? Array.Empty<Guid>();

        if (playersFromAIds.Length == 0 && playersFromBIds.Length == 0)
            throw new ArgumentException("Informe ao menos um jogador na troca.");
        if (playersFromAIds.Any(id => id == Guid.Empty))
            throw new ArgumentException("Jogador inválido na lista do time A.", nameof(playersFromA));
        if (playersFromBIds.Any(id => id == Guid.Empty))
            throw new ArgumentException("Jogador inválido na lista do time B.", nameof(playersFromB));
        if (playersFromAIds.Distinct().Count() != playersFromAIds.Length)
            throw new ArgumentException("Jogadores duplicados em Time A não são permitidos.", nameof(playersFromA));
        if (playersFromBIds.Distinct().Count() != playersFromBIds.Length)
            throw new ArgumentException("Jogadores duplicados em Time B não são permitidos.", nameof(playersFromB));
        if (playersFromAIds.Intersect(playersFromBIds).Any())
            throw new ArgumentException("Um jogador não pode estar em ambos os lados da troca.");

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var normalizedCashAdjust = decimal.Round(cashAdjustFromAToB, 2, MidpointRounding.AwayFromZero);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        var allPlayerGuids = playersFromAIds.Concat(playersFromBIds).ToArray();
        var orderA = playersFromAIds
            .Select((id, index) => new { id, index })
            .ToDictionary(x => x.id, x => x.index);
        var orderB = playersFromBIds
            .Select((id, index) => new { id, index })
            .ToDictionary(x => x.id, x => x.index);

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var teams = await _dbContext.Teams
                .Where(t => t.TeamId == teamAId || t.TeamId == teamBId)
                .ToListAsync(ctoken).ConfigureAwait(false);

            var teamA = teams.FirstOrDefault(t => t.TeamId == teamAId)
                ?? throw new KeyNotFoundException($"Time {teamAId} não encontrado.");
            var teamB = teams.FirstOrDefault(t => t.TeamId == teamBId)
                ?? throw new KeyNotFoundException($"Time {teamBId} não encontrado.");

            var players = allPlayerGuids.Length > 0
                ? await _dbContext.Players
                    .Include(p => p.TeamRosters)
                    .Where(p => allPlayerGuids.Contains(p.PlayerGuid))
                    .ToListAsync(ctoken).ConfigureAwait(false)
                : new List<Player>();

            if (players.Count != allPlayerGuids.Length)
                throw new InvalidOperationException("Um ou mais jogadores informados não foram encontrados.");

            var aEntities = players
                .Where(p => orderA.ContainsKey(p.PlayerGuid))
                .OrderBy(p => orderA[p.PlayerGuid])
                .ToList();
            var bEntities = players
                .Where(p => orderB.ContainsKey(p.PlayerGuid))
                .OrderBy(p => orderB[p.PlayerGuid])
                .ToList();

            if (aEntities.Count != playersFromAIds.Length)
                throw new InvalidOperationException("Jogadores de Time A não encontrados.");
            if (bEntities.Count != playersFromBIds.Length)
                throw new InvalidOperationException("Jogadores de Time B não encontrados.");

            await EnsureNotOnLoanAsync(players.Select(p => p.PlayerId), ctoken).ConfigureAwait(false);

            if (aEntities.Any(p => !PlayerBelongsToTeam(p, teamAId)))
                throw new InvalidOperationException("Todos os jogadores do Time A devem pertencer ao próprio time.");
            if (bEntities.Any(p => !PlayerBelongsToTeam(p, teamBId)))
                throw new InvalidOperationException("Todos os jogadores do Time B devem pertencer ao próprio time.");

            if (allPlayerGuids.Length > 0)
            {
                var playerNumericIds = players.Select(p => p.PlayerId).ToArray();

                var hasActiveListings = await _dbContext.MarketItems.AsNoTracking()
                    .AnyAsync(i => playerNumericIds.Contains(i.PlayerId) && i.Status == MarketItemStatus.Active, ctoken)
                    .ConfigureAwait(false);

                if (hasActiveListings)
                    throw new InvalidOperationException("Remova os jogadores do mercado antes de concluir a troca.");
            }

            var teamAPlayerCount = await _dbContext.Players
                .CountAsync(p => p.CurrentTeamId == teamAId, ctoken).ConfigureAwait(false);
            var teamBPlayerCount = await _dbContext.Players
                .CountAsync(p => p.CurrentTeamId == teamBId, ctoken).ConfigureAwait(false);

            var teamAFinalCount = teamAPlayerCount - aEntities.Count + bEntities.Count;
            var teamBFinalCount = teamBPlayerCount - bEntities.Count + aEntities.Count;

            var maximo = await MaximoDeElencoAsync(ctoken).ConfigureAwait(false);
            if (teamAFinalCount > maximo)
                throw new InvalidOperationException($"Time A excederia o limite de {maximo} jogadores.");
            if (teamBFinalCount > maximo)
                throw new InvalidOperationException($"Time B excederia o limite de {maximo} jogadores.");
            await PropostasPendentes.CancelarComJogadoresAsync(_dbContext,
                aEntities.Concat(bEntities).Select(p => p.PlayerId).ToList(), null,
                "a organização trocou um jogador dela de time.", now, ctoken).ConfigureAwait(false);

            if (normalizedCashAdjust > 0m)
            {
                var availableA = decimal.Round(teamA.Budget - teamA.BudgetBlocked, 2, MidpointRounding.AwayFromZero);
                if (availableA < normalizedCashAdjust)
                    throw new InvalidOperationException("Saldo insuficiente no Time A para o ajuste financeiro.");
            }
            else if (normalizedCashAdjust < 0m)
            {
                var needed = Math.Abs(normalizedCashAdjust);
                var availableB = decimal.Round(teamB.Budget - teamB.BudgetBlocked, 2, MidpointRounding.AwayFromZero);
                if (availableB < needed)
                    throw new InvalidOperationException("Saldo insuficiente no Time B para o ajuste financeiro.");
            }

            foreach (var p in aEntities) p.CurrentTeamId = teamBId;
            foreach (var p in bEntities) p.CurrentTeamId = teamAId;

            if (allPlayerGuids.Length > 0)
            {
                var playerNumericIds = players.Select(p => p.PlayerId).ToArray();
                var rosterEntries = await _dbContext.TeamRosters
                    .Where(r => playerNumericIds.Contains(r.PlayerId))
                    .ToListAsync(ctoken).ConfigureAwait(false);

                var aNumIds = aEntities.Select(p => p.PlayerId).ToHashSet();
                var bNumIds = bEntities.Select(p => p.PlayerId).ToHashSet();

                foreach (var entry in rosterEntries)
                {
                    if (aNumIds.Contains(entry.PlayerId) && entry.TeamId != teamBId)
                        _dbContext.TeamRosters.Remove(entry);
                    else if (bNumIds.Contains(entry.PlayerId) && entry.TeamId != teamAId)
                        _dbContext.TeamRosters.Remove(entry);
                }

                var rosterBPlayers = rosterEntries.Where(e => e.TeamId == teamBId).Select(e => e.PlayerId).ToHashSet();
                foreach (var pid in aNumIds)
                    if (!rosterBPlayers.Contains(pid))
                        await _dbContext.TeamRosters.AddAsync(new TeamRoster { PlayerId = pid, TeamId = teamBId }, ctoken).ConfigureAwait(false);

                var rosterAPlayers = rosterEntries.Where(e => e.TeamId == teamAId).Select(e => e.PlayerId).ToHashSet();
                foreach (var pid in bNumIds)
                    if (!rosterAPlayers.Contains(pid))
                        await _dbContext.TeamRosters.AddAsync(new TeamRoster { PlayerId = pid, TeamId = teamAId }, ctoken).ConfigureAwait(false);
            }

            if (normalizedCashAdjust > 0m)
            {
                teamA.Budget = decimal.Round(teamA.Budget - normalizedCashAdjust, 2, MidpointRounding.AwayFromZero);
                teamB.Budget = decimal.Round(teamB.Budget + normalizedCashAdjust, 2, MidpointRounding.AwayFromZero);
            }
            else if (normalizedCashAdjust < 0m)
            {
                var abs = Math.Abs(normalizedCashAdjust);
                teamB.Budget = decimal.Round(teamB.Budget - abs, 2, MidpointRounding.AwayFromZero);
                teamA.Budget = decimal.Round(teamA.Budget + abs, 2, MidpointRounding.AwayFromZero);
            }
            // Troca pela organização: quem recebe atleta saído de academia paga os 10% da 1ª transferência.
            await AcademiaReceitas.PrimeiraTransferenciaAsync(_dbContext,
                aEntities.Select(p => new AcademiaReceitas.Movimento(p, teamA, teamB))
                    .Concat(bEntities.Select(p => new AcademiaReceitas.Movimento(p, teamB, teamA))).ToList(),
                Math.Abs(normalizedCashAdjust), normalizedCashAdjust > 0m ? teamA.TeamId : normalizedCashAdjust < 0m ? teamB.TeamId : null,
                now, ctoken).ConfigureAwait(false);

            if (normalizedCashAdjust != 0m)
            {
                var descricaoTroca = $"Troca (pela organização) entre {teamA.TeamName} e {teamB.TeamName}";
                ExtratoCaixa.Lancar(_dbContext, teamA.TeamId, -normalizedCashAdjust, ExtratoCaixa.TrocaAdmin, descricaoTroca, now);
                ExtratoCaixa.Lancar(_dbContext, teamB.TeamId, normalizedCashAdjust, ExtratoCaixa.TrocaAdmin, descricaoTroca, now);
            }

            string adjustmentDescription;
            if (normalizedCashAdjust > 0m)
                adjustmentDescription = $"{teamB.TeamName} recebe {normalizedCashAdjust.ToString("N2", culture)}";
            else if (normalizedCashAdjust < 0m)
                adjustmentDescription = $"{teamA.TeamName} recebe{Math.Abs(normalizedCashAdjust).ToString("N2", culture)}";
            else
                adjustmentDescription = "";

            var notes = $"Troca! {teamA.TeamName} recebe ({FormatPlayerList(bEntities)}), {teamB.TeamName} recebe ({FormatPlayerList(aEntities)}). {adjustmentDescription}";

            var cashAdjustAmount = Math.Abs(normalizedCashAdjust);
            var hasCashAdjust = cashAdjustAmount > 0m;
            var amountCarrierPlayerId = hasCashAdjust
                ? players
                    .OrderByDescending(p => p.Overall)
                    .ThenBy(p => p.PlayerId)
                    .First().PlayerId
                : (int?)null;

            var histories = new List<TransferHistory>();
            foreach (var p in aEntities)
            {
                var amount = !hasCashAdjust
                    ? (decimal?)null
                    : amountCarrierPlayerId == p.PlayerId
                        ? cashAdjustAmount
                        : 0m;

                histories.Add(new TransferHistory
                {
                    TransferId = Guid.NewGuid(),
                    Type = TransferType.TeamTrade,
                    PlayerId = p.PlayerId,
                    FromTeamId = teamAId,
                    ToTeamId = teamBId,
                    Amount = amount,
                    Notes = notes,
                    PerformedBy = adminTokenGuid.ToString(),
                    PerformedAtUtc = now,
                    OldOverall = p.Overall,
                    NewOverall = p.Overall
                });
            }
            foreach (var p in bEntities)
            {
                var amount = !hasCashAdjust
                    ? (decimal?)null
                    : amountCarrierPlayerId == p.PlayerId
                        ? cashAdjustAmount
                        : 0m;

                histories.Add(new TransferHistory
                {
                    TransferId = Guid.NewGuid(),
                    Type = TransferType.TeamTrade,
                    PlayerId = p.PlayerId,
                    FromTeamId = teamBId,
                    ToTeamId = teamAId,
                    Amount = amount,
                    Notes = notes,
                    PerformedBy = adminTokenGuid.ToString(),
                    PerformedAtUtc = now,
                    OldOverall = p.Overall,
                    NewOverall = p.Overall
                });
            }
            if (histories.Count > 0)
                await _dbContext.TransferHistories.AddRangeAsync(histories, ctoken).ConfigureAwait(false);

            var logEntry = new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.SwapPlayers,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new
                {
                    teamAId,
                    playersFromA = playersFromAIds,
                    teamBId,
                    playersFromB = playersFromBIds,
                    cashAdjustFromAToB = normalizedCashAdjust,
                    reason = normalizedReason
                }, JsonOptions),
                CreatedAtUtc = now
            };
            await _dbContext.AdminActionsLogs.AddAsync(logEntry, ctoken).ConfigureAwait(false);

            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    public async Task MoveAsync(string adminToken, Guid playerId, Guid toTeamId, string? reason, CancellationToken ct)
    {
        if (playerId == Guid.Empty) throw new ArgumentException("Jogador inválido.", nameof(playerId));
        if (toTeamId == Guid.Empty) throw new ArgumentException("Time de destino inválido.", nameof(toTeamId));

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var player = await _dbContext.Players
                .FirstOrDefaultAsync(p => p.PlayerGuid == playerId, ctoken)
                .ConfigureAwait(false)
                ?? throw new KeyNotFoundException("Jogador não encontrado.");

            var fromTeamId = player.CurrentTeamId;

            if (player.InativoEm is not null)
                throw new InvalidOperationException($"{player.Name} está inativo: reative-o em Jogadores antes de movê-lo.");

            await EnsureNotOnLoanAsync(new[] { player.PlayerId }, ctoken).ConfigureAwait(false);

            var toTeamExists = await _dbContext.Teams.AnyAsync(t => t.TeamId == toTeamId, ctoken).ConfigureAwait(false);
            if (!toTeamExists) throw new KeyNotFoundException("Time de destino não encontrado.");

            var hasActiveListing = await _dbContext.MarketItems.AsNoTracking()
                .AnyAsync(i => i.PlayerId == player.PlayerId && i.Status == MarketItemStatus.Active, ctoken)
                .ConfigureAwait(false);
            if (hasActiveListing) throw new InvalidOperationException("Remova o jogador do mercado antes de concluir a movimentação.");

            await TirarDaAcademiaAsync(player, now, ctoken).ConfigureAwait(false);

            var currentToTeamCount = await _dbContext.Players.CountAsync(p => p.CurrentTeamId == toTeamId, ctoken).ConfigureAwait(false);
            var finalToTeamCount = currentToTeamCount + (fromTeamId != toTeamId ? 1 : 0);
            var maximo = await MaximoDeElencoAsync(ctoken).ConfigureAwait(false);
            if (finalToTeamCount > maximo) throw new InvalidOperationException($"O time de destino excederia o limite de {maximo} jogadores.");
            if (fromTeamId != toTeamId)
                await PropostasPendentes.CancelarComJogadoresAsync(_dbContext, new[] { player.PlayerId }, null,
                    $"a organização mudou {player.Name} de time.", now, ctoken).ConfigureAwait(false);

            player.CurrentTeamId = toTeamId;

            var rosterEntries = await _dbContext.TeamRosters
                .Where(r => r.PlayerId == player.PlayerId)
                .ToListAsync(ctoken).ConfigureAwait(false);

            foreach (var entry in rosterEntries)
                if (entry.TeamId != toTeamId) _dbContext.TeamRosters.Remove(entry);

            if (!rosterEntries.Any(e => e.TeamId == toTeamId))
            {
                await _dbContext.TeamRosters.AddAsync(new TeamRoster { PlayerId = player.PlayerId, TeamId = toTeamId }, ctoken).ConfigureAwait(false);
            }

            var historyEntry = new TransferHistory
            {
                TransferId = Guid.NewGuid(),
                Type = TransferType.TeamTrade,
                PlayerId = player.PlayerId,
                FromTeamId = fromTeamId,
                ToTeamId = toTeamId,
                Amount = null,
                Notes = normalizedReason,
                PerformedBy = adminTokenGuid.ToString(),
                PerformedAtUtc = now,
                OldOverall = player.Overall,
                NewOverall = player.Overall
            };

            await _dbContext.TransferHistories.AddAsync(historyEntry, ctoken).ConfigureAwait(false);

            var logEntry = new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.MovePlayer,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { playerId, fromTeamId, toTeamId, reason = normalizedReason }, JsonOptions),
                CreatedAtUtc = now
            };

            await _dbContext.AdminActionsLogs.AddAsync(logEntry, ctoken).ConfigureAwait(false);
            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Tira um jogador do time (ele fica livre) e/ou coloca um jogador livre no lugar, de uma vez. Não mexe em caixa,
    /// overall nem nos limites da temporada.
    /// </summary>
    public async Task<string> TirarEColocarAsync(string adminToken, Guid teamId, Guid? saiPlayerId, int? entraPlayerId, string? reason, CancellationToken ct)
    {
        if (teamId == Guid.Empty) throw new ArgumentException("Selecione o time.", nameof(teamId));
        if (saiPlayerId is null && entraPlayerId is null) throw new ArgumentException("Escolha quem sai, quem entra ou os dois.");

        var adminTokenGuid = await EnsureValidAdminTokenAsync(adminToken, ct).ConfigureAwait(false);
        var normalizedReason = NormalizeReason(reason);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var mensagem = "";

        await RunInExecutionStrategyAsync(async ctoken =>
        {
            var timeNome = await _dbContext.Teams.Where(t => t.TeamId == teamId).Select(t => t.TeamName)
                .FirstOrDefaultAsync(ctoken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException("Time não encontrado.");

            Player? sai = null, entra = null;
            if (saiPlayerId is Guid saiId)
            {
                sai = await _dbContext.Players.Include(p => p.TeamRosters)
                    .FirstOrDefaultAsync(p => p.PlayerGuid == saiId, ctoken).ConfigureAwait(false)
                    ?? throw new KeyNotFoundException("O jogador que sai não foi encontrado.");
                if (!PlayerBelongsToTeam(sai, teamId))
                    throw new InvalidOperationException($"{sai.Name} não está no {timeNome}.");
            }
            if (entraPlayerId is int entraId)
            {
                entra = await _dbContext.Players.Include(p => p.TeamRosters)
                    .FirstOrDefaultAsync(p => p.PlayerId == entraId, ctoken).ConfigureAwait(false)
                    ?? throw new KeyNotFoundException("O jogador que entra não foi encontrado.");
                if (entra.InativoEm is not null)
                    throw new InvalidOperationException($"{entra.Name} está inativo: reative-o em Jogadores antes.");
                if (entra.AposentadoNaTemporada is not null)
                    throw new InvalidOperationException($"{entra.Name} está aposentado.");
                if (entra.CurrentTeamId is not null || entra.TeamRosters.Count > 0)
                    throw new InvalidOperationException($"{entra.Name} já está em um time. Use a aba Troca ou Mover.");
            }

            var ids = new[] { sai, entra }.OfType<Player>().Select(p => p.PlayerId).ToArray();
            await EnsureNotOnLoanAsync(ids, ctoken).ConfigureAwait(false);
            var noMercado = await _dbContext.MarketItems.AsNoTracking()
                .Where(i => ids.Contains(i.PlayerId) && i.Status == MarketItemStatus.Active)
                .Select(i => i.Player.Name).FirstOrDefaultAsync(ctoken).ConfigureAwait(false);
            if (noMercado is not null)
                throw new InvalidOperationException($"{noMercado} está no leilão. Tire-o do mercado antes.");

            if (entra is not null)
            {
                await TirarDaAcademiaAsync(entra, now, ctoken).ConfigureAwait(false);
                var elenco = await _dbContext.Players.CountAsync(p => p.CurrentTeamId == teamId, ctoken).ConfigureAwait(false);
                var maximo = await MaximoDeElencoAsync(ctoken).ConfigureAwait(false);
                if (sai is null && elenco + 1 > maximo)
                    throw new InvalidOperationException($"O {timeNome} passaria do limite de {maximo} jogadores. Escolha também quem sai.");
            }

            await PropostasPendentes.CancelarComJogadoresAsync(_dbContext, ids, null,
                "a organização mudou um jogador dela de time.", now, ctoken).ConfigureAwait(false);

            if (sai is not null)
            {
                sai.CurrentTeamId = null;
                _dbContext.TeamRosters.RemoveRange(sai.TeamRosters.ToList());
                _dbContext.TransferHistories.Add(Historico(sai, teamId, null));
            }
            if (entra is not null)
            {
                entra.CurrentTeamId = teamId;
                _dbContext.TeamRosters.Add(new TeamRoster { PlayerId = entra.PlayerId, TeamId = teamId });
                _dbContext.TransferHistories.Add(Historico(entra, null, teamId));
            }

            _dbContext.AdminActionsLogs.Add(new AdminActionsLog
            {
                ActionId = Guid.NewGuid(),
                ActionType = AdminActionType.TirarEColocarJogador,
                PerformedBy = adminTokenGuid.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { teamId, saiu = sai?.Name, entrou = entra?.Name, reason = normalizedReason }, JsonOptions),
                CreatedAtUtc = now
            });
            await _dbContext.SaveChangesAsync(ctoken).ConfigureAwait(false);

            mensagem = (sai, entra) switch
            {
                (not null, not null) => $"{timeNome}: saiu {sai.Name} (agora está livre) e entrou {entra.Name}.",
                (not null, null) => $"{sai.Name} saiu do {timeNome} e agora está livre.",
                _ => $"{entra!.Name} entrou no {timeNome}."
            };
        }, ct).ConfigureAwait(false);

        return mensagem;

        TransferHistory Historico(Player p, Guid? de, Guid? para) => new()
        {
            TransferId = Guid.NewGuid(),
            Type = TransferType.Organizacao,
            PlayerId = p.PlayerId,
            FromTeamId = de,
            ToTeamId = para,
            Notes = normalizedReason,
            PerformedBy = adminTokenGuid.ToString(),
            PerformedAtUtc = now,
            OldOverall = p.Overall,
            NewOverall = p.Overall
        };
    }

    /// <summary>
    /// Atleta de academia sai só por draft ou leilão (é o que paga a academia e registra a saída). Complemento sai à mão.
    /// </summary>
    private async Task TirarDaAcademiaAsync(Player player, DateTime now, CancellationToken ct)
    {
        var vinculo = await _dbContext.AcademiaVinculos
            .FirstOrDefaultAsync(v => v.PlayerId == player.PlayerId && v.SaidaEm == null, ct).ConfigureAwait(false);
        if (vinculo is null) return;
        if (!vinculo.Complemento)
            throw new InvalidOperationException(
                $"{player.Name} é atleta de academia: sai pelo draft ou pelo leilão. Para movê-lo à mão, tire-o da academia antes (Admin → Academias).");
        vinculo.SaidaEm = now;
        vinculo.MotivoSaida = "ADMIN";
    }

    private async Task<Guid> EnsureValidAdminTokenAsync(string adminToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(adminToken))
            throw new AdminForbiddenException("Token de administrador ausente.");

        var normalized = adminToken.Trim();

        // Tokens dedicados de administrador (mesma regra do AdminTokenAuthenticationHandler).
        var dedicated = await _dbContext.AdminPorTokenAsync(normalized, Fc25Draft.Core.Enums.AreaAdmin.Mercado, ct).ConfigureAwait(false);

        if (dedicated is not null)
            return dedicated.AdminTokenId;

        // Compatibilidade: treinador de um time marcado como administrador.
        var timeDoToken = await _dbContext.TimeIdPorTokenAsync(normalized, ct).ConfigureAwait(false);
        var team = await _dbContext.Teams
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TeamId == timeDoToken && t.IsAdmin, ct)
            .ConfigureAwait(false);

        if (team is null)
            throw new AdminForbiddenException("Token de administrador inválido.");

        return team.TeamId;
    }

    private static bool PlayerBelongsToTeam(Player player, Guid teamId)
    {
        if (player.CurrentTeamId == teamId)
        {
            return true;
        }

        if (player.TeamRosters is null)
        {
            return false;
        }

        return player.TeamRosters.Any(r => r.TeamId == teamId);
    }

    private static string? NormalizeReason(string? reason)
        => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    private Task RunInExecutionStrategyAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(ct);
            await work(ct);
            await tx.CommitAsync(ct);
        });
    }

    /// <summary>Emprestado só se mexe devolvendo o empréstimo primeiro (em /admin/negociacoes).</summary>
    private async Task EnsureNotOnLoanAsync(IEnumerable<int> playerIds, CancellationToken ct)
    {
        var ids = playerIds.Distinct().ToList();
        var emprestado = await _dbContext.Emprestimos.AsNoTracking()
            .Where(e => e.Status == EmprestimoStatus.Ativo && ids.Contains(e.PlayerId))
            .Select(e => e.Player.Name)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (emprestado is not null)
            throw new InvalidOperationException($"{emprestado} está emprestado. Encerre o empréstimo antes de movimentar o jogador.");
    }
}
