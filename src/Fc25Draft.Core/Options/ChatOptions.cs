namespace Fc25Draft.Core.Options;

/// <summary>
/// Chat de dúvidas (balão no canto). A chave do Gemini vem do ambiente (no Render: <c>Chat__GeminiApiKey</c>);
/// sem ela o chat continua de pé, só que pergunta nova vai para a fila com os trechos mais parecidos.
/// </summary>
public class ChatOptions
{
    public const string SectionName = "Chat";

    /// <summary>Chave do Gemini (plano grátis do Google AI Studio).</summary>
    public string? GeminiApiKey { get; set; }

    /// <summary>Modelo que escreve as respostas.</summary>
    public string ModeloResposta { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>Modelo que calcula o "sentido" de perguntas e trechos (embeddings).</summary>
    public string ModeloSentido { get; set; } = "gemini-embedding-001";

    /// <summary>Tamanho do vetor de sentido. 768 guarda pouco e quase não perde qualidade.</summary>
    public int Dimensoes { get; set; } = 768;

    /// <summary>Perguntas novas (que chamam o Gemini) por pessoa por dia. As que saem da memória não contam.</summary>
    public int PerguntasNovasPorDia { get; set; } = 20;

    /// <summary>Quão parecida (0 a 1) a pergunta precisa ser de uma guardada para reaproveitar a resposta.</summary>
    public double Semelhanca { get; set; } = 0.9;

    /// <summary>Trechos dos textos do site mandados junto com cada pergunta.</summary>
    public int TrechosPorPergunta { get; set; } = 8;
}
