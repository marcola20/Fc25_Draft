using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <inheritdoc />
public class MedicoesNavegadorService : IMedicoesNavegadorService
{
    /// <summary>Medições mais velhas que isto são apagadas (a tela mostra no máximo 30 dias).</summary>
    private static readonly TimeSpan Guardar = TimeSpan.FromDays(60);

    private static long _ultimaLimpezaTicks;

    private readonly DraftDbContext _db;

    public MedicoesNavegadorService(DraftDbContext db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task RegistrarAsync(IReadOnlyCollection<MedicaoRecebida> medicoes, CancellationToken ct)
    {
        if (medicoes.Count == 0) return;

        var agora = DateTime.UtcNow;
        foreach (var m in medicoes)
        {
            _db.MedicoesNavegador.Add(new MedicaoNavegador
            {
                Quando = agora,
                Pagina = m.Pagina,
                Metrica = m.Metrica,
                Valor = m.Valor,
                Aparelho = m.Aparelho,
                Rede = m.Rede
            });
        }
        await _db.SaveChangesAsync(ct);

        // Uma vez por dia (por instância) apaga as velhas; a tabela não cresce para sempre.
        var ultima = Interlocked.Read(ref _ultimaLimpezaTicks);
        if (agora.Ticks - ultima > TimeSpan.TicksPerDay &&
            Interlocked.CompareExchange(ref _ultimaLimpezaTicks, agora.Ticks, ultima) == ultima)
        {
            var limite = agora - Guardar;
            await _db.MedicoesNavegador.Where(x => x.Quando < limite).ExecuteDeleteAsync(ct);
        }
    }

    public async Task<IReadOnlyList<ResumoMedicao>> ResumoAsync(DateTime desde, CancellationToken ct) =>
        await _db.Database.SqlQuery<ResumoMedicao>($"""
            SELECT COALESCE("Pagina", '*') AS "Pagina", "Metrica", "Aparelho",
                   COUNT(*)::int AS "Quantas",
                   percentile_cont(0.75) WITHIN GROUP (ORDER BY "Valor") AS "P75",
                   percentile_cont(0.95) WITHIN GROUP (ORDER BY "Valor") AS "P95"
            FROM "MedicoesNavegador"
            WHERE "Quando" >= {desde}
            GROUP BY GROUPING SETS (("Pagina", "Metrica", "Aparelho"), ("Metrica", "Aparelho"))
            """).ToListAsync(ct);
}
