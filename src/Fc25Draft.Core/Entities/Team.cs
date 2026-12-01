namespace Fc25Draft.Core.Entities;

public class Team
{
    public Guid TeamId { get; set; }
    public string TeamName { get; set; } = null!;
    public string? OwnerName { get; set; }
    public string? AuxiliarName { get; set; }
    public decimal Budget { get; set; }
    public decimal BudgetBlocked { get; set; }
    public int QuickSellCount { get; set; }
    public int TransferCount { get; set; }

    /// <summary>Empréstimos que o time pegou na janela; tem limite próprio, separado das transferências.</summary>
    public int LoanCount { get; set; }
    public bool IsAdmin { get; set; }

    /// <summary>
    /// Time da liga de base (Série B do PES): sem dono, sem elenco no site e sem caixa. Só existe para as partidas
    /// da liga de base; fica fora das listas de times, do mercado, do draft e de tudo que paga ou premia.
    /// </summary>
    public bool EhBase { get; set; }

    /// <summary>
    /// Mínimo de elenco temporário só deste time (ex.: perdeu jogadores no draft de expansão).
    /// Nulo usa <see cref="TransferConfig.MinRosterSize"/>.
    /// </summary>
    public int? MinRosterSizeOverride { get; set; }

    /// <summary>
    /// Limite de vendas rápidas só deste time (ex.: time novo que entra com menos).
    /// Nulo usa <see cref="TransferConfig.MaxQuickSellPerWindow"/>.
    /// </summary>
    public int? QuickSellLimitOverride { get; set; }

    /// <summary>
    /// Limite de transferências só deste time.
    /// Nulo usa <see cref="TransferConfig.MaxTransfers"/>.
    /// </summary>
    public int? TransferLimitOverride { get; set; }

    /// <summary>Quando o time teve a conversa que rebaixa o papel de um jogador (uma por temporada; a virada limpa).</summary>
    public DateTime? ConversaEm { get; set; }

    public ICollection<TeamRoster> Roster { get; set; } = new List<TeamRoster>();
    public ICollection<DraftPick> DraftPicks { get; set; } = new List<DraftPick>();
    public ICollection<MarketBid> MarketBids { get; set; } = new List<MarketBid>();
    public ICollection<MarketItem> LeadingMarketItems { get; set; } = new List<MarketItem>();
    public ICollection<MarketItem> WonMarketItems { get; set; } = new List<MarketItem>();
    public ICollection<TeamLineup> Lineups { get; set; } = new List<TeamLineup>();
}
