namespace Fc25Draft.Core.Entities;

/// <summary>
/// Rodada em andamento (sendo gravada no PES): retrato da escalação ativa de um time, tirado quando o admin
/// marcou a rodada. Enquanto a partida do time nessa rodada não for encerrada (o admin libera o resultado),
/// é este retrato que conta para o jogo: o Editor PES põe ele no save e o retrato da partida sai dele.
/// O que o time mudar na escalação nesse meio-tempo vale para a próxima rodada marcada: cada rodada tem o seu retrato,
/// mesmo com outra ainda por liberar. Destravar a rodada apaga as linhas.
/// </summary>
public class EscalacaoTravada
{
    public Guid Id { get; set; }
    public Guid RodadaId { get; set; }
    public Guid PartidaId { get; set; }
    public Guid TimeId { get; set; }

    /// <summary>JSON de <c>RetratoEscalacao</c>. Nulo: o time não tinha escalação ativa quando travou.</summary>
    public string? Retrato { get; set; }

    public DateTime TravadaEm { get; set; }

    /// <summary>
    /// Quando o admin pôs esta rodada para gravar. Com o time travado em duas rodadas, o Editor PES recebe o retrato
    /// da mais recente. Nulo (linhas antigas): conta <see cref="TravadaEm"/>.
    /// </summary>
    public DateTime? GravandoDesde { get; set; }

    public LigaRodada Rodada { get; set; } = null!;
    public LigaPartida Partida { get; set; } = null!;
    public Team Time { get; set; } = null!;
}
