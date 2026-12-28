using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Data;

/// <summary>Quem está com o token: a pessoa e o clube onde ela está agora.</summary>
public record AcessoDoToken(Guid TreinadorId, string Nome, PapelTreinador Papel, Guid TimeId, string TimeNome);

/// <summary>
/// O token é da pessoa, não do time. Quem manda no clube é a passagem em aberto:
/// quem saiu não abre mais nada, e quem trocou de time leva o acesso junto.
/// </summary>
public static class AcessoPorToken
{
    public static async Task<AcessoDoToken?> AcessoPorTokenAsync(this DraftDbContext db, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        var exato = token.Trim();
        var limpo = exato.ToUpperInvariant();

        var doTreinador = await db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Ate == null && p.Treinador.Ativo && p.Treinador.Token.ToUpper() == limpo)
            .Select(p => new AcessoDoToken(p.TreinadorId, p.Treinador.Nome, p.Papel, p.TimeId, p.Time.TeamName))
            .FirstOrDefaultAsync(ct);
        if (doTreinador is not null) return doTreinador;

        // Token de admin ligado a uma pessoa: vale o clube dela, como se fosse o token de treinador.
        var pessoa = await db.AdminTokens.AsNoTracking()
            .Where(a => a.IsActive && a.Token == exato && a.TreinadorId != null)
            .Select(a => a.TreinadorId)
            .FirstOrDefaultAsync(ct);
        if (pessoa is null) return null;

        return await db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Ate == null && p.Treinador.Ativo && p.TreinadorId == pessoa)
            .Select(p => new AcessoDoToken(p.TreinadorId, p.Treinador.Nome, p.Papel, p.TimeId, p.Time.TeamName))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>O clube que o token comanda hoje, ou nulo para quem está sem time.</summary>
    public static async Task<Guid?> TimeIdPorTokenAsync(this DraftDbContext db, string? token, CancellationToken ct = default)
        => (await db.AcessoPorTokenAsync(token, ct))?.TimeId;

    /// <summary>Se o token dá acesso a este clube (treinador ou auxiliar, tanto faz).</summary>
    public static async Task<bool> TokenComandaAsync(this DraftDbContext db, string? token, Guid timeId, CancellationToken ct = default)
        => await db.TimeIdPorTokenAsync(token, ct) == timeId;

    /// <summary>
    /// O administrador de acesso total por trás do token. O restrito a algumas áreas não passa aqui:
    /// o que ele pode fazer confere com a sobrecarga que recebe a área.
    /// </summary>
    public static async Task<AdminToken?> AdminPorTokenAsync(this DraftDbContext db, string? token, CancellationToken ct = default)
        => await db.QualquerAdminPorTokenAsync(token, ct) is { } admin && admin.AcessoTotal() ? admin : null;

    /// <summary>O administrador do token, se tem acesso total ou a esta área.</summary>
    public static async Task<AdminToken?> AdminPorTokenAsync(this DraftDbContext db, string? token, AreaAdmin area, CancellationToken ct = default)
        => await db.QualquerAdminPorTokenAsync(token, ct) is { } admin && admin.Pode(area) ? admin : null;

    /// <summary>
    /// O administrador ativo por trás do token, total ou restrito: o próprio token de admin ou o token de
    /// treinador da pessoa ligada a ele. Só diz quem é (login, log); não serve para liberar ação.
    /// </summary>
    public static async Task<AdminToken?> QualquerAdminPorTokenAsync(this DraftDbContext db, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        var limpo = token.Trim();
        var maiusculo = limpo.ToUpperInvariant();

        return await db.AdminTokens.AsNoTracking()
            .Where(a => a.IsActive
                && (a.Token == limpo
                    || (a.Treinador != null && a.Treinador.Ativo && a.Treinador.Token.ToUpper() == maiusculo)))
            .OrderByDescending(a => a.Token == limpo)
            .FirstOrDefaultAsync(ct);
    }
}
