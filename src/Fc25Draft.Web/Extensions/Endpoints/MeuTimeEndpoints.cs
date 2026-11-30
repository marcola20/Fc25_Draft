using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;

namespace Fc25Draft.Web.Extensions.Endpoints;

/// <summary>
/// Dados do time do token para o treinador usar fora do site (análises, apps próprios). O token só abre o clube
/// em que a pessoa está agora: não há como pedir os dados de outro time.
/// </summary>
public static class MeuTimeEndpoints
{
    /// <summary>Qualquer origem pode chamar (o acesso é pelo token no cabeçalho, não por cookie).</summary>
    public const string PoliticaCors = "ApiDoTime";

    public static IEndpointRouteBuilder MapMeuTimeEndpoints(this IEndpointRouteBuilder api)
    {
        // GET /api/meu-time/partidas[?temporada=2011]
        // Cabeçalho: Authorization: Bearer <token do treinador>  (ou X-Team-Token: <token>)
        api.MapGet("/meu-time/partidas", async (
                int? temporada,
                HttpContext httpContext,
                DraftDbContext db,
                IPartidasDoTimeService service,
                CancellationToken ct) =>
            {
                if (await db.TimeIdPorTokenAsync(TokenDoPedido(httpContext.Request), ct) is not Guid timeId)
                    return Results.Json(new { message = "Token sem time: use o token de treinador de um clube." },
                        statusCode: StatusCodes.Status401Unauthorized);

                var dados = await service.DoTimeAsync(timeId, temporada, ct);
                return dados is null ? Results.NotFound(new { message = "Time não encontrado." }) : Results.Ok(dados);
            })
            .RequireCors(PoliticaCors);

        return api;
    }

    private static string? TokenDoPedido(HttpRequest request)
    {
        var autorizacao = request.Headers.Authorization.FirstOrDefault();
        const string prefixo = "Bearer ";
        if (autorizacao is not null && autorizacao.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            return autorizacao[prefixo.Length..].Trim();
        return request.Headers["X-Team-Token"].FirstOrDefault()?.Trim();
    }
}
