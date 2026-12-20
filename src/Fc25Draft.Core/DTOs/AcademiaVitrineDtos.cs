namespace Fc25Draft.Core.DTOs;

/// <summary>
/// Vitrine pública dos atletas de academia (aba Elencos da Liga de Base): de qual academia é cada time e cada jogador,
/// quem é complemento e quem aceita proposta agora. Sem caixa, departamentos ou potencial.
/// </summary>
public sealed record AcademiaVitrineDto(
    bool MercadoAberto,
    IReadOnlyDictionary<Guid, AcademiaVitrineTimeDto> PorTime,
    IReadOnlyDictionary<int, AcademiaVitrineAtletaDto> PorJogador);

/// <summary>A academia dona do time da base.</summary>
public sealed record AcademiaVitrineTimeDto(Guid AcademiaId, string Academia, bool TemDono);

/// <summary>
/// <paramref name="AceitaProposta"/>: atleta (não complemento) de academia com dono e mercado aberto — o cartão de
/// proposta da página do jogador vai abrir. Sócio da academia vê o selo, mas lá usa a compra facilitada.
/// </summary>
public sealed record AcademiaVitrineAtletaDto(Guid AcademiaId, string Academia, bool Complemento, bool AceitaProposta);
