using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.Interfaces;

/// <summary>Entrevista coletiva depois dos jogos: perguntas, respostas, frase da rodada e o banco de perguntas.</summary>
public interface IColetivaService
{
    /// <summary>Abre as coletivas dos jogos que acabaram e apura as votações vencidas. Retorna quantas abriu.</summary>
    Task<int> ProcessarAsync(CancellationToken ct);

    Task<ColetivaPaginaDto> PaginaAsync(string? token, CancellationToken ct);

    /// <summary>As coletivas que o clube do token ainda pode responder.</summary>
    Task<IReadOnlyList<ColetivaDto>> PendentesAsync(string? token, CancellationToken ct);

    /// <summary>O que os dois lados disseram depois do jogo (só respondidas).</summary>
    Task<IReadOnlyList<ColetivaDto>> DaPartidaAsync(Guid partidaId, CancellationToken ct);

    /// <summary>Responde todas as perguntas de uma vez. Retorna quanto a confiança da diretoria sobe.</summary>
    Task<int> ResponderAsync(string? token, Guid coletivaId, IReadOnlyDictionary<Guid, string> respostas, CancellationToken ct);

    /// <summary>Vota (ou troca o voto) na frase da rodada.</summary>
    Task VotarAsync(string? token, Guid itemId, CancellationToken ct);

    Task<IReadOnlyList<PlantaoNoticiaDto>> GetNoticiasAsync(CancellationToken ct);

    // ── Admin ──

    Task<ColetivaAdminDto> AdminAsync(CancellationToken ct);
    Task SalvarConfigAsync(bool ativa, int moral, int horas, CancellationToken ct);
    Task SalvarPerguntaAsync(Guid? perguntaId, SituacaoColetiva situacao, string? texto, IReadOnlyList<string> respostas, bool ativa, CancellationToken ct);
    Task ExcluirPerguntaAsync(Guid perguntaId, CancellationToken ct);

    /// <summary>Tira uma resposta do ar (ou devolve). A moral de quem respondeu não muda.</summary>
    Task OcultarAsync(Guid itemId, bool oculta, CancellationToken ct);
}
