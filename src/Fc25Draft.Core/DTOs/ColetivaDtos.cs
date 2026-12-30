using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.DTOs;

public record ColetivaItemDto(
    Guid ItemId, SituacaoColetiva Situacao, string Pergunta, IReadOnlyList<string> Opcoes, string? Resposta, bool Propria, bool Oculta);

/// <summary>A coletiva de um clube num jogo.</summary>
/// <param name="Placar">Sempre com o mandante primeiro: "Grêmio 2 x 1 Santos".</param>
/// <param name="Quem">Quem respondeu; antes da resposta, quem comandava o clube.</param>
public record ColetivaDto(
    Guid ColetivaId, Guid PartidaId, Guid RodadaId, Guid TimeId, string TimeNome,
    string Placar, string Competicao, string Etapa,
    PerfilTreinadorDto? Quem, DateTime CriadaEm, DateTime FechaEm, DateTime? RespondidaEm, int Moral,
    IReadOnlyList<ColetivaItemDto> Itens);

/// <summary>Uma frase concorrendo. <paramref name="Votos"/> só vem depois de apurada.</summary>
public record ColetivaFraseDto(
    Guid ItemId, Guid TimeId, string TimeNome, PerfilTreinadorDto Quem, string Pergunta, string Resposta, int? Votos);

/// <summary>Votação da frase da rodada.</summary>
/// <param name="FechaEm">Nulo enquanto a rodada ainda tem jogo por acontecer.</param>
public record ColetivaVotacaoDto(
    Guid RodadaId, string Titulo, DateTime? FechaEm, int TotalDeVotos, Guid? MeuVoto, IReadOnlyList<ColetivaFraseDto> Frases);

/// <summary>Frase eleita numa rodada.</summary>
public record ColetivaEleitaDto(Guid RodadaId, string Titulo, DateTime ApuradaEm, ColetivaFraseDto Frase);

/// <summary>Quantas vezes o treinador atendeu a imprensa na temporada (só coletivas respondidas ou vencidas).</summary>
public record ColetivaPresencaDto(PerfilTreinadorDto Quem, string? TimeNome, int Respondidas, int Chamadas, int FrasesEleitas)
{
    public int Percentual => Chamadas == 0 ? 0 : (int)Math.Round(Respondidas * 100.0 / Chamadas);
}

/// <param name="MeuTimeId">Clube de quem entrou; nulo para visitante ou quem está sem clube.</param>
public record ColetivaPaginaDto(
    bool Ativa, int Moral, int HorasParaResponder, Guid? MeuTimeId,
    IReadOnlyList<ColetivaDto> Pendentes,
    IReadOnlyList<ColetivaVotacaoDto> Votacoes,
    IReadOnlyList<ColetivaEleitaDto> Eleitas,
    IReadOnlyList<ColetivaDto> Recentes,
    IReadOnlyList<ColetivaPresencaDto> Presenca);

public record ColetivaPerguntaDto(Guid PerguntaId, SituacaoColetiva Situacao, string Texto, IReadOnlyList<string> Respostas, bool Ativa, int Usos);

public record ColetivaAdminDto(
    bool Ativa, int Moral, int HorasParaResponder,
    IReadOnlyList<ColetivaPerguntaDto> Perguntas, IReadOnlyList<ColetivaDto> Respondidas);
