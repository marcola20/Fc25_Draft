namespace Fc25Draft.Core.Enums;

/// <summary>
/// As partes da administração que o principal libera, uma a uma, para um administrador restrito.
/// Só o cadastro de administradores fica de fora: é do principal. O nome vai gravado no banco: não renomear.
/// </summary>
public enum AreaAdmin
{
    Fotos,
    Academias,
    Album,
    Temporada,
    Mercado,
    Draft,
    Jogadores,
    Times,
    Sistema,
    /// <summary>Mostra e troca o token de todos os treinadores: quem tem isso entra como qualquer um deles.</summary>
    Treinadores,
}

public static class AreaAdminExtensions
{
    public static string Nome(this AreaAdmin area) => area switch
    {
        AreaAdmin.Fotos => "Fotos dos jogadores",
        AreaAdmin.Album => "Álbum",
        AreaAdmin.Temporada => "Temporada e Liga",
        _ => area.ToString(),
    };

    public static string Descricao(this AreaAdmin area) => area switch
    {
        AreaAdmin.Fotos => "trocar e remover a foto na ficha do jogador",
        AreaAdmin.Academias => "academias, sorteio, PD e treino da semana",
        AreaAdmin.Album => "lançar, pacotes e páginas especiais",
        AreaAdmin.Temporada => "liga, resultados, virada, prêmios, anúncios, bolão",
        AreaAdmin.Mercado => "negociações, ajuste de caixa, leilão, venda rápida e log",
        AreaAdmin.Draft => "controle do draft, loteria, expansão e pré-draft",
        AreaAdmin.Jogadores => "cadastrar, editar, importar e excluir jogadores",
        AreaAdmin.Times => "cadastrar, editar e excluir times",
        AreaAdmin.Sistema => "escalações, formações, configurações, abas e velocidade",
        AreaAdmin.Treinadores => "atenção: vê o token de todos os treinadores",
        _ => "",
    };
}
