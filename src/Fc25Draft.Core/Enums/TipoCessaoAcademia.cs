namespace Fc25Draft.Core.Enums;

/// <summary>Sobe e desce entre o clube de um sócio e o time da base da academia (ver <see cref="Entities.AcademiaCessao"/>).</summary>
public enum TipoCessaoAcademia
{
    /// <summary>Jogador do clube (até 23 anos, overall até 84) joga a Liga de Base pela academia; continua do clube.</summary>
    Descida = 1,

    /// <summary>Atleta da academia joga pelo clube do sócio (qualquer competição); continua da academia.</summary>
    Subida = 2
}
