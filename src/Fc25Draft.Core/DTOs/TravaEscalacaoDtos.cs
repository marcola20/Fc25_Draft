namespace Fc25Draft.Core.DTOs;

/// <summary>Escalação ativa de um time no momento em que a rodada travou (guardada em JSON).</summary>
public sealed record RetratoEscalacao(
    Guid LineupId,
    string Name,
    string Formation,
    int AutoSubstitution,
    DateTime UpdatedAt,
    int? CaptainPlayerId,
    int? ShortFreeKick1PlayerId,
    int? ShortFreeKick2PlayerId,
    int? LongFreeKickPlayerId,
    int? PenaltiesPlayerId,
    int? CornerLeftPlayerId,
    int? CornerRightPlayerId,
    int? AttackingPlayer1Id,
    int? AttackingPlayer2Id,
    int? AttackingPlayer3Id,
    TeamLineupOffensiveInstructionsDto? Ofensivas,
    TeamLineupDefensiveInstructionsDto? Defensivas,
    TeamLineupAdvancedInstructionsSaveDto? Avancadas,
    IReadOnlyList<RetratoLugar> Lugares);

public sealed record RetratoLugar(string SlotCode, string DisplayName, bool IsBench, int Order, int? PlayerId);

/// <summary>Rodada que pode ser marcada como em andamento (tem jogo ainda não encerrado).</summary>
public sealed record RodadaParaTravarDto(Guid RodadaId, string Competicao, int Numero, DateTime? DataHora, int JogosAbertos);

/// <summary>
/// Rodada em andamento e os times ainda travados nela (os de jogo já liberado saem da lista).
/// <paramref name="Gravando"/>: é a rodada que o Editor PES recebe quando o time está em mais de uma.
/// </summary>
public sealed record RodadaTravadaDto(
    Guid RodadaId, string Competicao, int Numero, DateTime TravadaEm, IReadOnlyList<TimeTravadoDto> Times, bool Gravando);

public sealed record TimeTravadoDto(Guid TimeId, string Nome, bool SemEscalacao);

/// <summary>
/// Time travado com uma escalação salva depois da última que foi para o jogo. <paramref name="Entram"/> e
/// <paramref name="Saem"/>: titulares que mudam se o retrato voltar para a que está no jogo.
/// </summary>
public sealed record RetratoDepoisDoJogoDto(
    Guid RodadaId, Guid TimeId, string Nome, DateTime MudouEm, DateTime NoJogoDesde,
    IReadOnlyList<string> Entram, IReadOnlyList<string> Saem);

/// <summary>Aviso da tela de escalação: o jogo do time está sendo gravado com a escalação de quando travou.</summary>
public sealed record TravaDoTimeDto(string Competicao, int Rodada, string Adversario, DateTime TravadaEm, bool MudouDesdeEntao);
