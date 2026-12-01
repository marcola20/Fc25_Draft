using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Web.Services;

namespace Fc25Draft.Web.Extensions.Endpoints;

/// <summary>
/// A fila de artes para o Artista CBFV (agente no PC do admin), com o token de admin no Authorization:
///   GET  /api/admin/artes/pendentes        procura fatos novos e devolve os pedidos com os dados prontos
///        ?tipos=rodada,selecao             só esses tipos; sem filtro, todos menos "rodada" (só vai para quem pede)
///   POST /api/admin/artes/{id}/concluir    { "ok": true } ou { "ok": false, "erro": "..." }
/// </summary>
public static class ArtesEndpoints
{
    public static IEndpointRouteBuilder MapArtesEndpoints(this IEndpointRouteBuilder app)
    {
        var artes = app.MapGroup("/admin/artes").RequireAuthorization("AdminOnly");

        artes.MapGet("/pendentes", async (string? tipos, IArtesService svc, EscudoService escudos, CancellationToken ct) =>
        {
            var filtro = string.IsNullOrWhiteSpace(tipos)
                ? null
                : tipos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var pedidos = await svc.PendentesAsync(filtro, ct);
            return Results.Ok(pedidos.Select(p => p.Rodada is null ? p : p with { Rodada = ComEscudos(p.Rodada, escudos) }).ToList());
        });

        artes.MapPost("/{id:guid}/concluir", async (Guid id, ConcluirPedidoArteRequest corpo, IArtesService svc, CancellationToken ct) =>
        {
            try
            {
                await svc.ConcluirAsync(id, corpo.Ok, corpo.Erro, ct);
                return Results.NoContent();
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { message = ex.Message });
            }
        });

        return app;
    }

    /// <summary>O caminho do escudo de cada time (o padrão quando não há arquivo com o nome dele).</summary>
    private static RodadaArteDto ComEscudos(RodadaArteDto r, EscudoService escudos) => r with
    {
        Jogos = r.Jogos.Select(j => j with { EscudoCasa = escudos.GetEscudo(j.Casa), EscudoFora = escudos.GetEscudo(j.Fora) }).ToList(),
        Tabela = r.Tabela.Select(l => l with { Escudo = escudos.GetEscudo(l.Time) }).ToList()
    };
}
