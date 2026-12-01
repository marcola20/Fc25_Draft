using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

/// <summary>Liga de base: vitrine do draft com os jovens sem clube, em times da Série B do PES.</summary>
public interface ILigaBaseService
{
    /// <summary>
    /// Recebe o sorteio do Editor PES: cria (ou reaproveita) os times da base, a liga de base da temporada e o
    /// elenco de cada time. Com a liga já começada só aceita os mesmos times (troca de elenco).
    /// </summary>
    Task<LigaBaseRespostaDto> DefinirAsync(LigaBaseRequest request, CancellationToken ct);

    /// <summary>Elencos da liga de base (um por time, titulares na ordem da formação e depois os reservas).</summary>
    Task<IReadOnlyList<LigaBaseElencoDto>> GetElencosAsync(Guid ligaId, CancellationToken ct);
}
