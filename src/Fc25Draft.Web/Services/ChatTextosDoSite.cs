using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Web.Pages;
using Microsoft.AspNetCore.Components.Web;

namespace Fc25Draft.Web.Services;

/// <summary>
/// Textos do chat de dúvidas que não estão no banco: o Manual do Técnico é uma página fixa do site.
/// A página é desenhada em HTML aqui mesmo (sem navegador) e vira texto; muda a página num deploy,
/// muda o texto, e a base do chat refaz os trechos dela.
/// </summary>
public sealed class ChatTextosDoSite : IChatTextosDoSite
{
    // O Manual muda pouco e só com deploy: o texto dele não deve ganhar dos anúncios novos.
    private static readonly DateTime DataDoManual = new(2026, 1, 1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILoggerFactory _logs;
    private string? _manual;

    public ChatTextosDoSite(IServiceScopeFactory scopes, ILoggerFactory logs)
    {
        _scopes = scopes;
        _logs = logs;
    }

    public async Task<IReadOnlyList<ChatTextoDoSite>> ListarAsync(CancellationToken ct)
    {
        _manual ??= await DesenharManualAsync();
        return string.IsNullOrWhiteSpace(_manual)
            ? Array.Empty<ChatTextoDoSite>()
            : [new ChatTextoDoSite("manual", "Manual do Técnico", "/manual", DataDoManual, _manual)];
    }

    private async Task<string> DesenharManualAsync()
    {
        await using var escopo = _scopes.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(escopo.ServiceProvider, _logs);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Manual>()).ToHtmlString());
        return ChatTextos.HtmlParaTexto(html);
    }
}
