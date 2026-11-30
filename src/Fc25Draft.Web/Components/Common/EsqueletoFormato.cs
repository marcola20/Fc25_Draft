namespace Fc25Draft.Web.Components.Common;

/// <summary>Desenho do <see cref="Esqueleto"/>, perto do que a tela vai mostrar.</summary>
public enum EsqueletoFormato
{
    /// <summary>Subtítulo, três números e dois cartões: tela de painel (é o da carga inicial do layout).</summary>
    Pagina,

    /// <summary>Subtítulo e uma tabela (classificação, ranking, histórico).</summary>
    Tabela,

    /// <summary>Subtítulo e itens com foto e duas linhas (notícias, treinadores).</summary>
    Lista,

    /// <summary>Topo com foto grande e nome, faixa de abas e um cartão (jogador, time).</summary>
    Perfil,

    /// <summary>Só linhas, sem subtítulo: conteúdo de uma aba dentro de uma página.</summary>
    Aba
}
