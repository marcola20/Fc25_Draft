namespace Fc25Draft.Core.Enums;

/// <summary>Divisão de uma Liga de pontos corridos. Copa e Supercopa não têm divisão.</summary>
public enum Divisao
{
    SerieA = 1,
    SerieB = 2,

    /// <summary>
    /// Liga de base: vitrine do draft, com os jovens sem clube em times da Série B do PES (<see cref="Entities.Team.EhBase"/>).
    /// Não sobe nem desce, não paga nada e não entra em bolão, pacotes, prêmios, ídolos etc.
    /// </summary>
    Base = 3
}
