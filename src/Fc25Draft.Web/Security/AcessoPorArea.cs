using Fc25Draft.Core.Enums;
using Microsoft.AspNetCore.Authorization;

namespace Fc25Draft.Web.Security;

/// <summary>Uma política por área: entra o administrador de acesso total ou o restrito com aquela área liberada.</summary>
public static class AcessoPorArea
{
    public static void AdicionarPoliticasPorArea(this AuthorizationOptions opcoes)
    {
        foreach (var area in Enum.GetValues<AreaAdmin>())
            opcoes.AddPolicy(Politica(area), p => p.RequireAssertion(c =>
                c.User.IsInRole("Admin")
                || c.User.HasClaim(AdminTokenAuthenticationHandler.ClaimDeArea, area.ToString())));
    }

    /// <summary>
    /// Fecha as rotas para quem não administra a área. Não usar dentro de um grupo com "AdminOnly": as duas
    /// políticas somam e o restrito fica de fora.
    /// </summary>
    public static TBuilder RequireArea<TBuilder>(this TBuilder rotas, AreaAdmin area) where TBuilder : IEndpointConventionBuilder =>
        rotas.RequireAuthorization(Politica(area));

    private static string Politica(AreaAdmin area) => $"Area:{area}";
}
