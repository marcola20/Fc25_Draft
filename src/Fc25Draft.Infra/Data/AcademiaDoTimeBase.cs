using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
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

    /// <summary>
    /// Sobe e desce que vale agora: aberta, o clube ainda é dono da academia e o jogador continua onde estava (quem
    /// desceu, no clube; quem subiu, na academia). Vendeu/emprestou ou deixou de ser dono: para de valer sozinha.
    /// </summary>
    public static IQueryable<AcademiaCessao> CessoesValendo(this DraftDbContext db) =>
        db.AcademiaCessoes.Where(c => c.FimEm == null
            && db.AcademiaConcessoes.Any(k => k.AcademiaId == c.AcademiaId && k.EncerradaEm == null
                && (k.AdministradorId == c.TimeId || k.ParceiroId == c.TimeId))
            && ((c.Tipo == TipoCessaoAcademia.Subida
                    && db.AcademiaVinculos.Any(v => v.PlayerId == c.PlayerId && v.AcademiaId == c.AcademiaId && v.SaidaEm == null))
                || (c.Tipo == TipoCessaoAcademia.Descida
                    && db.TeamRosters.Any(r => r.PlayerId == c.PlayerId && r.TeamId == c.TimeId))));

    /// <summary>
    /// Elenco do time da base: jogadores com vínculo aberto na academia, menos quem subiu para o clube de um sócio,
    /// mais quem desceu do clube de um sócio.
    /// </summary>
    public static IQueryable<Player> ElencoDaAcademia(this DraftDbContext db, Guid academiaId) =>
        db.Players.Where(p =>
            (db.AcademiaVinculos.Any(v => v.PlayerId == p.PlayerId && v.AcademiaId == academiaId && v.SaidaEm == null)
                && !db.CessoesValendo().Any(c => c.PlayerId == p.PlayerId && c.Tipo == TipoCessaoAcademia.Subida))
            || db.CessoesValendo().Any(c => c.PlayerId == p.PlayerId && c.AcademiaId == academiaId && c.Tipo == TipoCessaoAcademia.Descida));

    /// <summary>Atletas da academia que subiram para este clube (jogam por ele em qualquer competição).</summary>
    public static IQueryable<int> SubidosParaOClube(this DraftDbContext db, Guid teamId) =>
        db.CessoesValendo().Where(c => c.TimeId == teamId && c.Tipo == TipoCessaoAcademia.Subida).Select(c => c.PlayerId);

    /// <summary>Jogadores deste clube que desceram para a base (não jogam pelo clube enquanto isso).</summary>
    public static IQueryable<int> DescidosDoClube(this DraftDbContext db, Guid teamId) =>
        db.CessoesValendo().Where(c => c.TimeId == teamId && c.Tipo == TipoCessaoAcademia.Descida).Select(c => c.PlayerId);
}
