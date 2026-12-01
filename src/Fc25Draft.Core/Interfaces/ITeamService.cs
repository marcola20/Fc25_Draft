using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

public interface ITeamService
{
    /// <param name="incluirBase">Inclui os times da liga de base (por padrão ficam fora).</param>
    Task<(IReadOnlyList<Team> items, int total)> SearchAsync(string? q, int page, int pageSize, bool incluirBase = false);
    Task<Team?> GetAsync(Guid id);
    Task<Guid> CreateAsync(TeamCreateDto dto);
    Task UpdateAsync(Guid id, TeamUpdateDto dto);
    Task DeleteAsync(Guid id);
}
