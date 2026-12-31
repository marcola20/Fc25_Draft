using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

public interface IPlayerService
{
    Task<(IReadOnlyList<Player> items, int total)> SearchAsync(string? q, short? positionId, int page, int pageSize);
    Task<Player?> GetAsync(int id);
    Task<int> CreateAsync(PlayerCreateDto dto);
    Task UpdateAsync(int id, PlayerUpdateDto dto);
    /// <summary>Cria ou atualiza os atributos do PES do jogador.</summary>
    Task SalvarAtributosAsync(int id, PlayerAtributosDto dto);
    Task DeleteAsync(int id);
    /// <summary>Esconde o jogador do site inteiro, sem apagar o histórico. Só quem está sem clube, academia ou leilão.</summary>
    Task InativarAsync(int id, CancellationToken ct = default);
    Task ReativarAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<PlayerInativoDto>> ListarInativosAsync(CancellationToken ct = default);
    Task<PlayerImportResultDto> ImportCsvAsync(Stream csvStream, CancellationToken ct = default);
}
