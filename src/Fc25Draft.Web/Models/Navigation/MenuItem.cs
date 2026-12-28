using Fc25Draft.Core.Enums;

namespace Fc25Draft.Web.Models.Navigation;

public record MenuItem(
    string Title,
    string Href,
    string Icon,
    string? RequiredRole = null,
    bool IsOptional = false,
    bool MatchPrefix = false,
    bool Escondida = false,
    AreaAdmin? Area = null);
