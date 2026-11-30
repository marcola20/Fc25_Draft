using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Fc25Draft.Web.Services;

/// <summary>
/// Limites do rastreio de lentidão (seção "Rastreio" do appsettings ou variáveis Rastreio__...).
/// O que passar do limite vai para o log do Render como aviso, com o tempo e o que demorou.
/// </summary>
public sealed class RastreioOptions
{
    public const string Secao = "Rastreio";

    /// <summary>Pedido HTTP (página, API, foto) acima disto em ms vira aviso. 0 desliga.</summary>
    public int PedidoLentoMs { get; set; } = 1000;

    /// <summary>Comando no banco acima disto em ms vira aviso, com o SQL. 0 desliga.</summary>
    public int ConsultaLentaMs { get; set; } = 300;
}

/// <summary>
/// Avisa no log os pedidos HTTP lentos. As conexões que ficam abertas (circuito do Blazor e hubs) ficam de fora:
/// o tempo delas é o tempo que a pessoa ficou na página.
/// </summary>
public sealed class PedidosLentosMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<PedidosLentosMiddleware> _logger;
    private readonly int _limiteMs;

    public PedidosLentosMiddleware(RequestDelegate next, ILogger<PedidosLentosMiddleware> logger,
        Microsoft.Extensions.Options.IOptions<RastreioOptions> opcoes)
    {
        _next = next;
        _logger = logger;
        _limiteMs = opcoes.Value.PedidoLentoMs;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var caminho = ctx.Request.Path;
        if (_limiteMs <= 0 || caminho.StartsWithSegments("/_blazor") || caminho.StartsWithSegments("/hubs"))
        {
            await _next(ctx);
            return;
        }

        var inicio = Stopwatch.GetTimestamp();
        try
        {
            await _next(ctx);
        }
        finally
        {
            var ms = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
            if (ms >= _limiteMs)
                _logger.LogWarning("Pedido lento: {Metodo} {Caminho}{Query} -> {Status} em {Ms:F0} ms",
                    ctx.Request.Method, caminho, ctx.Request.QueryString, ctx.Response.StatusCode, ms);
        }
    }
}

/// <summary>
/// Avisa no log os comandos lentos no banco, de qualquer origem: página, API, serviço de fundo ou subida.
/// Só o SQL vai para o log (os valores dos parâmetros não).
/// </summary>
public sealed class ConsultasLentasInterceptor : DbCommandInterceptor
{
    private readonly ILogger<ConsultasLentasInterceptor> _logger;
    private readonly int _limiteMs;

    public ConsultasLentasInterceptor(ILogger<ConsultasLentasInterceptor> logger, int limiteMs)
    {
        _logger = logger;
        _limiteMs = limiteMs;
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Avaliar(command, eventData);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        Avaliar(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Avaliar(command, eventData);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        int result, CancellationToken cancellationToken = default)
    {
        Avaliar(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Avaliar(command, eventData);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        object? result, CancellationToken cancellationToken = default)
    {
        Avaliar(command, eventData);
        return ValueTask.FromResult(result);
    }

    private void Avaliar(DbCommand command, CommandExecutedEventData eventData)
    {
        var ms = eventData.Duration.TotalMilliseconds;
        if (_limiteMs > 0 && ms >= _limiteMs)
            _logger.LogWarning("Consulta lenta: {Ms:F0} ms\n{Sql}", ms, command.CommandText);
    }
}
