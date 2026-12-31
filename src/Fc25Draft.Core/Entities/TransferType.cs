namespace Fc25Draft.Core.Entities;

public enum TransferType
{
    None = 0,
    MarketAuction = 1,
    TeamSale = 2,
    TeamTrade = 3,
    QuickSell = 4,
    ExpansionDraft = 5,
    Loan = 6,
    LoanReturn = 7,
    LoanPurchase = 8,
    /// <summary>Saiu do clube porque se aposentou (sem destino).</summary>
    Aposentadoria = 9,
    /// <summary>A organização tirou do time (sem destino) ou colocou um jogador livre nele (sem origem).</summary>
    Organizacao = 10
}
