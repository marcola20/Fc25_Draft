namespace Fc25Draft.Core.DTOs;

/// <summary>
/// Jogador do site com o ID do PES ligado a ele (nulo = sem ligação). Usado pelo Editor PES. <see cref="CedidoPara"/>:
/// time onde ele joga agora pelo sobe e desce das academias (o time da base, com <see cref="CedidoBase"/>, ou o clube
/// do sócio); <see cref="TeamName"/> continua sendo o dono.
/// </summary>
public record LigacaoPesDto(
    int PlayerId,
    string Name,
    short PositionId,
    int? Age,
    int Overall,
    string? TeamName,
    int? PesId,
    short? NumeroCamisa = null,
    string? CedidoPara = null,
    bool CedidoBase = false);

/// <summary>Ligação conferida no Editor PES. PesId nulo = desligar (os atributos ficam, só perdem o ID).</summary>
public record DefinirLigacaoPesDto(int PlayerId, int? PesId);

public record ResultadoLigacoesPesDto(int Ligados, int Desligados, int Iguais, int Atualizados = 0);

/// <summary>Evolução de atributos feita no site e ainda não gravada no save do PES.
/// Mudancas = quanto cada atributo mudou, na ordem de AtributosPes.Todos.</summary>
public record EvolucaoPesDto(
    int Id,
    int PlayerId,
    int? PesId,
    string Nome,
    string Motivo,
    DateTime CriadaEmUtc,
    int OverallAntes,
    int OverallDepois,
    int[] Mudancas);

/// <summary>Atributos como estão no save do PES (25 valores, na ordem de AtributosPes.Todos).</summary>
public record AtributosDoJogoDto(int PlayerId, int[] Atributos, int? PosicaoPes = null, int? PeFracoUso = null,
    int? PeFracoPrecisao = null);

/// <summary>
/// O Editor PES gravou o save: <c>Aplicadas</c> = evoluções que foram para o jogo; <c>Atributos</c> = como ficaram
/// no jogo os jogadores mexidos (o site passa a ter esses atributos, mais as evoluções ainda pendentes).
/// </summary>
public record SincronizarPesDto(List<int> Aplicadas, List<AtributosDoJogoDto> Atributos);

public record MudancaOverallDto(int PlayerId, string Nome, int Antes, int Depois, double Formula);

public record ResultadoSincronizacaoPesDto(int Aplicadas, int Atualizados, IReadOnlyList<MudancaOverallDto> Overalls,
    IReadOnlyList<int> Ignorados);

/// <summary>
/// Escalação ATIVA de um time para o Editor PES pôr no save. Formacao = nome no catálogo do site.
/// </summary>
public record EscalacaoPesDto(
    string TeamName,
    string Formacao,
    DateTime AtualizadaEmUtc,
    IReadOnlyList<LugarPesDto> Titulares,
    IReadOnlyList<ReservaPesDto> Reservas,
    int SubstituicoesAutomaticas = 3,
    FuncoesPesDto? Funcoes = null,
    InstrucoesPesDto? Instrucoes = null);

/// <summary>
/// Um titular: o lugar na formação (Codigo, Nome), a posição do catálogo nele (Posicao = GOL, ZAG, MAT, SA… e
/// PosicaoPes = id do PES 1–13 quando a sigla é uma do PES; nulo numa posição criada no admin) e onde o lugar
/// aparece no campo desenhado do site (X = % da largura, 0 = esquerda; Y = % da altura, 100 = o gol do time).
/// </summary>
public record LugarPesDto(
    string Codigo,
    string Nome,
    string? Posicao,
    short? PosicaoPes,
    IReadOnlyList<short> PodemJogar,
    double X,
    double Y,
    int? PlayerId,
    string? Jogador,
    int? PesId);

public record ReservaPesDto(int PlayerId, string Nome, int? PesId);

/// <summary>Um jogador citado numa função ou instrução, com o ID do PES (nulo = sem ligação).
/// MelhorNaFuncao = o técnico deixou "Melhor na função" e o site escolheu esse titular (ver MelhorNaFuncao).</summary>
public record JogadorPesRefDto(int PlayerId, int? PesId, bool MelhorNaFuncao = false);

/// <summary>Funções especiais da escalação. "Melhor na função" vem preenchido com o titular que o site escolheu;
/// nulo só quando não há titular com atributos do PES para escolher (aí o jogo escolhe).</summary>
public record FuncoesPesDto(
    JogadorPesRefDto? Capitao,
    JogadorPesRefDto? FaltaCurta1,
    JogadorPesRefDto? FaltaCurta2,
    JogadorPesRefDto? FaltaLonga,
    JogadorPesRefDto? Penaltis,
    JogadorPesRefDto? EscanteioEsquerdo,
    JogadorPesRefDto? EscanteioDireito,
    JogadorPesRefDto? Ataque1,
    JogadorPesRefDto? Ataque2,
    JogadorPesRefDto? Ataque3);

/// <summary>
/// Instruções da escalação, com os mesmos valores do site (ver TeamLineupOffensiveInstructionsDto,
/// TeamLineupDefensiveInstructionsDto e TeamLineupAdvancedInstructionsDto). Nulo = o time não salvou aquela parte.
/// </summary>
public record InstrucoesPesDto(
    int? EstiloOfensivo,
    int? Provocador,
    int? AreaDeAtaque,
    int? Posicionamento,
    int? AlcanceDeApoio,
    int? EstiloDefensivo,
    int? AreaDeContencao,
    int? Pressao,
    int? LinhaDefensiva,
    int? Densidade,
    int? Ataque1,
    JogadorPesRefDto? JogadorAtaque1,
    int? Ataque2,
    JogadorPesRefDto? JogadorAtaque2,
    int? Defesa1,
    JogadorPesRefDto? JogadorDefesa1,
    int? Defesa2,
    JogadorPesRefDto? JogadorDefesa2);

/// <summary>Escalação que o Editor PES gravou no jogo: o time e a versão lida (atualizadaEmUtc do GET).</summary>
public record EscalacaoVistaRequest(string TeamName, DateTime AtualizadaEmUtc);
