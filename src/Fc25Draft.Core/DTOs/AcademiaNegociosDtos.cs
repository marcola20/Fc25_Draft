using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.DTOs;

/// <summary>Atleta da academia na tela da proteção no draft.</summary>
public record AcademiaProtecaoAtletaDto(int PlayerId, string Nome, string? Posicao, int? Idade, int Overall,
    bool IdadeDeDraft, bool Protegido, bool NaProposta);

/// <param name="Limite">Quantos a categoria protege (Elite 4, Nacional 2, Regional 1).</param>
/// <param name="Travada">Draft em andamento: a lista não muda.</param>
/// <param name="PropostaPor">Sócio que propôs a lista que espera confirmação (nulo sem proposta).</param>
public record AcademiaProtecaoDto(int Limite, bool Travada, string? MotivoTrava, IReadOnlyList<AcademiaProtecaoAtletaDto> Atletas,
    string? PropostaPor, bool PossoConfirmar, bool TemParceiro);

/// <param name="Metas">As metas do atleta (pelo potencial e pela posição), em texto; nulo depois de conferidas.</param>
public record AcademiaCompraFacilitadaDto(Guid CompraId, int PlayerId, string Jogador, Guid CompradorId, string Comprador,
    StatusCompraFacilitada Status, decimal ValorReferencia, decimal ValorPago, decimal? Multa, int TemporadaMetas, string? Metas,
    string? Resultado, DateTime PedidaEm, bool PossoResponder, bool PossoCancelar, string? Andamento);

/// <summary>Atleta que o sócio pode levar na compra facilitada: valor no site, quanto paga agora (50%) e as metas que terá.</summary>
public record AcademiaCompraOpcaoDto(int PlayerId, string Nome, string? Posicao, int? Idade, int Overall, decimal Valor, decimal Pagar,
    string Metas);

public record AcademiaPropostaDto(Guid PropostaId, int PlayerId, string Jogador, Guid CompradorId, string Comprador, decimal Valor,
    StatusPropostaAcademia Status, DateTime CriadaEm, bool AceitaPeloAdministrador, bool AceitaPeloParceiro, bool PossoResponder);

/// <summary>Aba "Negócios" da Minha Academia.</summary>
/// <param name="CompraAberta">Fim de temporada com o mercado aberto: a compra facilitada pode ser pedida.</param>
public record AcademiaNegociosDto(bool SouDono, AcademiaProtecaoDto Protecao, bool CompraAberta, string? MotivoSemCompra, int ComprasLivres,
    IReadOnlyList<AcademiaCompraOpcaoDto> OpcoesDeCompra, IReadOnlyList<AcademiaCompraFacilitadaDto> Compras,
    IReadOnlyList<AcademiaPropostaDto> Propostas, bool MercadoAberto);

/// <summary>Na página do jogador: ele é de academia e o clube logado pode fazer proposta?</summary>
public record AcademiaPropostaInfoDto(Guid AcademiaId, string Academia, decimal ValorNoSite, decimal Minimo, bool PossoPropor,
    string? MotivoNao, AcademiaPropostaDto? MinhaPendente);
