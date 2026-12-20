using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

/// <summary>Proteção no draft, compra facilitada (sócio) e compra por proposta (clube de fora) — 19/12/2026.</summary>
public interface IAcademiaNegociosService
{
    Task<AcademiaNegociosDto> PainelAsync(Guid academiaId, string? token, bool admin, CancellationToken ct);

    /// <summary>O sócio propõe a lista de protegidos (na dupla o outro confirma; sozinho ou admin, vale na hora).</summary>
    Task<string> SalvarProtecaoAsync(Guid academiaId, string? token, bool admin, IReadOnlyList<int> playerIds, CancellationToken ct);
    Task<string> ResponderProtecaoAsync(Guid academiaId, string? token, bool aceita, CancellationToken ct);

    Task<string> PedirCompraFacilitadaAsync(Guid academiaId, string? token, int playerId, CancellationToken ct);
    Task<string> ResponderCompraFacilitadaAsync(Guid compraId, string? token, bool aceita, CancellationToken ct);
    Task<string> CancelarCompraFacilitadaAsync(Guid compraId, string? token, bool admin, CancellationToken ct);

    Task<AcademiaPropostaInfoDto?> InfoPropostaAsync(int playerId, string? token, CancellationToken ct);
    Task<string> FazerPropostaAsync(int playerId, string? token, decimal valor, CancellationToken ct);
    Task<string> CancelarPropostaAsync(Guid propostaId, string? token, bool admin, CancellationToken ct);
    Task<string> ResponderPropostaAsync(Guid propostaId, string? token, bool aceita, CancellationToken ct);

    /// <summary>Propostas pendentes por academia sem dono (quem responde é a CBFV), para o aviso no admin.</summary>
    Task<IReadOnlyDictionary<Guid, int>> PropostasParaACbfvAsync(CancellationToken ct);
}
