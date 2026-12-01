using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Competição encerrada com campeão entra sozinha no Hall da Fama. Roda antes de cada SaveChanges, então
/// vale para qualquer jeito de encerrar (liga com líder isolado, jogo decisivo, mini liga, final da Copa,
/// Supercopa). A entrada fica ligada à competição: se o campeão mudar (resultado corrigido) ela é
/// atualizada, e se a competição for reaberta ela sai. Descrição, ano e temporada editados à mão ficam.
/// O vice (com o técnico dele) entra junto, para a conta de finais por treinador.
/// </summary>
internal static class HallDaFamaAutomatico
{
    /// <summary>A CBFV de 2008 foi a 3ª temporada (as duas primeiras foram antes do sistema).</summary>
    public const int AnoAntesDaPrimeiraTemporada = 2005;

    public static string Descricao(TipoCompetition tipo) => tipo switch
    {
        TipoCompetition.Copa => "Copa do Brasil",
        TipoCompetition.Supercopa => "Supercopa do Brasil",
        _ => "Brasileirão"
    };

    public static async Task AtualizarAsync(DraftDbContext db, CancellationToken ct)
    {
        var mudaram = db.ChangeTracker.Entries<Liga>()
            .Where(e => e.State == EntityState.Added
                || (e.State == EntityState.Modified
                    && (e.Property(l => l.Status).IsModified || e.Property(l => l.CampeaoTimeId).IsModified)))
            .Select(e => e.Entity)
            .ToList();
        if (mudaram.Count == 0) return;

        var agora = DateTime.UtcNow;
        foreach (var liga in mudaram)
        {
            var entrada = db.HallOfFame.Local.FirstOrDefault(h => h.LigaId == liga.LigaId)
                ?? await db.HallOfFame.FirstOrDefaultAsync(h => h.LigaId == liga.LigaId, ct);

            // A liga de base (só vitrine do draft) nunca entra no Hall da Fama.
            if (liga.Divisao == Divisao.Base || liga.Status != LigaStatus.Encerrada || liga.CampeaoTimeId is not Guid campeaoId)
            {
                if (entrada is not null) db.HallOfFame.Remove(entrada);
                continue;
            }

            var time = await db.Teams.FindAsync([campeaoId], ct);
            if (time is null) continue;

            // Quem dirigia o campeão quando o título saiu.
            var tecnico = await db.TreinadorPassagens.AsNoTracking()
                .Where(p => p.TimeId == campeaoId && p.Papel == PapelTreinador.Treinador && p.Ate == null)
                .OrderByDescending(p => p.Desde)
                .Select(p => new { p.TreinadorId, p.Treinador.Nome })
                .FirstOrDefaultAsync(ct);

            var campeaoMudou = entrada is not null && entrada.TimeCampeao != time.TeamName;

            if (entrada is null)
            {
                entrada = new HallOfFameEntry
                {
                    HallOfFameId = Guid.NewGuid(),
                    LigaId = liga.LigaId,
                    Descricao = Descricao(liga.Tipo),
                    Tipo = liga.Tipo,
                    Divisao = liga.Tipo == TipoCompetition.Liga ? liga.Divisao : null,
                    TimeCampeao = time.TeamName,
                    Tecnico = tecnico?.Nome,
                    TreinadorId = tecnico?.TreinadorId,
                    Ano = agora.AddHours(-3).Year, // ano do título no horário de Brasília
                    Temporada = liga.Temporada is int ano ? (ano - AnoAntesDaPrimeiraTemporada).ToString() : null,
                    CriadoEm = agora,
                    AtualizadoEm = agora
                };
                db.HallOfFame.Add(entrada);
            }
            else if (campeaoMudou)
            {
                entrada.TimeCampeao = time.TeamName;
                entrada.Tecnico = tecnico?.Nome;
                entrada.TreinadorId = tecnico?.TreinadorId;
                entrada.AtualizadoEm = agora;
            }

            // O vice só é refeito quando ainda não tem ou quando o campeão mudou; o resto fica como o admin deixou.
            if (entrada.TimeVice is null || campeaoMudou)
            {
                var vice = await ViceDaCompeticao.CalcularAsync(db, liga.LigaId, campeaoId, ct);
                if (vice is not null)
                {
                    entrada.TimeVice = vice.Time;
                    entrada.TecnicoVice = vice.Tecnico;
                    entrada.TreinadorViceId = vice.TreinadorId;
                }
            }
        }
    }
}
