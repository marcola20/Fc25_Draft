using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.DTOs;

/// <summary>Um administrador da liga, com o token que ele usa para entrar. <c>Areas</c> nulo: acesso total.</summary>
public record AdministradorDto(
    Guid AdminTokenId,
    string Nome,
    string Token,
    bool Ativo,
    bool Principal,
    Guid? TreinadorId,
    string? TreinadorNome,
    DateTime CriadoEmUtc,
    DateTime? UltimoUsoUtc,
    IReadOnlyList<AreaAdmin>? Areas);

/// <summary>Cria (sem id) ou atualiza um administrador. Sem token informado, gera um. <c>Areas</c> nulo: acesso total.</summary>
public record AdministradorSalvarRequest(
    Guid? AdminTokenId,
    string Nome,
    string? Token,
    bool Ativo,
    Guid? TreinadorId,
    IReadOnlyList<AreaAdmin>? Areas);
