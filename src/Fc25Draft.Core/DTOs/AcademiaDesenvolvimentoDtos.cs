using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.DTOs;

public record AcademiaDepartamentoDto(
    DepartamentoAcademia Tipo,
    string Nome,
    string Efeito,
    int Nivel,
    decimal TotalPago,
    decimal CustoNivelII,
    decimal CustoNivelIII,
    /// <summary>Quanto custa subir ao próximo nível (nulo se já está no III).</summary>
    decimal? ProximoCusto);

public record AcademiaDepartamentosDto(
    Guid AcademiaId,
    string Academia,
    /// <summary>Caixa da academia; nulo para quem não pode ver.</summary>
    decimal? Saldo,
    /// <summary>Quem vê é o administrador da concessão ativa (ou admin).</summary>
    bool PodeComprar,
    /// <summary>Motivo de não poder comprar agora (ex.: manutenção em aberto).</summary>
    string? Bloqueio,
    IReadOnlyList<AcademiaDepartamentoDto> Itens);

/// <summary>Potencial de um atleta (só admin).</summary>
public record AcademiaPotencialDto(
    int PlayerId,
    string Nome,
    int Potencial,
    int PotencialInicial,
    int TemporadasSemPd,
    int PerdaARecuperar,
    int? UltimaTemporada);

public record AcademiaPdLinhaDto(
    Guid Id,
    int PlayerId,
    string Nome,
    string? Posicao,
    Guid AcademiaId,
    string Academia,
    CategoriaAcademia Categoria,
    int Idade,
    int Overall,
    int Jogos,
    double? Media,
    int Potencial,
    int PdBase,
    int PdIdade,
    int PdPotencial,
    int PdDesempenho,
    int PdCentro,
    int PdEspecial,
    int PdAnalise,
    int Total,
    int Livres,
    DepartamentoAcademia? Especial,
    /// <summary>A academia tem Técnico e Físico: o admin escolhe qual dos dois o atleta recebe.</summary>
    bool PodeTrocarEspecial,
    int[] Distribuicao,
    int? AtributoEspecial,
    /// <summary>Atributos atuais (25, ordem de AtributosPes.Todos); nulo sem atributos do jogo.</summary>
    int[]? Atributos,
    /// <summary>Problema que impede aplicar (sem atributos, distribuição incompleta...).</summary>
    string? Problema,
    int PotencialPrevisto,
    string MotivoPotencial,
    DateTime? AplicadoEm,
    int? OverallAntes,
    int? OverallDepois);

public record AcademiaPdPreviaDto(
    int Temporada,
    DateTime? AplicadoEm,
    IReadOnlyList<AcademiaPdLinhaDto> Linhas);

public record AcademiaReputacaoDto(
    Guid Id,
    int Temporada,
    Guid TeamId,
    string Time,
    string? Academia,
    string? Jogador,
    string Tipo,
    int Pontos,
    string Descricao,
    DateTime CriadaEm);

public record AcademiaReputacaoTotalDto(Guid TeamId, string Time, int Pontos);
