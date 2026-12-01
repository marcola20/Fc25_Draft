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

    /// <summary>A liga de base mais recente (maior temporada) com os elencos; null se ainda não há.</summary>
    Task<LigaBaseAtualDto?> GetAtualAsync(CancellationToken ct);

    /// <summary>
    /// Relatório de olheiro: para cada jogador que está num elenco da base, os números da liga de base mais recente
    /// dele (jogos encerrados). Quem nunca jogou a base não vem no dicionário. <paramref name="comJogos"/> traz a
    /// lista de jogos com o vídeo (página do jogador); sem ele, só o resumo (listas do draft).
    /// </summary>
    Task<IReadOnlyDictionary<int, LigaBaseOlheiroDto>> GetOlheiroAsync(
        IReadOnlyCollection<int> playerIds, bool comJogos, CancellationToken ct);
}
