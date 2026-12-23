namespace Fc25Draft.Core.Entities;

public class TransferOfferPlayer
{
    public Guid OfferId { get; set; }
    public int PlayerId { get; set; }
    public bool IsTarget { get; set; }

    /// <summary>Só na troca: vai por empréstimo (volta ao dono na virada) enquanto os outros vão em definitivo.</summary>
    public bool IsLoan { get; set; }

    public TransferOffer Offer { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
