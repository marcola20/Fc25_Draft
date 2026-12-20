namespace Fc25Draft.Core.Entities;

/// <summary>
/// Pedaço de um texto do site (regulamento, manual, anúncio) que o chat de dúvidas usa para responder.
/// Guardado com o "sentido" (embedding) calculado uma vez só: muda o texto, muda o hash, e o trecho é refeito.
/// </summary>
public class ChatTrecho
{
    public Guid ChatTrechoId { get; set; }

    /// <summary>De onde veio: "regulamento:2011", "manual", "anuncio:{id}:site", "anuncio:{id}:explicacao".</summary>
    public string Fonte { get; set; } = null!;

    /// <summary>Nome da fonte para mostrar ("Anúncio: Academias").</summary>
    public string Titulo { get; set; } = null!;

    /// <summary>Página onde a pessoa confere ("/regulamento", "/anuncios/{id}").</summary>
    public string Link { get; set; } = null!;

    /// <summary>Data do texto: quando dois textos se contradizem, vale o mais novo.</summary>
    public DateTime Data { get; set; }

    public int Ordem { get; set; }
    public string Texto { get; set; } = null!;

    /// <summary>Hash do texto (com título e fonte): é por ele que a resposta guardada sabe se ficou velha.</summary>
    public string Hash { get; set; } = null!;

    /// <summary>Sentido do trecho; nulo enquanto o Gemini não calculou (sem chave, limite, fora do ar).</summary>
    public float[]? Vetor { get; set; }

    public DateTime CriadoEm { get; set; }
}

public enum ChatRespostaSituacao
{
    /// <summary>Em uso: pergunta parecida sai daqui.</summary>
    Ativa = 0,

    /// <summary>Um texto que ela usava mudou ou saiu do site: não é mais usada e foi para a fila.</summary>
    Velha = 1,

    /// <summary>Alguém deu 👎: não é mais usada e foi para a fila.</summary>
    Contestada = 2,

    /// <summary>Tirada pelo admin.</summary>
    Removida = 3
}

public enum ChatRespostaOrigem
{
    Gemini = 0,
    /// <summary>Escrita pela fila (Claude Code, a pedido do admin).</summary>
    Fila = 1,
    Admin = 2
}

/// <summary>Resposta guardada: escrita uma vez (Gemini, fila ou admin) e reaproveitada nas perguntas parecidas.</summary>
public class ChatResposta
{
    public Guid ChatRespostaId { get; set; }

    /// <summary>A pergunta como foi feita na primeira vez.</summary>
    public string Pergunta { get; set; } = null!;

    /// <summary>A pergunta sem acento, minúscula e sem pontuação, para achar a repetida sem gastar nada.</summary>
    public string PerguntaNormalizada { get; set; } = null!;

    public string Resposta { get; set; } = null!;

    /// <summary>Sentido da pergunta (nulo se o Gemini não calculou: aí só a pergunta idêntica acha).</summary>
    public float[]? Vetor { get; set; }

    /// <summary>Hashes dos trechos que ela usou, separados por vírgula. Sumiu um da base, a resposta fica velha.</summary>
    public string TrechosUsados { get; set; } = "";

    /// <summary>Fontes para mostrar: "Título|link" por linha.</summary>
    public string Fontes { get; set; } = "";

    public ChatRespostaOrigem Origem { get; set; }
    public ChatRespostaSituacao Situacao { get; set; }

    /// <summary>Quantas vezes saiu da memória.</summary>
    public int Usos { get; set; }
    public int Positivos { get; set; }
    public int Negativos { get; set; }

    public DateTime CriadoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }
}

public enum ChatPerguntaSituacao
{
    /// <summary>Respondida na hora (memória, Gemini ou consulta ao vivo).</summary>
    Respondida = 0,

    /// <summary>Na fila, esperando resposta.</summary>
    NaFila = 1,

    /// <summary>Saiu da fila com resposta.</summary>
    RespondidaPelaFila = 2,

    /// <summary>O admin tirou da fila sem responder.</summary>
    Descartada = 3
}

public enum ChatMotivoDaFila
{
    Nenhum = 0,
    /// <summary>Gemini sem chave, sem limite ou fora do ar.</summary>
    SemIA = 1,
    /// <summary>Os textos do site não tinham a resposta.</summary>
    SemResposta = 2,
    /// <summary>Alguém deu 👎.</summary>
    Negativo = 3,
    /// <summary>Um texto que a resposta guardada usava mudou.</summary>
    TextoMudou = 4
}

/// <summary>Cada pergunta feita no chat: o histórico de quem perguntou e, quando precisa, um item da fila.</summary>
public class ChatPergunta
{
    public Guid ChatPerguntaId { get; set; }

    /// <summary>Quem perguntou; nulo nos itens que a própria base pôs na fila (texto mudou).</summary>
    public Guid? TreinadorId { get; set; }
    public Treinador? Treinador { get; set; }

    public string Texto { get; set; } = null!;

    /// <summary>O que o chat respondeu (na hora ou depois, pela fila).</summary>
    public string? Resposta { get; set; }

    /// <summary>Fontes da resposta: "Título|link" por linha.</summary>
    public string Fontes { get; set; } = "";

    /// <summary>Resposta guardada usada ou criada por esta pergunta.</summary>
    public Guid? ChatRespostaId { get; set; }
    public ChatResposta? ChatResposta { get; set; }

    public ChatPerguntaSituacao Situacao { get; set; }
    public ChatMotivoDaFila Motivo { get; set; }

    /// <summary>Saiu da memória, sem gastar IA.</summary>
    public bool DaMemoria { get; set; }

    /// <summary>Gastou uma chamada do Gemini (conta no teto diário da pessoa).</summary>
    public bool UsouIA { get; set; }

    /// <summary>Usou dado do momento (calendário, jogo, valor, tabela, caixa): não vira resposta guardada.</summary>
    public bool AoVivo { get; set; }

    /// <summary>👍 = 1, 👎 = -1.</summary>
    public int? Voto { get; set; }

    public DateTime CriadoEm { get; set; }
    public DateTime? RespondidaEm { get; set; }

    /// <summary>Quando quem perguntou viu a resposta que veio da fila (nulo = aviso aceso no balão).</summary>
    public DateTime? VistaEm { get; set; }
}
