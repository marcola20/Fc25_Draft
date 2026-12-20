using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.DTOs;

public record AcademiaConcessaoDto(
    Guid ConcessaoId,
    Guid AdministradorId,
    string Administrador,
    Guid? ParceiroId,
    string? Parceiro,
    int PercentualAdministrador,
    int TemporadaInicio,
    int TemporadaFim,
    decimal ValorLance,
    decimal ValorPago,
    decimal DescontoPercentual,
    DateTime? EncerradaEm,
    string? MotivoEncerramento,
    int? PercentualProposto = null,
    Guid? PropostoPorId = null);

public record AcademiaLeilaoResumoDto(Guid LeilaoId, int Temporada, StatusLeilaoAcademia Status, DateTime AbertoEm, int Lances, string? Resultado);

/// <summary>Uma academia na lista. <see cref="Saldo"/> nulo = quem vê não pode saber o caixa.</summary>
public record AcademiaResumoDto(
    Guid AcademiaId,
    string Nome,
    CategoriaAcademia Categoria,
    Guid TimeBaseId,
    string TimeBase,
    int Vagas,
    int Atletas,
    int Complementos,
    decimal? Saldo,
    AcademiaConcessaoDto? Concessao,
    AcademiaLeilaoResumoDto? LeilaoAberto,
    bool SouDono,
    int TemporadasInadimplente,
    Guid? TreinadorBaseId = null,
    string? TreinadorBase = null,
    Guid? AuxiliarBaseId = null,
    string? AuxiliarBase = null);

public record AcademiaAtletaDto(
    Guid VinculoId,
    int PlayerId,
    Guid PlayerGuid,
    string Nome,
    string? Posicao,
    int? Idade,
    int Overall,
    bool Complemento,
    int TemporadaEntrada,
    DateTime EntradaEm,
    DateTime? SaidaEm,
    string? MotivoSaida,
    string? ClubeAtual);

public record AcademiaMovimentoDto(DateTime DataUtc, decimal Valor, string Origem, string Descricao);

public record AcademiaCobrancaDto(int Temporada, string Tipo, decimal Valor, decimal PagoPelaAcademia, decimal PagoPelosClubes, decimal ValorNaoPago, DateTime CobradaEm,
    decimal ValorQuitado, decimal ValorPerdoado, DateTime? QuitadaEm, string? Observacao, Guid? ConcessaoId);

public record AcademiaDetalheDto(
    AcademiaResumoDto Resumo,
    IReadOnlyList<AcademiaAtletaDto> Atletas,
    IReadOnlyList<AcademiaAtletaDto> Saidas,
    IReadOnlyList<AcademiaMovimentoDto>? Extrato,
    IReadOnlyList<AcademiaCobrancaDto>? Cobrancas,
    IReadOnlyList<AcademiaConcessaoDto> Concessoes);

/// <summary>Jogador sem clube que pode ser lotado (do elenco da Liga de Base do time ou da busca).</summary>
public record AcademiaCandidatoDto(
    int PlayerId,
    string Nome,
    string? Posicao,
    int? Idade,
    int Overall,
    bool NoElencoDaBase,
    string? AcademiaAtual,
    bool PodeSerAtleta,
    bool PodeSerComplemento);

public record AcademiaInfluenciaDto(
    Guid TeamId,
    string Time,
    int Influencia,
    decimal Desconto,
    decimal? Caixa,
    double IndiceCaixa,
    int Reputacao,
    double IndiceReputacao);

public record AcademiaLanceDto(
    Guid LanceId,
    Guid AdministradorId,
    string Administrador,
    Guid? ParceiroId,
    string? Parceiro,
    int PercentualAdministrador,
    bool ParceiroConfirmou,
    decimal Valor,
    int Influencia,
    decimal ValorComDesconto,
    decimal SaldoExigido,
    DateTime AtualizadoEm);

/// <summary>Leilão aberto visto por um clube: o lance dele e os convites de parceria para ele.</summary>
public record AcademiaLeilaoDoClubeDto(
    Guid LeilaoId,
    Guid AcademiaId,
    string Academia,
    CategoriaAcademia Categoria,
    int Temporada,
    decimal ValorBase,
    decimal TetoLance,
    decimal Manutencao,
    AcademiaLanceDto? MeuLance,
    IReadOnlyList<AcademiaLanceDto> ConvitesDeParceria,
    /// <summary>Leilão aberto: todos os lances, do maior para o menor (o primeiro é quem está na frente).</summary>
    IReadOnlyList<AcademiaLanceDto> Lances,
    decimal LanceMinimo,
    /// <summary>Quando fecha (UTC); nulo = sem relógio.</summary>
    DateTime? FechaEm);

public record AcademiaPainelDoClubeDto(
    Guid TeamId,
    string Time,
    int Temporada,
    int? Influencia,
    decimal? Desconto,
    decimal CaixaDisponivel,
    IReadOnlyList<AcademiaLeilaoDoClubeDto> Leiloes,
    IReadOnlyList<(Guid TeamId, string Nome)> Clubes);

/// <summary>Linha da prévia de cobrança (manutenção ou imposto) por academia.</summary>
public record AcademiaCobrancaPreviaDto(
    Guid AcademiaId,
    string Academia,
    CategoriaAcademia Categoria,
    decimal Saldo,
    decimal Valor,
    decimal DaAcademia,
    decimal DosClubes,
    decimal NaoPago,
    string? Donos,
    bool JaCobrada);

public record AcademiaSaidaPorIdadeDto(Guid VinculoId, string Academia, string Nome, int? Idade, bool Complemento);

/// <summary>Página "Minha academia" (só os donos; o admin escolhe qualquer uma).</summary>
public record MinhaAcademiaDto(
    AcademiaDetalheDto Detalhe,
    string? LigaBase,
    MinhaAcademiaTabelaDto? Tabela,
    IReadOnlyList<MinhaAcademiaJogoDto> Jogos,
    IReadOnlyDictionary<int, MinhaAcademiaNumerosDto> Numeros);

public record MinhaAcademiaTabelaDto(int Posicao, int Times, int Pontos, int Jogos, int Vitorias, int Empates, int Derrotas, int GolsPro, int GolsContra);

public record MinhaAcademiaJogoDto(int Rodada, DateTime? DataHora, bool Mandante, string Adversario, int GolsPro, int GolsContra, bool Encerrada);

/// <summary>Números do atleta na Liga de Base mais recente.</summary>
public record MinhaAcademiaNumerosDto(int Jogos, int Gols, int Assistencias, decimal? Media);
