using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

public class PricingService : IPricingService
{
    private readonly DraftDbContext _dbContext;
    private readonly IParticipacaoService? _participacao;
    private PricingConfig? _config;

    public PricingService(DraftDbContext dbContext, IParticipacaoService? participacao = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _participacao = participacao;
    }

    // Config de precificação (editável em /admin/configuracoes). Carregada uma vez por instância;
    // se ainda não houver linha no banco, usa os padrões (comportamento anterior).
    private PricingConfig Config => _config ??=
        _dbContext.PricingConfigs.AsNoTracking().FirstOrDefault() ?? PricingConfig.Default();

    public PricingResult Calculate(decimal positionWeight, int overall, int age)
    {
        if (overall <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(overall));
        }

        if (age <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(age));
        }

        if (positionWeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(positionWeight));
        }

        var cfg = Config;
        var overFactor = Math.Pow((double)cfg.OverallBase, overall - cfg.OverallPivot);
        var ageFactor = cfg.AgeFactor(age);

        var rawBasePrice = positionWeight * (decimal)overFactor * ageFactor * cfg.BaseScale;
        var normalizedBasePrice = Round(rawBasePrice, cfg.MinIncrementStep);

        var minIncrementBase = normalizedBasePrice * cfg.MinIncrementRate;
        var minIncrement = RoundUp(minIncrementBase, cfg.MinIncrementStep);

        var buyNowBase = normalizedBasePrice * cfg.BuyNowFactor;
        var buyNow = Round(buyNowBase, cfg.MinIncrementStep);

        return new PricingResult(normalizedBasePrice, minIncrement, buyNow);
    }

    public Task<PricingResult> CalculateForPositionAsync(string? positionCode, short? positionId, int age, int overall, CancellationToken ct)
    {
        if (!positionId.HasValue && string.IsNullOrWhiteSpace(positionCode))
        {
            throw new ArgumentException("Informe o identificador ou código da posição.");
        }

        var weight = positionId.HasValue
            ? MarketWeightResolver.GetByPositionId(positionId.Value)
            : MarketWeightResolver.GetByCode(positionCode!);

        return Task.FromResult(Calculate(weight, overall, age));
    }

    public async Task<PricingResult> CalculateForPlayerAsync(int playerId, CancellationToken ct)
    {
        var player = await _dbContext.Players
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlayerId == playerId, ct)
            .ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Jogador {playerId} não encontrado.");

        if (!player.Age.HasValue)
        {
            throw new InvalidOperationException($"Jogador {player.Name} não possui idade cadastrada.");
        }

        var weight = MarketWeightResolver.GetByPositionId(player.PositionId);
        var preco = Calculate(weight, player.Overall, player.Age.Value);

        // Com clube, quanto ele joga mexe no valor (regra de participação).
        var variacao = await VariacaoPorParticipacaoAsync(player.PlayerId, ct).ConfigureAwait(false);
        return variacao == 0m ? preco : ComVariacao(preco, variacao);
    }

    public async Task<IReadOnlyDictionary<int, PricingResult>> CalculateForPlayersAsync(IEnumerable<int> playerIds, CancellationToken ct)
    {
        var ids = playerIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, PricingResult>();

        var jogadores = await _dbContext.Players.AsNoTracking()
            .Where(p => ids.Contains(p.PlayerId))
            .Select(p => new { p.PlayerId, p.PositionId, p.Overall, p.Age })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Participação: a conta de todos já vem pronta (guardada por um minuto); só falta conferir, de uma vez,
        // quem ainda está no clube daquela conta, como faz o cálculo de um jogador.
        var participacoes = _participacao is null
            ? new Dictionary<int, Fc25Draft.Core.Utilities.ParticipacaoJogador>()
            : await _participacao.GetTodosAsync(ct).ConfigureAwait(false);
        var comVariacao = ids.Where(id => participacoes.TryGetValue(id, out var p) && p.Variacao != 0m).ToList();
        var noElenco = comVariacao.Count == 0
            ? new HashSet<(int, Guid)>()
            : (await _dbContext.TeamRosters.AsNoTracking()
                .Where(r => comVariacao.Contains(r.PlayerId))
                .Select(r => new { r.PlayerId, r.TeamId })
                .ToListAsync(ct)
                .ConfigureAwait(false))
                .Select(r => (r.PlayerId, r.TeamId))
                .ToHashSet();

        var precos = new Dictionary<int, PricingResult>(jogadores.Count);
        foreach (var j in jogadores)
        {
            if (!j.Age.HasValue) continue;
            try
            {
                var preco = Calculate(MarketWeightResolver.GetByPositionId(j.PositionId), j.Overall, j.Age.Value);
                var variacao = participacoes.TryGetValue(j.PlayerId, out var p) && p.Variacao != 0m
                               && noElenco.Contains((j.PlayerId, p.TimeId))
                    ? p.Variacao
                    : 0m;
                precos[j.PlayerId] = variacao == 0m ? preco : ComVariacao(preco, variacao);
            }
            catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
            {
                // Overall, idade ou posição inválidos: o cálculo de um jogador também falharia; fica de fora.
            }
        }

        return precos;
    }

    /// <summary>Variação da participação no clube atual; 0 para quem não tem clube.</summary>
    private async Task<decimal> VariacaoPorParticipacaoAsync(int playerId, CancellationToken ct)
    {
        if (_participacao is null) return 0m;

        var participacao = await _participacao.GetAsync(playerId, ct).ConfigureAwait(false);
        if (participacao is null || participacao.Variacao == 0m) return 0m;

        // A conta fica guardada por um minuto: confere se ele ainda está no mesmo clube.
        var noClube = await _dbContext.TeamRosters.AsNoTracking()
            .AnyAsync(r => r.PlayerId == playerId && r.TeamId == participacao.TimeId, ct)
            .ConfigureAwait(false);
        return noClube ? participacao.Variacao : 0m;
    }

    public PricingResult ComVariacao(PricingResult preco, decimal variacao)
    {
        var cfg = Config;
        var basePrice = Round(preco.BasePrice * (1 + variacao), cfg.MinIncrementStep);
        return new PricingResult(
            basePrice,
            RoundUp(basePrice * cfg.MinIncrementRate, cfg.MinIncrementStep),
            Round(basePrice * cfg.BuyNowFactor, cfg.MinIncrementStep));
    }

    public decimal RoundUp(decimal value, decimal step)
    {
        if (step <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(step));
        }

        if (value <= 0)
        {
            return step;
        }

        var quotient = decimal.Divide(value, step);
        var rounded = Math.Ceiling(quotient);
        return rounded * step;
    }

    public decimal Round(decimal value, decimal step)
    {
        if (step <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(step));
        }

        if (value <= 0)
        {
            return step;
        }

        var quotient = decimal.Divide(value, step);
        var rounded = Math.Round(quotient, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            rounded = 1;
        }

        return rounded * step;
    }
}
