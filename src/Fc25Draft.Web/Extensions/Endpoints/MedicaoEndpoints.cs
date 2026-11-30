using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Fc25Draft.Core.Interfaces;

namespace Fc25Draft.Web.Extensions.Endpoints;

/// <summary>
/// Recebe os números de velocidade medidos no navegador (wwwroot/js/medicao.js) para a tela /admin/desempenho.
/// Público e sem login: só aceita as métricas conhecidas, valores possíveis e lote pequeno.
/// </summary>
public static partial class MedicaoEndpoints
{
    private static readonly HashSet<string> Metricas = ["LCP", "FCP", "TTFB", "CLS", "INP", "PRONTA", "TELA"];
    private static readonly HashSet<string> Redes = ["slow-2g", "2g", "3g", "4g"];
    private const int MaxPorLote = 30;
    private const int MaxBytes = 8 * 1024;
    private const string Limite = "medicao";

    /// <summary>Cada IP manda no máximo 30 lotes por minuto (quem usa o site manda 1 a cada tela escondida).</summary>
    public static void ConfigurarLimite(RateLimiterOptions o)
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.AddPolicy(Limite, ctx => RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    public sealed record Lote(string? A, string? R, List<Item>? M);
    public sealed record Item(string? P, string? N, double V);

    public static IEndpointRouteBuilder MapMedicaoEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/medicao", async (HttpContext ctx, IMedicoesNavegadorService svc, CancellationToken ct) =>
        {
            if (ctx.Request.ContentLength is null or > MaxBytes) return Results.StatusCode(413);

            Lote? lote;
            try { lote = await ctx.Request.ReadFromJsonAsync<Lote>(ct); }
            catch { return Results.BadRequest(); }
            if (lote?.M is not { Count: > 0 and <= MaxPorLote }) return Results.BadRequest();

            var aparelho = lote.A == "celular" ? "celular" : "computador";
            var rede = lote.R is not null && Redes.Contains(lote.R) ? lote.R : null;

            var validas = new List<MedicaoRecebida>();
            foreach (var item in lote.M)
            {
                if (item.N is null || !Metricas.Contains(item.N) || !double.IsFinite(item.V) || item.V < 0) continue;
                if (item.V > (item.N == "CLS" ? 10 : 120_000)) continue;
                var pagina = Normalizar(item.P);
                if (pagina is null) continue;
                validas.Add(new MedicaoRecebida(pagina, item.N, Math.Round(item.V, item.N == "CLS" ? 4 : 0), aparelho, rede));
            }

            if (validas.Count > 0) await svc.RegistrarAsync(validas, ct);
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting(Limite);

        return app;
    }

    /// <summary>
    /// "/times/3f2c...-..." → "/times/{id}": tira query, números e códigos, para juntar a mesma tela de clubes diferentes
    /// (e para não guardar nada que identifique alguém).
    /// </summary>
    internal static string? Normalizar(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || caminho[0] != '/') return null;
        var semQuery = caminho.Split('?', '#')[0].ToLowerInvariant();
        var partes = semQuery.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Take(4)
            .Select(p => Parametro().IsMatch(p) ? "{id}" : p);
        var pagina = "/" + string.Join('/', partes);
        return pagina.Length <= 80 ? pagina : pagina[..80];
    }

    // Número, GUID ou código longo com dígitos (token, hash): vira {id}.
    [GeneratedRegex(@"^(\d+|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|(?=.*\d)[0-9a-z_-]{16,})$")]
    private static partial Regex Parametro();
}
