using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

public interface IPricingService
{
    PricingResult Calculate(decimal positionWeight, int overall, int age);
    Task<PricingResult> CalculateForPositionAsync(string? positionCode, short? positionId, int age, int overall, CancellationToken ct);
    Task<PricingResult> CalculateForPlayerAsync(int playerId, CancellationToken ct);
    /// <summary>
    /// O mesmo de <see cref="CalculateForPlayerAsync"/> para vários jogadores de uma vez (elenco, todos os
    /// clubes), com duas consultas no total em vez de uma ou duas por jogador. Quem não existe ou não tem
    /// idade fica de fora do resultado.
    /// </summary>
    Task<IReadOnlyDictionary<int, PricingResult>> CalculateForPlayersAsync(IEnumerable<int> playerIds, CancellationToken ct);
    /// <summary>O preço com a variação da participação (+0,15 = 15% a mais), arredondado como os outros.</summary>
    PricingResult ComVariacao(PricingResult preco, decimal variacao);
    decimal RoundUp(decimal value, decimal step);
    decimal Round(decimal value, decimal step);
}

public record PricingResult(decimal BasePrice, decimal MinIncrement, decimal BuyNowPrice);
