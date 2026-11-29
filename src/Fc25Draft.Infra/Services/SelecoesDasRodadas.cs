using System.Linq.Expressions;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// A seleção de cada rodada a partir das notas oficiais, a mesma para o site e para a arte do Telegram. Na regra
/// nova (<see cref="SelecaoDaRodada.RegraNova"/>) a posição é a que o jogador fez no jogo (registro do PES) e a
/// formação é a que mais soma; rodada encerrada antes dela fica com o 4-3-3 pela posição do cadastro.
/// </summary>
public static class SelecoesDasRodadas
{
    /// <summary>A seleção de uma rodada e se ela saiu pela regra nova.</summary>
    public sealed record Selecao(IReadOnlyList<EscolhidoDaSelecao> Escolhidos, bool RegraNova);

    public static async Task<Dictionary<Guid, Selecao>> MontarAsync(
        DraftDbContext db, Expression<Func<LigaNotaJogador, bool>> filtro, CancellationToken ct)
    {
        var notas = await db.LigaNotasJogadores.AsNoTracking()
            .Where(filtro)
            .Select(n => new
            {
                n.Partida.RodadaId, n.PartidaId, n.JogadorId, n.Jogador.Name, n.Jogador.PositionId,
                n.TimeId, TimeNome = n.Time.TeamName, n.Nota, n.MelhorEmCampo
            })
            .ToListAsync(ct);
        if (notas.Count == 0) return new();

        var rodadas = notas.Select(n => n.RodadaId).Distinct().ToList();
        var partidas = notas.Select(n => n.PartidaId).Distinct().ToList();

        // Rodada com jogo ainda aberto conta como nova (ainda não encerrou).
        var regraNova = (await db.LigaPartidas.AsNoTracking()
                .Where(p => rodadas.Contains(p.RodadaId))
                .Select(p => new { p.RodadaId, p.EncerradaEm })
                .ToListAsync(ct))
            .GroupBy(p => p.RodadaId)
            .ToDictionary(g => g.Key, g => g.Any(p => p.EncerradaEm is null)
                || SelecaoDaRodada.RegraNova(g.Max(p => p.EncerradaEm)));

        // Onde cada um jogou no jogo (a primeira linha dele no registro).
        var jogadas = (await db.LigaEstatisticasJogadores.AsNoTracking()
                .Where(x => partidas.Contains(x.PartidaId) && x.JogadorId != null)
                .Select(x => new { x.PartidaId, JogadorId = x.JogadorId!.Value, x.Posicao, x.Ordem })
                .ToListAsync(ct))
            .GroupBy(x => (x.PartidaId, x.JogadorId))
            .ToDictionary(g => g.Key, g => SelecaoDaRodada.PosicaoDoPes(g.OrderBy(x => x.Ordem).First().Posicao));

        return notas
            .GroupBy(n => n.RodadaId)
            .ToDictionary(g => g.Key, g =>
            {
                var nova = regraNova.GetValueOrDefault(g.Key, true);
                return new Selecao(SelecaoDaRodada.Montar(g.Select(n => new NotaDoJogo(
                        n.JogadorId, n.Name,
                        nova ? jogadas.GetValueOrDefault((n.PartidaId, n.JogadorId)) ?? n.PositionId : n.PositionId,
                        n.TimeId, n.TimeNome, n.Nota, n.MelhorEmCampo)),
                    nova), nova);
            });
    }
}
