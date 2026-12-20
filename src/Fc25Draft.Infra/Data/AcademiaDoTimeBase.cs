using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Data;

/// <summary>
/// O time da Liga de Base de cada academia é um <see cref="Team"/> comum (EhBase). O elenco dele não fica em
/// TeamRosters: são os vínculos abertos da academia (atletas + complementos). Quem manda nele são os clubes da
/// concessão em aberto (administrador e parceiro), com o token do próprio clube — igual à escalação do clube — e,
/// se a CBFV pôs um, o treinador da base, que só escala.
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

    /// <summary>
    /// Se o token escala este time da base: é de um clube dono da academia ou do treinador que a CBFV pôs na base
    /// (<see cref="Academia.TreinadorBaseId"/>) ou do auxiliar da base (<see cref="Academia.AuxiliarBaseId"/>), com ou sem clube.
    /// </summary>
    public static async Task<bool> TokenComandaTimeBaseAsync(this DraftDbContext db, string? token, Guid teamId, CancellationToken ct = default)
    {
        var academia = await db.Academias.AsNoTracking()
            .Where(a => a.TimeBaseId == teamId)
            .Select(a => new { a.AcademiaId, a.TreinadorBaseId, a.AuxiliarBaseId })
            .FirstOrDefaultAsync(ct);
        if (academia is null || string.IsNullOrWhiteSpace(token)) return false;

        if (academia.TreinadorBaseId is not null || academia.AuxiliarBaseId is not null)
        {
            var pessoa = await db.TreinadorIdPorTokenAsync(token, ct);
            if (pessoa is not null && (pessoa == academia.TreinadorBaseId || pessoa == academia.AuxiliarBaseId)) return true;
        }

        var clube = await db.TimeIdPorTokenAsync(token, ct);
        if (clube is null) return false;
        return (await db.DonosDaAcademiaAsync(academia.AcademiaId, ct)).Contains(clube.Value);
    }

    /// <summary>
    /// A pessoa por trás do token (token de treinador ou token de admin ligado a um treinador), tenha clube ou não.
    /// </summary>
    public static async Task<Guid?> TreinadorIdPorTokenAsync(this DraftDbContext db, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var exato = token.Trim();
        var maiusculo = exato.ToUpperInvariant();

        var treinador = await db.Treinadores.AsNoTracking()
            .Where(t => t.Ativo && t.Token.ToUpper() == maiusculo)
            .Select(t => (Guid?)t.TreinadorId)
            .FirstOrDefaultAsync(ct);
        if (treinador is not null) return treinador;

        return await db.AdminTokens.AsNoTracking()
            .Where(a => a.IsActive && a.Token == exato && a.TreinadorId != null && a.Treinador!.Ativo)
            .Select(a => a.TreinadorId)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Os times da base que o treinador do token escala por indicação da CBFV, como treinador ou auxiliar da base.</summary>
    public static async Task<IReadOnlyList<(Guid TimeBaseId, string TimeBase, string Academia, bool Auxiliar)>> BasesQueOTokenTreinaAsync(
        this DraftDbContext db, string? token, CancellationToken ct = default)
    {
        var treinador = await db.TreinadorIdPorTokenAsync(token, ct);
        if (treinador is null) return Array.Empty<(Guid, string, string, bool)>();
        var bases = await db.Academias.AsNoTracking()
            .Where(a => a.TreinadorBaseId == treinador || a.AuxiliarBaseId == treinador)
            .OrderBy(a => a.Nome)
            .Select(a => new { a.TimeBaseId, TimeBase = a.TimeBase.TeamName, a.Nome, Auxiliar = a.TreinadorBaseId != treinador })
            .ToListAsync(ct);
        return bases.Select(b => (b.TimeBaseId, b.TimeBase, b.Nome, b.Auxiliar)).ToList();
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
