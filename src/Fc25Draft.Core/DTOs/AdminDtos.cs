namespace Fc25Draft.Core.DTOs;

public record AdminAdjustBudgetRequestDto(Guid TeamId, decimal Delta, string? Reason);

public record AdminCancelMarketItemRequestDto(string? Reason);

public record AdminResetMarketBidsRequestDto(string? Reason);

public record AdminSellPlayersRequestDto(Guid FromTeamId, Guid ToTeamId, Guid[] PlayerIds, decimal Amount, string? Reason);

public record AdminSwapPlayersRequestDto(
    Guid TeamAId,
    Guid[] PlayersFromA,
    Guid TeamBId,
    Guid[] PlayersFromB,
    decimal CashAdjustFromAToB,
    string? Reason);

public record AdminMovePlayerRequestDto(Guid PlayerId, Guid ToTeamId, string? Reason);

/// <summary>Quem sai do time (fica livre) e quem entra (jogador livre). Um dos dois pode ficar vazio.</summary>
public record AdminTirarEColocarRequestDto(Guid TeamId, Guid? SaiPlayerId, int? EntraPlayerId, string? Reason);
