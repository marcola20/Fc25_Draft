using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

/// <summary>
/// Rodada em andamento no PES: tira o retrato da escalação ativa dos times da rodada e faz esse retrato valer
/// para o jogo até ele ser encerrado (liberado). Ver <c>EscalacaoTravada</c>.
/// </summary>
public interface ITravaEscalacaoService
{
    /// <summary>Rodadas em andamento. Apaga antes as linhas de jogos já encerrados (e a rodada que acabou).</summary>
    Task<IReadOnlyList<RodadaTravadaDto>> RodadasTravadasAsync(CancellationToken ct);

    /// <summary>Rodadas com jogo ainda não encerrado, na ordem do calendário, para escolher qual travar.</summary>
    Task<IReadOnlyList<RodadaParaTravarDto>> RodadasParaTravarAsync(CancellationToken ct);

    /// <summary>
    /// Marca a rodada como em andamento: retrato da escalação ativa de agora de cada time com jogo aberto nela, mesmo que
    /// ele esteja travado em outra. Ela passa a ser a rodada que o Editor PES recebe.
    /// </summary>
    Task<RodadaTravadaDto> TravarAsync(Guid rodadaId, CancellationToken ct);

    /// <summary>Troca a rodada que o Editor PES recebe (entre as já marcadas), sem mexer nos retratos.</summary>
    Task GravarAsync(Guid rodadaId, CancellationToken ct);

    /// <summary>Desmarca: os times voltam a valer com a escalação ativa de agora.</summary>
    Task DestravarAsync(Guid rodadaId, CancellationToken ct);

    /// <summary>
    /// Times cujo retrato foi salvo depois da última escalação que o Editor PES pôs no jogo (a "vista"): acontece
    /// quando a rodada começou a ser gravada antes de ser marcada.
    /// </summary>
    Task<IReadOnlyList<RetratoDepoisDoJogoDto>> RetratosDepoisDoJogoAsync(CancellationToken ct);

    /// <summary>
    /// Troca o retrato do time nessa rodada pela última escalação vista (a que está no jogo). A escalação ativa do
    /// time não muda.
    /// </summary>
    Task UsarADoJogoAsync(Guid rodadaId, Guid timeId, CancellationToken ct);

    /// <summary>Trava mais recente do time (para o aviso na tela de escalação), ou nulo.</summary>
    Task<TravaDoTimeDto?> TravaDoTimeAsync(Guid timeId, CancellationToken ct);
}
