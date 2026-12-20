using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Pontos de Reputação (Art. 16) dados automaticamente. Usa o DbContext de quem chama e não salva.
/// O PR vai aos dois clubes da concessão ativa da academia formadora (administrador e parceiro, cada um com os pontos
/// inteiros); sem concessão, ninguém ganha.
/// </summary>
public static class AcademiaReputacoes
{
    /// <summary>Marco de atleta: uma vez por atleta e tipo (a seleção da temporada, uma vez por atleta e temporada).</summary>
    internal static async Task MarcoAsync(DraftDbContext db, string tipo, int playerId, Guid academiaId, int temporada, string descricao,
        DateTime agoraUtc, CancellationToken ct)
    {
        var porTemporada = AcademiasDesenvolvimento.ReputacaoPorTemporada(tipo);
        if (db.AcademiaReputacoes.Local.Any(r => r.Tipo == tipo && r.PlayerId == playerId && (!porTemporada || r.Temporada == temporada))) return;
        if (await db.AcademiaReputacoes.AnyAsync(r => r.Tipo == tipo && r.PlayerId == playerId && (!porTemporada || r.Temporada == temporada), ct)) return;
        var concessao = await AcademiaReceitas.ConcessaoAtivaAsync(db, academiaId, temporada, ct);
        if (concessao is null) return;

        var regra = AcademiasDesenvolvimento.RegraReputacao(tipo);
        Dar(db, concessao, academiaId, temporada, playerId, tipo, regra.Pontos, descricao, agoraUtc);
    }

    /// <summary>Lança o PR para cada clube da concessão (administrador e parceiro). Não salva.</summary>
    internal static void Dar(DraftDbContext db, AcademiaConcessao concessao, Guid academiaId, int temporada, int? playerId, string tipo,
        int pontos, string descricao, DateTime agoraUtc)
    {
        var texto = descricao.Length > 200 ? descricao[..197] + "..." : descricao;
        foreach (var teamId in Donos(concessao))
            db.AcademiaReputacoes.Add(new AcademiaReputacao
            {
                Id = Guid.NewGuid(), Temporada = temporada, TeamId = teamId, AcademiaId = academiaId,
                PlayerId = playerId, Tipo = tipo, Pontos = pontos, Descricao = texto, CriadaEm = agoraUtc
            });
    }

    internal static IEnumerable<Guid> Donos(AcademiaConcessao c) =>
        c.ParceiroId is Guid p ? new[] { c.AdministradorId, p } : new[] { c.AdministradorId };

    /// <summary>Quantos PR (eventos, não linhas: a dupla ganha uma linha cada) entraram no contexto desde <paramref name="antes"/>.</summary>
    internal static int NovosEventos(DraftDbContext db, IReadOnlySet<AcademiaReputacao> antes) =>
        db.AcademiaReputacoes.Local.Where(r => !antes.Contains(r)).Select(r => (r.Tipo, r.PlayerId, r.AcademiaId, r.Temporada)).Distinct().Count();

    /// <summary>Academia que formou o jogador por último (sem complemento); nula se nunca passou por academia.</summary>
    internal static async Task<Guid?> AcademiaFormadoraAsync(DraftDbContext db, int playerId, CancellationToken ct) =>
        await db.AcademiaVinculos.Where(v => v.PlayerId == playerId && !v.Complemento)
            .OrderByDescending(v => v.SaidaEm == null).ThenByDescending(v => v.EntradaEm)
            .Select(v => (Guid?)v.AcademiaId)
            .FirstOrDefaultAsync(ct);

    /// <summary>Divisão do clube (Série A ou B) na liga mais recente dele; nula se não joga nenhuma.</summary>
    internal static async Task<Divisao?> DivisaoDoClubeAsync(DraftDbContext db, Guid teamId, CancellationToken ct) =>
        await db.LigaTimes.Where(lt => lt.TimeId == teamId
                                       && (lt.Liga.Divisao == Divisao.SerieA || lt.Liga.Divisao == Divisao.SerieB))
            .OrderByDescending(lt => lt.Liga.Temporada).ThenByDescending(lt => lt.Liga.CriadoEm)
            .Select(lt => (Divisao?)lt.Liga.Divisao)
            .FirstOrDefaultAsync(ct);

    /// <summary>Saída da academia para um clube (draft ou leilão): Série A +10, Série B +6; e "negociado por mais de 30 mi".</summary>
    internal static async Task SaidaAsync(DraftDbContext db, Player player, Guid academiaId, Guid clubeId, string clubeNome,
        decimal? valorNegociado, int? temporada, DateTime agoraUtc, CancellationToken ct)
    {
        if (temporada is not int t) return;
        var divisao = await DivisaoDoClubeAsync(db, clubeId, ct);
        if (divisao == Divisao.SerieA)
            await MarcoAsync(db, AcademiasDesenvolvimento.ReputacaoSerieA, player.PlayerId, academiaId, t,
                $"{player.Name} foi para o {clubeNome} (Série A)", agoraUtc, ct);
        else if (divisao == Divisao.SerieB)
            await MarcoAsync(db, AcademiasDesenvolvimento.ReputacaoSerieB, player.PlayerId, academiaId, t,
                $"{player.Name} foi para o {clubeNome} (Série B)", agoraUtc, ct);

        if (valorNegociado is decimal v && v > AcademiasDesenvolvimento.ValorNegociacaoReputacao)
            await MarcoAsync(db, AcademiasDesenvolvimento.ReputacaoNegociado, player.PlayerId, academiaId, t,
                $"{player.Name} negociado por {AcademiaReceitas.Mi(v)} com o {clubeNome}", agoraUtc, ct);
    }

    /// <summary>Negociação entre clubes de quem passou por academia, por mais de 30 mi.</summary>
    internal static async Task NegociacaoAsync(DraftDbContext db, Player player, string clubeNome, decimal valor, int? temporada,
        DateTime agoraUtc, CancellationToken ct)
    {
        if (temporada is not int t || valor <= AcademiasDesenvolvimento.ValorNegociacaoReputacao) return;
        if (await AcademiaFormadoraAsync(db, player.PlayerId, ct) is not Guid academiaId) return;
        await MarcoAsync(db, AcademiasDesenvolvimento.ReputacaoNegociado, player.PlayerId, academiaId, t,
            $"{player.Name} negociado por {AcademiaReceitas.Mi(valor)} com o {clubeNome}", agoraUtc, ct);
    }
}
