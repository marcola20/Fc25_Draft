using System.Collections.Generic;
using Fc25Draft.Core.Enums;

namespace Fc25Draft.Web.Models.Navigation;

public record MenuGroup(
    string Title,
    IReadOnlyCollection<MenuItem> Items,
    string? RequiredRole = null,
    bool CollapseByDefault = false,
    AreaAdmin? Area = null);
