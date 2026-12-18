using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Data;

/// <summary>
/// O time da Liga de Base de cada academia é um <see cref="Team"/> comum (EhBase). O elenco dele não fica em
/// TeamRosters: são os vínculos abertos da academia (atletas + complementos). Quem manda nele são os clubes da
/// concessão em aberto (administrador e parceiro), com o token do próprio clube — igual à escalação do clube.
/// </summary>
public static class AcademiaDoTimeBase
{
    /// <summary>A academia dona deste time da base, ou nulo se não for time de academia.</summary>
    public static Task<Guid?> AcademiaDoTimeAsync(this DraftDbContext db, Guid teamId, CancellationToken ct = default) =>
        db.Academias.AsNoTracking()
            .Where(a => a.TimeBaseId == teamId)
            .Select(a => (Guid?)a.AcademiaId)
            .FirstOrDefaultAsync(ct);

    /// <summary>Clubes que administram a academia hoje (concessão em aberto): administrador e parceiro.</summary>
    public static async Task<IReadOnlyList<Guid>> DonosDaAcademiaAsync(this DraftDbContext db, Guid academiaId, CancellationToken ct = default)
    {
        var c = await db.AcademiaConcessoes.AsNoTracking()
            .Where(x => x.AcademiaId == academiaId && x.EncerradaEm == null)
            .OrderByDescending(x => x.CriadaEm)
            .Select(x => new { x.AdministradorId, x.ParceiroId })
            .FirstOrDefaultAsync(ct);
        if (c is null) return Array.Empty<Guid>();
        return c.ParceiroId is Guid p ? new[] { c.AdministradorId, p } : new[] { c.AdministradorId };
    }

    /// <summary>A academia que o clube administra hoje (cada clube fica em uma só), ou nulo.</summary>
    public static Task<Guid?> AcademiaDoClubeAsync(this DraftDbContext db, Guid timeId, CancellationToken ct = default) =>
        db.AcademiaConcessoes.AsNoTracking()
            .Where(x => x.EncerradaEm == null && (x.AdministradorId == timeId || x.ParceiroId == timeId))
            .OrderByDescending(x => x.CriadaEm)
            .Select(x => (Guid?)x.AcademiaId)
            .FirstOrDefaultAsync(ct);

    /// <summary>Se o token é de um clube dono da academia deste time da base.</summary>
    public static async Task<bool> TokenComandaTimeBaseAsync(this DraftDbContext db, string? token, Guid teamId, CancellationToken ct = default)
    {
        var academia = await db.AcademiaDoTimeAsync(teamId, ct);
        if (academia is null) return false;
        var clube = await db.TimeIdPorTokenAsync(token, ct);
        if (clube is null) return false;
        return (await db.DonosDaAcademiaAsync(academia.Value, ct)).Contains(clube.Value);
    }

    /// <summary>Elenco do time da base: jogadores com vínculo aberto na academia.</summary>
    public static IQueryable<Player> ElencoDaAcademia(this DraftDbContext db, Guid academiaId) =>
        db.Players.Where(p => db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.AcademiaId == academiaId && v.SaidaEm == null));
}
