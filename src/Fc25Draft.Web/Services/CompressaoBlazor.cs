using System.Net.WebSockets;
using Microsoft.AspNetCore.Http.Features;

namespace Fc25Draft.Web.Services;

/// <summary>
/// Liga a compressão (permessage-deflate) no WebSocket do Blazor (/_blazor). Cada tela chega por ali como
/// "lotes de desenho" sem compressão: a Central eram ~135 KB, um só de 68 KB, que no 4G ruim levam quase 1 s
/// só para baixar. Comprimidos ficam bem menores (muito texto repetido: classes, nomes, números).
/// </summary>
/// <remarks>
/// O .NET 9 faz isso sozinho (com o mesmo <c>frame-ancestors 'self'</c> abaixo); o .NET 8 não tem a opção no
/// MapBlazorHub. O hub cria o WebSocket por <see cref="IHttpWebSocketFeature"/>; aqui ele ganha um embrulho que
/// pede compressão no aceite. O <c>UseWebSockets</c> de dentro do hub vê que já existe e não troca.
///
/// Compressão em conexão cifrada abre brecha do tipo CRIME/BREACH quando um site de fora consegue mandar texto
/// seu para dentro da mesma conexão e medir o tamanho do que passa. A proteção recomendada (a mesma do .NET 9)
/// é não deixar outro site abrir o CBFV num iframe: <c>Content-Security-Policy: frame-ancestors 'self'</c>.
/// </remarks>
public static class CompressaoBlazor
{
    public static IApplicationBuilder UseCompressaoNoWebSocketDoBlazor(this IApplicationBuilder app)
    {
        app.Use((ctx, next) =>
        {
            // Nenhum outro site abre o CBFV num iframe (o telão continua podendo embutir o YouTube).
            ctx.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'self'";
            return next(ctx);
        });

        // Só no /_blazor: os hubs do mercado e do draft seguem como estavam.
        app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/_blazor"), blazor =>
        {
            blazor.UseWebSockets();
            blazor.Use((ctx, next) =>
            {
                if (ctx.Features.Get<IHttpWebSocketFeature>() is { IsWebSocketRequest: true } original)
                    ctx.Features.Set<IHttpWebSocketFeature>(new ComCompressao(original));
                return next(ctx);
            });
        });
        return app;
    }

    private sealed class ComCompressao(IHttpWebSocketFeature original) : IHttpWebSocketFeature
    {
        public bool IsWebSocketRequest => original.IsWebSocketRequest;

        // Uma cópia: o SignalR reaproveita o mesmo objeto para os outros hubs, e mexer nele ligava a compressão
        // também no mercado e no draft a partir da primeira conexão do Blazor.
        public Task<WebSocket> AcceptAsync(WebSocketAcceptContext context) =>
            original.AcceptAsync(new WebSocketAcceptContext
            {
                SubProtocol = context.SubProtocol,
                KeepAliveInterval = context.KeepAliveInterval,
                DisableServerContextTakeover = context.DisableServerContextTakeover,
                ServerMaxWindowBits = context.ServerMaxWindowBits,
                DangerousEnableCompression = true
            });
    }
}
