using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

/// <summary>Partidas encerradas de um time com escalação, números do PES e lances (GET /api/meu-time/partidas).</summary>
public interface IPartidasDoTimeService
{
    /// <param name="temporada">Só as partidas dessa temporada; nulo = todas.</param>
    Task<PartidasDoTimeDto?> DoTimeAsync(Guid timeId, int? temporada, CancellationToken ct);
}
