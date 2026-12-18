using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

/// <summary>
/// Distribuição dos atletas sem clube (15–23) pelas academias: ranking (potencial + Liga de Base), níveis pelas cotas,
/// sorteio gravado (mostrado ao vivo) e, por fim, os vínculos. Ranking e cotas mudam até o sorteio; o sorteio se desfaz até aplicar.
/// </summary>
public interface IAcademiaDistribuicaoService
{
    /// <summary>Temporada da distribuição: a atual ou, entre temporadas, a da última Liga de Base.</summary>
    Task<int?> TemporadaAsync(CancellationToken ct);

    Task<AcademiaDistribuicaoDto?> ObterAsync(int temporada, CancellationToken ct);

    /// <summary>Cria (com as cotas de partida) ou relê potencial, jogos e médias; mantém ajustes, níveis fixos e exclusões.</summary>
    Task<AcademiaDistribuicaoDto> AtualizarDadosAsync(int temporada, CancellationToken ct);

    Task SalvarFormulaAsync(int temporada, decimal mediaReferencia, decimal peso, decimal limite, int jogosMinimos, CancellationToken ct);

    Task SalvarCotasAsync(int temporada, IReadOnlyCollection<AcademiaDistribuicaoCotaDto> cotas, CancellationToken ct);

    Task AjustarAtletaAsync(int temporada, int playerId, decimal ajuste, NivelAtleta? nivelFixo, bool excluido, CancellationToken ct);

    /// <summary>Sorteia e grava a academia de cada um (ainda não vira vínculo).</summary>
    Task<AcademiaDistribuicaoDto> SortearAsync(int temporada, CancellationToken ct);

    /// <summary>Volta para o rascunho (só antes de aplicar).</summary>
    Task DesfazerSorteioAsync(int temporada, CancellationToken ct);

    /// <summary>Lota cada sorteado na academia dele (fecha o vínculo de antes, se era outra). Retorna o resumo.</summary>
    Task<string> AplicarAsync(int temporada, CancellationToken ct);

    /// <summary>
    /// Depois de aplicar: sorteia complementos (24–27, 24–25 primeiro; sem clube, sem academia) para cobrir o que falta de cada setor,
    /// até 4 por time. Só preenche o que ainda falta, então pode rodar de novo. Retorna o resumo.
    /// </summary>
    Task<string> SortearComplementosAsync(int temporada, CancellationToken ct);

    /// <summary>Tira todos os complementos das academias (para sortear de novo). Retorna quantos saíram.</summary>
    Task<int> TirarComplementosAsync(int temporada, CancellationToken ct);
}
