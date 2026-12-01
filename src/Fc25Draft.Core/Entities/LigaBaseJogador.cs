namespace Fc25Draft.Core.Entities;

/// <summary>
/// Elenco de um time na liga de base, como o Editor PES montou no jogo. O jogador continua SEM CLUBE no site
/// (vai ao draft); esta linha só diz por quem ele joga a liga de base — é o que a importação do PES usa para
/// achar quem marcou. Quem assina com um clube do site continua aqui (o histórico da base não some).
/// </summary>
public class LigaBaseJogador
{
    public Guid Id { get; set; }
    public Guid LigaId { get; set; }
    public Guid TimeId { get; set; }
    public int PlayerId { get; set; }

    /// <summary>Posição da vaga no PES ("GK", "CB", "LMF"…); reserva = "RES".</summary>
    public string Papel { get; set; } = null!;

    /// <summary>Ordem no elenco do jogo: 0–10 titulares na ordem da formação, depois os reservas.</summary>
    public int Ordem { get; set; }

    public bool Titular { get; set; }

    public Liga Liga { get; set; } = null!;
    public Team Time { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}
