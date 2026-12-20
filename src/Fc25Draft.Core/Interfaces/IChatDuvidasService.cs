using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

/// <summary>Fonte de uma resposta, com link para a pessoa conferir.</summary>
public record ChatFonteDto(string Titulo, string Link);

public enum ChatTipoResposta
{
    /// <summary>Saiu da memória (resposta guardada), sem gastar IA.</summary>
    Memoria,
    /// <summary>O Gemini escreveu agora.</summary>
    Nova,
    /// <summary>Usou dado do momento.</summary>
    AoVivo,
    /// <summary>Sem resposta agora: foi para a fila (com os trechos mais parecidos).</summary>
    Fila,
    /// <summary>Recusada antes de tudo (pergunta vazia, teto do dia).</summary>
    Aviso
}

public record ChatMensagemDto(
    Guid? PerguntaId,
    string Pergunta,
    string? Resposta,
    ChatTipoResposta Tipo,
    IReadOnlyList<ChatFonteDto> Fontes,
    DateTime CriadoEm,
    int? Voto,
    bool RespondidaPelaFila = false);

public record ChatFilaItemDto(
    Guid PerguntaId,
    string Pergunta,
    ChatMotivoDaFila Motivo,
    string? QuemPerguntou,
    DateTime CriadoEm,
    string? RespostaAnterior,
    IReadOnlyList<ChatTrechoDto> Trechos);

public record ChatTrechoDto(string Titulo, string Link, DateTime Data, string Texto);

public record ChatRespostaGuardadaDto(
    Guid RespostaId,
    string Pergunta,
    string Resposta,
    IReadOnlyList<ChatFonteDto> Fontes,
    ChatRespostaOrigem Origem,
    ChatRespostaSituacao Situacao,
    int Usos,
    int Positivos,
    int Negativos,
    DateTime AtualizadoEm);

public record ChatEstadoDto(
    bool TemChave,
    bool EmPausa,
    int Trechos,
    int TrechosSemSentido,
    int RespostasAtivas,
    int NaFila,
    int PerguntasHoje,
    int ComIAHoje,
    DateTime? BaseAtualizadaEm);

/// <summary>Uma pergunta que alguém fez, para a tela do admin.</summary>
public record ChatPerguntaRecenteDto(
    Guid PerguntaId,
    string Pergunta,
    string? Resposta,
    string? QuemPerguntou,
    ChatPerguntaSituacao Situacao,
    bool DaMemoria,
    bool AoVivo,
    int? Voto,
    DateTime CriadoEm);

/// <summary>
/// Chat de dúvidas: responde pela memória, pelo Gemini (grátis) ou põe na fila. Tudo pelo token de quem pergunta.
/// </summary>
public interface IChatDuvidasService
{
    Task<ChatMensagemDto> PerguntarAsync(string? token, string pergunta, CancellationToken ct);

    /// <summary>👍 (1) ou 👎 (-1). O 👎 tira a resposta guardada de uso e põe a pergunta na fila.</summary>
    Task VotarAsync(string? token, Guid perguntaId, int voto, CancellationToken ct);

    /// <summary>Últimas perguntas da pessoa (a conversa dela), da mais antiga para a mais nova.</summary>
    Task<IReadOnlyList<ChatMensagemDto>> HistoricoAsync(string? token, int quantas, CancellationToken ct);

    /// <summary>Respostas que vieram da fila e a pessoa ainda não viu (aviso no balão).</summary>
    Task<int> RespostasNovasAsync(string? token, CancellationToken ct);

    Task MarcarVistasAsync(string? token, CancellationToken ct);

    /// <summary>Perguntas para clicar: as mais usadas da memória, completadas pelas de começo.</summary>
    Task<IReadOnlyList<string>> SugestoesAsync(CancellationToken ct);

    // ---- Admin ----

    Task<ChatEstadoDto> EstadoAsync(CancellationToken ct);

    Task<IReadOnlyList<ChatFilaItemDto>> FilaAsync(CancellationToken ct);

    /// <summary>
    /// Responde um item da fila e avisa quem perguntou. Com <paramref name="guardar"/>, vira resposta guardada e
    /// responde junto as iguais da fila; sem, vale só para esta pergunta (caso de um clube, dado do momento).
    /// </summary>
    Task<int> ResponderFilaAsync(Guid perguntaId, string resposta, ChatRespostaOrigem origem, bool guardar, CancellationToken ct);

    Task DescartarDaFilaAsync(Guid perguntaId, CancellationToken ct);

    Task<IReadOnlyList<ChatRespostaGuardadaDto>> RespostasAsync(bool soAtivas, CancellationToken ct);

    Task EditarRespostaAsync(Guid respostaId, string resposta, CancellationToken ct);

    Task RemoverRespostaAsync(Guid respostaId, CancellationToken ct);

    Task<IReadOnlyList<ChatPerguntaRecenteDto>> RecentesAsync(int quantas, CancellationToken ct);
}

/// <summary>Monta os trechos a partir dos textos do site e calcula o sentido dos novos.</summary>
public interface IChatBaseService
{
    /// <summary>Refaz a base se algum texto mudou; devolve quantos trechos entraram e saíram.</summary>
    Task<(int Novos, int Removidos, int RespostasVelhas)> AtualizarAsync(bool forcar, CancellationToken ct);
}

/// <summary>Textos que não estão no banco (o Manual é uma página fixa do site), entregues pelo projeto Web.</summary>
public interface IChatTextosDoSite
{
    Task<IReadOnlyList<ChatTextoDoSite>> ListarAsync(CancellationToken ct);
}

public record ChatTextoDoSite(string Fonte, string Titulo, string Link, DateTime Data, string Texto);
