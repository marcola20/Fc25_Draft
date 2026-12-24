namespace Fc25Draft.Core.Entities;

/// <summary>
/// Limites de transferências/mercado, editáveis em /admin/configuracoes (linha única).
/// </summary>
public class TransferConfig
{
    public int Id { get; set; } // singleton, sempre 1

    /// <summary>Máximo de vendas rápidas (quick sell) por temporada.</summary>
    public int MaxQuickSellPerWindow { get; set; }

    /// <summary>Máximo de transferências por temporada (por time).</summary>
    public int MaxTransfers { get; set; }

    /// <summary>Máximo de jogadores que um time pode pegar emprestado por temporada.</summary>
    public int MaxLoans { get; set; }

    /// <summary>Quantidade mínima de jogadores que um elenco deve manter.</summary>
    public int MinRosterSize { get; set; }

    /// <summary>Quantidade máxima de jogadores no elenco (propostas, lista de transferências, leilão e admin).</summary>
    public int MaxRosterSize { get; set; } = 23;

    /// <summary>Quando true, ninguém pode fazer venda rápida (o admin libera em /admin/configuracoes).</summary>
    public bool QuickSellBloqueado { get; set; } = true;

    /// <summary>
    /// Quando true, a janela está fechada: ninguém manda, aceita nem contraoferta proposta,
    /// compra ou anuncia jogador na lista de transferências.
    /// </summary>
    public bool MercadoFechado { get; set; }

    /// <summary>
    /// O draft é de jovens: idade máxima de quem entra no próximo draft (padrão de cada draft gerado). Jogador livre
    /// com até essa idade fica reservado para o draft e não vai para o leilão. Nulo = draft de qualquer idade.
    /// </summary>
    public int? IdadeMaximaDraft { get; set; } = 23;

    /// <summary>
    /// Os jogos que levam o insatisfeito a pedir para sair contam a partir daqui (a regra entrou no ar; a virada
    /// recomeça a contagem). Nulo = ninguém pede para sair.
    /// </summary>
    public DateTime? PedidoDeSaidaDesde { get; set; }

    /// <summary>
    /// O papel no elenco (titular, disputa, rotação, promessa) vale a partir daqui: a virada que ligou a regra.
    /// Nulo = a regra antiga do insatisfeito (overall perto da média do XI).
    /// </summary>
    public DateTime? PapelNoElencoDesde { get; set; }

    /// <summary>Quanto o clube do vencedor de um clássico entre treinadores rivais recebe. 0 = clássico sem prêmio.</summary>
    public decimal PremioClassico { get; set; } = 3_000_000m;

    public DateTime AtualizadoEm { get; set; }

    /// <summary>Mínimo de elenco que vale para o time: o temporário dele, se houver, senão o geral.</summary>
    public int MinRosterSizeFor(Team team) => team.MinRosterSizeOverride ?? MinRosterSize;

    /// <summary>Limite de vendas rápidas que vale para o time: o individual dele, se houver, senão o geral.</summary>
    public int MaxQuickSellFor(Team team) => team.QuickSellLimitOverride ?? MaxQuickSellPerWindow;

    /// <summary>Limite de transferências que vale para o time: o individual dele, se houver, senão o geral.</summary>
    public int MaxTransfersFor(Team team) => team.TransferLimitOverride ?? MaxTransfers;

    /// <summary>Valores padrão (equivalentes ao comportamento anterior, hardcoded).</summary>
    public static TransferConfig Default() => new()
    {
        Id = 1,
        MaxQuickSellPerWindow = 5,
        MaxTransfers = 5,
        MaxLoans = 3,
        MinRosterSize = 14,
        MaxRosterSize = 23,
        QuickSellBloqueado = true,
        IdadeMaximaDraft = 23
    };
}
