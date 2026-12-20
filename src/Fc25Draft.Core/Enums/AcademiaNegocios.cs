namespace Fc25Draft.Core.Enums;

/// <summary>Compra facilitada (sócio leva um atleta da própria academia pagando 50% e cumprindo metas).</summary>
public enum StatusCompraFacilitada
{
    /// <summary>Pedida; espera o outro sócio aceitar.</summary>
    Pendente = 1,
    Recusada = 2,
    Cancelada = 3,
    /// <summary>Feita: o jogador está no clube e as metas correm na temporada seguinte.</summary>
    Ativa = 4,
    /// <summary>Metas cumpridas: não paga o resto.</summary>
    Cumprida = 5,
    /// <summary>Metas não cumpridas (ou vendido antes): pagou os outros 50% como multa.</summary>
    Multada = 6
}

/// <summary>Proposta de um clube de fora para comprar um atleta de academia.</summary>
public enum StatusPropostaAcademia
{
    /// <summary>Espera os sócios aceitarem.</summary>
    Pendente = 1,
    Aceita = 2,
    Recusada = 3,
    Cancelada = 4
}

/// <summary>Faixa do potencial que define a exigência das metas da compra facilitada: Baixa até 84, Média 85–89, Alta 90+.</summary>
public enum FaixaPotencial
{
    Baixa = 1,
    Media = 2,
    Alta = 3
}
