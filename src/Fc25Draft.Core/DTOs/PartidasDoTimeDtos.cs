namespace Fc25Draft.Core.DTOs;

// ── GET /api/meu-time/partidas ───────────────────────────────────────────────
// Dados das partidas do time do token, para o treinador montar análises e apps próprios.
// Tudo visto pelo lado do time: "pro" é o time do token, "contra" é o adversário.

public record PartidasDoTimeDto(
    Guid TimeId,
    string Time,
    DateTime GeradoEm,
    int TotalPartidas,
    IReadOnlyList<PartidaDoTimeDto> Partidas);

/// <param name="Etapa">"Rodada 3", "Quartas de final", "Final", "Jogo decisivo"...</param>
/// <param name="Rodada">Número da rodada; nulo nos jogos de mata-mata e nos jogos extras.</param>
/// <param name="Resultado">V, E ou D (pelo placar; nos pênaltis vale <see cref="PenaltisVencedor"/>).</param>
/// <param name="Formacao">Deduzida dos lugares dos titulares; nula nos jogos antigos sem esse registro.</param>
/// <param name="Estatisticas">
/// Números do PES por chave (posse, chutes, chutes_a_gol, passes, passes_certos, defesas, desarmes...);
/// vazio quando a partida não tem os números.
/// </param>
/// <param name="Jogadores">Registro individual do PES de cada jogador; vazio nas partidas sem registro.</param>
public record PartidaDoTimeDto(
    Guid PartidaId,
    string Competicao,
    string TipoCompeticao,
    int? Temporada,
    string Etapa,
    int? Rodada,
    DateTime? Data,
    bool Mandante,
    Guid AdversarioId,
    string Adversario,
    PlacarDoTimeDto Placar,
    string Resultado,
    bool Wo,
    bool Penaltis,
    string? PenaltisVencedor,
    LadosDto<string?> Formacao,
    IReadOnlyDictionary<string, LadosDto<decimal>> Estatisticas,
    LadosDto<IReadOnlyList<TitularDto>> Titulares,
    LadosDto<IReadOnlyList<TitularDto>> Banco,
    IReadOnlyList<EventoDoTimeDto> Eventos,
    LadosDto<IReadOnlyList<RegistroDoJogoDto>> Jogadores);

public record LadosDto<T>(T Pro, T Contra);

public record PlacarDoTimeDto(int Pro, int Contra, int Casa, int Fora);

/// <param name="Lugar">Código do lugar na escalação (GK, LCB, CDM1, ST...); nulo nos retratos antigos.</param>
/// <param name="Posicao">Posição natural do jogador no cadastro (GOL, ZAG, VOL, CA...).</param>
/// <param name="Nota">Nota oficial do jogo (da liga ou, nos jogos antigos, do PES); nula se não teve.</param>
public record TitularDto(int JogadorId, string Nome, string? Lugar, string? Posicao, decimal? Nota, bool MelhorEmCampo);

/// <param name="Tipo">gol, gol_contra, cartao_amarelo, cartao_vermelho, substituicao.</param>
/// <param name="Lado">pro ou contra: o time do lance (no gol contra, o time que ganhou o gol).</param>
/// <param name="Jogador">Autor do gol, punido, ou quem entrou na substituição.</param>
/// <param name="Saiu">Só na substituição: quem deixou o campo.</param>
public record EventoDoTimeDto(
    int? Minuto,
    string Tipo,
    string Lado,
    int JogadorId,
    string Jogador,
    int? AssistenteId,
    string? Assistente,
    int? SaiuId,
    string? Saiu);

/// <summary>Números do "Registro individual de jogo" do PES. Número nulo = ilegível no vídeo.</summary>
/// <param name="JogadorId">Nulo quando o nome do PES não casou com o cadastro.</param>
/// <param name="Posicao">Sigla do PES onde ele jogou (GO, ZC, LE, VOL, MLG, MAT, CA...).</param>
public record RegistroDoJogoDto(
    int? JogadorId,
    string Nome,
    string? Posicao,
    decimal? Nota,
    decimal? NotaPes,
    int? Minutos,
    int? Gols,
    int? GolsDePenalti,
    int? GolsDeFalta,
    int? Assistencias,
    int? Chutes,
    int? ChutesAGol,
    int? Passes,
    int? PassesCertos,
    int? Cruzamentos,
    int? Faltas,
    int? Impedimentos,
    int? CobrancasDeFalta,
    int? Escanteios,
    int? Interceptacoes,
    int? Toques,
    decimal? DistanciaDeDrible,
    decimal? VelocidadeMedia,
    int? Desarmes,
    int? DesarmesCertos,
    int? Afastamentos,
    int? ChutesSofridos,
    int? ChutesSofridosAGol,
    int? Defesas);
