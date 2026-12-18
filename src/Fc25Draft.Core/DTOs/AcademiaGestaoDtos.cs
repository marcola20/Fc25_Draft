namespace Fc25Draft.Core.DTOs;

/// <summary>Relatório de scout. <see cref="Resultado"/> é o número (Nível III) ou a faixa (Nível II).</summary>
public record AcademiaScoutRelatorioDto(
    Guid Id,
    int Temporada,
    string Academia,
    string Time,
    int PlayerId,
    string Jogador,
    string? Posicao,
    int? Idade,
    int Overall,
    string? AcademiaDoAtleta,
    bool Exato,
    string Resultado,
    string Origem,
    DateTime CriadoEm);

/// <summary>Atleta que pode ser observado pelo scout (em academia ou indicado por mim).</summary>
public record AcademiaScoutAlvoDto(
    int PlayerId,
    string Nome,
    string? Posicao,
    int? Idade,
    int Overall,
    string? Academia,
    bool IndicadoPorMim,
    /// <summary>O que meus relatórios já mostram dele (nulo = nunca observei).</summary>
    string? JaSei);

public record AcademiaIndicacaoDto(
    Guid Id,
    Guid AcademiaId,
    string Academia,
    string Time,
    int PlayerId,
    string Jogador,
    string? Posicao,
    int? Idade,
    int Overall,
    string? Observacao,
    string Status,
    DateTime CriadaEm,
    DateTime? DecididaEm,
    string? AcademiaDestino,
    string? Resposta);

/// <summary>Jogador que pode ser indicado: 15–23 anos, sem clube, fora das academias e sem indicação pendente.</summary>
public record AcademiaIndicavelDto(int PlayerId, string Nome, string? Posicao, int? Idade, int Overall);

public record AcademiaDividaDto(Guid CobrancaId, Guid AcademiaId, string Academia, int Temporada, decimal Valor, decimal EmAberto, bool SouAdministrador);

/// <summary>Painel do clube administrador: scout, indicações e dívidas. Academia nula = não administra nenhuma agora.</summary>
public record AcademiaGestaoDoClubeDto(
    Guid TeamId,
    int Temporada,
    Guid? AcademiaId,
    string? Academia,
    int NivelScout,
    int RelatoriosDaTemporada,
    int RelatoriosUsados,
    bool ExtraDeCampea,
    bool ScoutExato,
    int IndicacoesPendentes,
    IReadOnlyList<AcademiaScoutRelatorioDto> Relatorios,
    IReadOnlyList<AcademiaIndicacaoDto> Indicacoes,
    IReadOnlyList<AcademiaDividaDto> Dividas);

/// <summary>Campeã e vice da Liga de Base de uma temporada. <see cref="Problema"/> impede pagar (liga não acabou...).</summary>
public record AcademiaPremiacaoPreviaDto(
    int Temporada,
    string? Liga,
    string? Problema,
    string? Campea,
    string? CampeaAcademia,
    string? CampeaAdministrador,
    string? Vice,
    string? ViceAcademia,
    string? ViceAdministrador,
    decimal Premio,
    DateTime? PagaEm,
    string? Resumo);

/// <summary>Um jogador da seleção da temporada da Liga de Base.</summary>
public record AcademiaSelecionadoDto(
    int PlayerId,
    string Nome,
    /// <summary>"Goleiro", "Defesa", "Meio" ou "Ataque" (a linha da vaga).</summary>
    string Linha,
    string? Posicao,
    string Time,
    string? Academia,
    int Jogos,
    decimal Media,
    /// <summary>Atleta da academia do time (complemento não dá PR).</summary>
    bool DaAcademia,
    bool PrDado);

/// <summary>Seleção da temporada da Liga de Base: a formação que mais soma, pela média de quem jogou 5+ partidas.</summary>
public record AcademiaSelecaoBaseDto(
    int Temporada,
    string? Liga,
    string? Problema,
    string? Formacao,
    IReadOnlyList<AcademiaSelecionadoDto> Jogadores);

/// <summary>Uma cessão do sobe e desce valendo: quem desceu do clube para a base ou subiu da academia para o clube.</summary>
public record AcademiaCessaoDto(Guid CessaoId, int PlayerId, string Jogador, string Posicao, int? Idade, int Overall,
    Enums.TipoCessaoAcademia Tipo, Guid TimeId, string Time, DateTime InicioEm, bool PossoDevolver);

/// <summary>Jogador que o sócio pode descer (do clube dele) ou subir (da academia).</summary>
public record AcademiaCessaoOpcaoDto(int PlayerId, string Nome, string Posicao, int? Idade, int Overall);

/// <summary>Aba "Sobe e desce" da Minha Academia. Opções e vagas são do clube de quem vê (vazias para quem não é dono).</summary>
public record AcademiaSobeDesceDto(
    IReadOnlyList<AcademiaCessaoDto> Valendo,
    IReadOnlyList<AcademiaCessaoOpcaoDto> PodeDescer,
    IReadOnlyList<AcademiaCessaoOpcaoDto> PodeSubir,
    int DescidasLivres,
    int SubidasLivres,
    bool SouDono,
    string? Travado);
