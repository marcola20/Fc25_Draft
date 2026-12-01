namespace Fc25Draft.Core.DTOs;

/// <summary>Um jogador no elenco de um time da liga de base, como o Editor PES montou no jogo.</summary>
/// <param name="PlayerId">Id do jogador no site.</param>
/// <param name="Papel">Vaga no PES ("GK", "CB", "LMF"…); reserva = "RES".</param>
/// <param name="Titular">Está entre os 11 da formação.</param>
/// <param name="Ordem">0–10 titulares na ordem da formação, depois os reservas.</param>
public sealed record LigaBaseJogadorRequest(int PlayerId, string Papel, bool Titular, int Ordem);

/// <summary>Um time da liga de base: nome do time no PES (Série B do jogo), formação e elenco.</summary>
public sealed record LigaBaseTimeRequest(string Nome, string Formacao, IReadOnlyList<LigaBaseJogadorRequest> Jogadores);

/// <summary>O sorteio do Editor PES. <paramref name="Temporada"/> nulo = a temporada atual do site.</summary>
public sealed record LigaBaseRequest(IReadOnlyList<LigaBaseTimeRequest> Times, int? Temporada = null);

public sealed record LigaBaseRespostaDto(
    Guid LigaId, string Liga, int Temporada, int TimesCriados, int Times, int Jogadores, IReadOnlyList<string> Avisos);

/// <summary>A liga de base mais recente com os elencos dos times (página Elencos).</summary>
public sealed record LigaBaseAtualDto(Guid LigaId, string Liga, IReadOnlyList<LigaBaseElencoDto> Times);

/// <summary>Elenco de um time na liga de base (página da liga).</summary>
public sealed record LigaBaseElencoDto(
    Guid TimeId, string Time, string? Formacao, IReadOnlyList<LigaBaseJogadorDto> Jogadores);

/// <summary>
/// "Relatório de olheiro": o que o jogador fez na liga de base mais recente dele (vitrine do draft).
/// <paramref name="JogosDaLista"/> só vem quando pedido (página do jogador), com o link do vídeo de cada jogo.
/// </summary>
public sealed record LigaBaseOlheiroDto(
    int PlayerId, Guid LigaId, string Liga, int? Temporada, Guid TimeId, string Time, string Papel,
    int Jogos, int Titularidades, int Gols, int Assistencias, decimal? NotaMedia, int MelhorEmCampo,
    int Amarelos, int Vermelhos, int Videos, IReadOnlyList<LigaBaseJogoDto>? JogosDaLista);

/// <summary>Um jogo do jogador na liga de base. <paramref name="Jogou"/> = foi titular ou entrou.</summary>
public sealed record LigaBaseJogoDto(
    Guid PartidaId, int Rodada, string Adversario, bool EmCasa, int GolsPro, int GolsContra, bool Jogou,
    bool Titular, int Gols, int Assistencias, decimal? Nota, bool MelhorEmCampo, string? YoutubeVideoId);

/// <param name="AssinouCom">Time do site que contratou o jogador depois do sorteio (saiu da base); nulo = segue na base.</param>
public sealed record LigaBaseJogadorDto(
    int PlayerId, string Nome, int? Idade, int Overall, int PositionId, string Papel, bool Titular, int Ordem,
    string? AssinouCom);
