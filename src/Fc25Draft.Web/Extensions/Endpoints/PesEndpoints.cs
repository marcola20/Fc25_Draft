using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Web.Extensions.Endpoints
{
    /// <summary>Endpoints usados pelo Editor PES (programa no PC do admin que edita o save do jogo).</summary>
    public static class PesEndpoints
    {
        public static IEndpointRouteBuilder MapPesEndpoints(this IEndpointRouteBuilder routes)
        {
            var pes = routes.MapGroup("/admin/pes").RequireAuthorization("AdminOnly");

            // Todos os jogadores com o ID do PES ligado, numa chamada só.
            pes.MapGet("/ligacoes", async (DraftDbContext db, CancellationToken ct) =>
                Results.Ok(await db.Players
                    .AsNoTracking()
                    .OrderBy(p => p.PlayerId)
                    .Select(p => new LigacaoPesDto(
                        p.PlayerId,
                        p.Name,
                        p.PositionId,
                        p.Age,
                        p.Overall,
                        p.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault(),
                        p.Atributos == null ? null : p.Atributos.PesId,
                        p.TeamRosters.Select(r => r.NumeroCamisa).FirstOrDefault()))
                    .ToListAsync(ct)));

            // Liga de base: o sorteio do Editor PES (times da Série B do jogo, formação e elenco de cada um).
            pes.MapPut("/liga-base", async (ILigaBaseService ligaBase, LigaBaseRequest request, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await ligaBase.DefinirAsync(request, ct));
                }
                catch (InvalidOperationException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Camisas que estão no jogo: preenche só quem ainda não tem número no site (nunca troca o do técnico).
            pes.MapPut("/camisas", async (ICamisasService camisas, List<CamisaRequest> itens, CancellationToken ct) =>
                Results.Ok(await camisas.PreencherDoPesAsync(itens, ct)));

            // Grava as ligações conferidas no editor; os atributos vêm da base do PES embutida.
            // ?atualizarAtributos=true: quem já estava ligado também recebe os atributos da base.
            pes.MapPut("/ligacoes", async (IBasePesService basePes, List<DefinirLigacaoPesDto> itens,
                bool? atualizarAtributos, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await basePes.DefinirLigacoesAsync(itens, atualizarAtributos ?? false, ct));
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Quantos anos somar à idade do jogo (2008) para um jogador novo entrar com a idade da liga.
            pes.MapGet("/idade-da-liga", async (IIdadesService idades, CancellationToken ct) =>
                Results.Ok(await idades.GetIdadeDaLigaAsync(ct)));

            // Aposentados: o editor tira dos clubes no save.
            pes.MapGet("/aposentados", async (IAposentadoriaService aposentadoria, CancellationToken ct) =>
                Results.Ok(await aposentadoria.ListAposentadosParaPesAsync(ct)));

            // Evoluções feitas no site (venda rápida) que o editor ainda tem que gravar no save.
            pes.MapGet("/evolucoes", async (ISincronizacaoPesService sync, CancellationToken ct) =>
                Results.Ok(await sync.EvolucoesPendentesAsync(ct)));

            // Depois de gravar o save: confirma as evoluções aplicadas e manda os atributos que ficaram no jogo.
            pes.MapPost("/sincronizar", async (ISincronizacaoPesService sync, SincronizarPesDto dados, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await sync.SincronizarAsync(dados, ct));
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Overall de todos pela fórmula do PES. ?gravar=true grava; sem ele, só mostra o que mudaria.
            pes.MapPost("/recalcular-overall", async (ISincronizacaoPesService sync, bool? gravar, CancellationToken ct) =>
                Results.Ok(await sync.RecalcularTodosAsync(gravar ?? false, ct)));

            return routes;
        }
    }
}
