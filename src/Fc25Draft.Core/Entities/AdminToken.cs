using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Entities;

public class AdminToken
{
    public Guid AdminTokenId { get; set; }
    public string Token { get; set; } = null!;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? LastUsedAtUtc { get; set; }
    public DateTime? DeactivatedAtUtc { get; set; }

    /// <summary>
    /// O dono da liga. Só ele cadastra, edita e exclui os outros administradores,
    /// e não pode ser desativado nem excluído.
    /// </summary>
    public bool IsPrincipal { get; set; }

    /// <summary>
    /// A pessoa por trás do token de administrador. Serve para o admin participar das coisas
    /// que são por pessoa, como o bolão, sem precisar sair e entrar com outro token.
    /// </summary>
    public Guid? TreinadorId { get; set; }

    public Treinador? Treinador { get; set; }

    /// <summary>
    /// Nulo: acesso total. Senão, administrador restrito: só as áreas daqui (nomes de <see cref="AreaAdmin"/>
    /// separados por vírgula). O principal é sempre total.
    /// </summary>
    public string? Areas { get; set; }

    public bool AcessoTotal() => Areas is null;

    public bool Pode(AreaAdmin area) => AcessoTotal() || ListarAreas().Contains(area);

    /// <summary>As áreas liberadas do administrador restrito (vazio para quem tem acesso total).</summary>
    public IReadOnlyList<AreaAdmin> ListarAreas() =>
        (Areas ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(a => Enum.TryParse<AreaAdmin>(a, out var area) ? area : (AreaAdmin?)null)
            .OfType<AreaAdmin>()
            .ToList();
}
