namespace Fc25Draft.Core.Enums;

/// <summary>
/// As partes da administração que o principal pode liberar para um administrador restrito.
/// O que não está aqui (mercado, draft, sistema) é só de quem tem acesso total.
/// </summary>
public enum AreaAdmin
{
    /// <summary>Trocar e remover a foto dos jogadores.</summary>
    Fotos,
    /// <summary>O grupo "Admin · Academias" e a gestão das academias na Minha Academia.</summary>
    Academias,
    /// <summary>O grupo "Admin · Álbum".</summary>
    Album,
    /// <summary>O grupo "Admin · Temporada".</summary>
    Temporada,
}

public static class AreaAdminExtensions
{
    public static string Nome(this AreaAdmin area) => area switch
    {
        AreaAdmin.Fotos => "Fotos dos jogadores",
        AreaAdmin.Album => "Álbum",
        _ => area.ToString(),
    };
}
