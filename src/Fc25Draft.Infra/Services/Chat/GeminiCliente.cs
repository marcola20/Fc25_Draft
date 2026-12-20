using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fc25Draft.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fc25Draft.Infra.Services.Chat;

/// <summary>Por que o Gemini não respondeu: o chat cai para os trechos + fila.</summary>
public enum GeminiFalha
{
    Nenhuma = 0,
    SemChave,
    /// <summary>Limite do plano grátis (429).</summary>
    Limite,
    /// <summary>Fora do ar, demorou demais ou respondeu algo que não deu para ler.</summary>
    Indisponivel
}

public sealed class GeminiException : Exception
{
    public GeminiFalha Falha { get; }
    public GeminiException(GeminiFalha falha, string mensagem) : base(mensagem) => Falha = falha;
}

/// <summary>Uma ferramenta que o Gemini pode chamar (consulta ao vivo do site).</summary>
public sealed record GeminiFerramenta(string Nome, string Descricao, JsonObject Parametros);

/// <summary>
/// O Gemini pelo endereço próprio da Google (generativelanguage). Duas coisas só:
/// responder (com ferramentas) e calcular o "sentido" (embedding) de textos.
/// Uma instância para o site todo: guarda quando o limite estourou, para não insistir à toa.
/// </summary>
public sealed class GeminiCliente
{
    private const string Base = "https://generativelanguage.googleapis.com/v1beta/";

    // Pedido de resposta pode demorar quando chama ferramenta; o de sentido é rápido.
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };

    private readonly IOptionsMonitor<ChatOptions> _opcoes;
    private readonly ILogger<GeminiCliente> _logger;
    private DateTime _pausaAteUtc = DateTime.MinValue;

    public GeminiCliente(IOptionsMonitor<ChatOptions> opcoes, ILogger<GeminiCliente> logger)
    {
        _opcoes = opcoes;
        _logger = logger;
    }

    public bool TemChave => !string.IsNullOrWhiteSpace(_opcoes.CurrentValue.GeminiApiKey);

    /// <summary>Depois de um 429 o chat espera um pouco antes de tentar de novo (o plano grátis conta por minuto).</summary>
    public bool EmPausa => DateTime.UtcNow < _pausaAteUtc;

    public DateTime? PausaAteUtc => EmPausa ? _pausaAteUtc : null;

    /// <summary>
    /// Sentido de cada texto, na mesma ordem. "RETRIEVAL_QUERY" para perguntas, "RETRIEVAL_DOCUMENT" para os trechos.
    /// </summary>
    public async Task<IReadOnlyList<float[]>> SentidosAsync(IReadOnlyList<string> textos, string tipo, CancellationToken ct)
    {
        if (textos.Count == 0) return Array.Empty<float[]>();
        var o = _opcoes.CurrentValue;
        var modelo = "models/" + o.ModeloSentido;

        var corpo = new JsonObject
        {
            ["requests"] = new JsonArray(textos.Select(t => (JsonNode)new JsonObject
            {
                ["model"] = modelo,
                ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = t }) },
                ["taskType"] = tipo,
                ["outputDimensionality"] = o.Dimensoes
            }).ToArray())
        };

        var resposta = await EnviarAsync($"{modelo}:batchEmbedContents", corpo, ct);
        var lista = resposta["embeddings"] as JsonArray
                    ?? throw new GeminiException(GeminiFalha.Indisponivel, "Resposta sem embeddings.");
        var vetores = lista.Select(e => (e?["values"] as JsonArray ?? new JsonArray())
                .Select(v => v!.GetValue<float>()).ToArray())
            .ToList();
        if (vetores.Count != textos.Count)
            throw new GeminiException(GeminiFalha.Indisponivel, "Quantidade de embeddings diferente da pedida.");
        return vetores;
    }

    /// <summary>
    /// Conversa com ferramentas: manda a instrução e a pergunta; enquanto o Gemini pedir ferramenta,
    /// roda <paramref name="executar"/> e devolve o resultado. Devolve o texto final e se usou ferramenta.
    /// </summary>
    public async Task<(string Texto, IReadOnlyList<string> FerramentasUsadas)> ResponderAsync(
        string instrucao,
        string pergunta,
        IReadOnlyList<GeminiFerramenta> ferramentas,
        Func<string, JsonObject, Task<JsonObject>> executar,
        CancellationToken ct)
    {
        var o = _opcoes.CurrentValue;
        var conversa = new JsonArray(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(new JsonObject { ["text"] = pergunta })
        });
        var usadas = new List<string>();

        // No máximo 4 idas: pergunta, até 2 rodadas de ferramenta e a resposta.
        for (var ida = 0; ida < 4; ida++)
        {
            var corpo = new JsonObject
            {
                ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = instrucao }) },
                ["contents"] = conversa.DeepClone(),
                ["generationConfig"] = new JsonObject { ["temperature"] = 0.2, ["maxOutputTokens"] = 2048 }
            };
            if (ferramentas.Count > 0 && ida < 3)
            {
                corpo["tools"] = new JsonArray(new JsonObject
                {
                    ["functionDeclarations"] = new JsonArray(ferramentas.Select(f => (JsonNode)new JsonObject
                    {
                        ["name"] = f.Nome,
                        ["description"] = f.Descricao,
                        ["parameters"] = f.Parametros.DeepClone()
                    }).ToArray())
                });
            }

            var resposta = await EnviarAsync($"models/{o.ModeloResposta}:generateContent", corpo, ct);
            var conteudo = resposta["candidates"]?[0]?["content"] as JsonObject;
            var partes = conteudo?["parts"] as JsonArray;
            if (conteudo is null || partes is null)
                throw new GeminiException(GeminiFalha.Indisponivel, "Resposta sem conteúdo.");

            var chamadas = partes.OfType<JsonObject>().Where(p => p["functionCall"] is not null).ToList();
            if (chamadas.Count == 0)
            {
                var texto = string.Concat(partes.OfType<JsonObject>()
                    .Where(p => p["thought"]?.GetValue<bool>() != true)
                    .Select(p => p["text"]?.GetValue<string>() ?? ""));
                return (texto.Trim(), usadas);
            }

            // O conteúdo do modelo volta inteiro (com a "assinatura" das ferramentas que ele exige).
            conversa.Add(conteudo.DeepClone());
            var respostas = new JsonArray();
            foreach (var chamada in chamadas)
            {
                var nome = chamada["functionCall"]!["name"]?.GetValue<string>() ?? "";
                var args = chamada["functionCall"]!["args"] as JsonObject ?? new JsonObject();
                usadas.Add(nome);
                JsonObject resultado;
                try { resultado = await executar(nome, args); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Chat: ferramenta {Nome} falhou", nome);
                    resultado = new JsonObject { ["erro"] = "Não foi possível consultar agora." };
                }
                respostas.Add(new JsonObject
                {
                    ["functionResponse"] = new JsonObject { ["name"] = nome, ["response"] = resultado }
                });
            }
            conversa.Add(new JsonObject { ["role"] = "user", ["parts"] = respostas });
        }

        throw new GeminiException(GeminiFalha.Indisponivel, "O Gemini não terminou a resposta.");
    }

    private async Task<JsonObject> EnviarAsync(string caminho, JsonObject corpo, CancellationToken ct)
    {
        var chave = _opcoes.CurrentValue.GeminiApiKey;
        if (string.IsNullOrWhiteSpace(chave))
            throw new GeminiException(GeminiFalha.SemChave, "Chat sem chave do Gemini.");
        if (EmPausa)
            throw new GeminiException(GeminiFalha.Limite, "Limite do Gemini: em pausa.");

        using var pedido = new HttpRequestMessage(HttpMethod.Post, Base + caminho)
        {
            Content = JsonContent.Create(corpo)
        };
        pedido.Headers.Add("x-goog-api-key", chave.Trim());

        HttpResponseMessage resposta;
        try
        {
            resposta = await Http.SendAsync(pedido, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Chat: Gemini fora do ar");
            throw new GeminiException(GeminiFalha.Indisponivel, "Gemini fora do ar.");
        }

        using (resposta)
        {
            var texto = await resposta.Content.ReadAsStringAsync(ct);
            if (resposta.StatusCode == HttpStatusCode.TooManyRequests)
            {
                // Limite por minuto: espera um minuto. O diário também cai aqui; aí as tentativas seguintes
                // pegam 429 de novo e seguem pausando, sem prejuízo.
                _pausaAteUtc = DateTime.UtcNow.AddSeconds(60);
                _logger.LogWarning("Chat: limite do Gemini (429): {Corpo}", Cortar(texto));
                throw new GeminiException(GeminiFalha.Limite, "Limite do Gemini.");
            }
            if (!resposta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Chat: Gemini respondeu {Status}: {Corpo}", (int)resposta.StatusCode, Cortar(texto));
                throw new GeminiException(GeminiFalha.Indisponivel, $"Gemini respondeu {(int)resposta.StatusCode}.");
            }

            try
            {
                return JsonNode.Parse(texto) as JsonObject
                       ?? throw new GeminiException(GeminiFalha.Indisponivel, "Resposta vazia.");
            }
            catch (JsonException)
            {
                throw new GeminiException(GeminiFalha.Indisponivel, "Resposta que não deu para ler.");
            }
        }
    }

    private static string Cortar(string texto) => texto.Length > 500 ? texto[..500] : texto;
}
