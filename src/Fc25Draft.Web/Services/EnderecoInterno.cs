using Fc25Draft.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.SignalR.Client;

namespace Fc25Draft.Web.Services;

/// <summary>
/// Endereço do próprio site visto de dentro do contêiner (ex.: http://127.0.0.1:10000/), para as telas
/// chamarem a API e os hubs sem sair para a internet.
/// </summary>
/// <remarks>
/// No Blazor Server quem chama a API e os hubs é o próprio servidor. Pelo endereço público
/// (<see cref="NavigationManager.BaseUri"/>) cada chamada saía do contêiner, passava pelo proxy do Render e
/// voltava, e a resposta ainda contava como tráfego de saída. Se o servidor não informar o endereço em que
/// escuta, vale o público, como antes.
/// </remarks>
public sealed class EnderecoInterno
{
    private readonly IServer _server;
    private Uri? _base;

    public EnderecoInterno(IServer server) => _server = server;

    /// <summary>Raiz do site para chamadas internas: a local quando conhecida, senão a pública.</summary>
    public Uri Raiz(NavigationManager nav) => (_base ??= Descobrir()) ?? new Uri(nav.BaseUri);

    /// <summary>Endereço absoluto de um caminho do site (ex.: "api/auth/me" ou "/hubs/draft").</summary>
    public Uri Para(NavigationManager nav, string caminho) => new(Raiz(nav), caminho.TrimStart('/'));

    /// <summary>Conexão com um hub do próprio site, marcada como chamada interna.</summary>
    public HubConnection Hub(NavigationManager nav, string caminho) =>
        new HubConnectionBuilder()
            .WithUrl(Para(nav, caminho), o => o.Headers[ChamadaInterna.Cabecalho] = ChamadaInterna.Segredo)
            .WithAutomaticReconnect()
            .Build();

    private Uri? Descobrir()
    {
        var enderecos = _server.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (enderecos is null || enderecos.Count == 0)
            return null;

        // Com https no ar (só em desenvolvimento), o UseHttpsRedirection mandaria o http para lá.
        var escolhido = enderecos.FirstOrDefault(e => e.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        ?? enderecos.First();
        escolhido = escolhido.Replace("://+", "://0.0.0.0").Replace("://*", "://0.0.0.0");
        if (!Uri.TryCreate(escolhido, UriKind.Absolute, out var uri))
            return null;

        // Escutando em todas as interfaces: chama pela local. Com https, "localhost" bate com o certificado.
        var host = uri.Host is "0.0.0.0" or "[::]" or "::"
            ? (uri.Scheme == Uri.UriSchemeHttps ? "localhost" : "127.0.0.1")
            : uri.Host;
        return new UriBuilder(uri.Scheme, host, uri.Port, "/").Uri;
    }
}
