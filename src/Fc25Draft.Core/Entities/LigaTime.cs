namespace Fc25Draft.Core.Entities;

/// <summary>
/// Time inscrito numa Liga (pontos corridos). Para a Copa, a inscrição é feita via <see cref="LigaGrupoTime"/>.
/// </summary>
public class LigaTime
{
    public Guid Id { get; set; }
    public Guid LigaId { get; set; }
    public Guid TimeId { get; set; }

    /// <summary>Formação do time no PES (liga de base: "4-4-2", "4-3-3", "4-1-2-1-2"). Nulo nas outras.</summary>
    public string? Formacao { get; set; }

    public Liga Liga { get; set; } = null!;
    public Team Time { get; set; } = null!;
}
