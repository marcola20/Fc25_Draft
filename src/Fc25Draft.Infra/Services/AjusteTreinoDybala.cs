using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Correção feita uma vez só (pedido de 28/12/2026): o treino do Dybala, no foco físico, subiu 11 vezes a Aceleração
/// porque a regra antiga repetia sempre o mesmo atributo. 5 desses pontos passam para o Contato Físico, no site, no
/// histórico do treino e (pela evolução pendente) no jogo. É em código, e não em migração, por causa da fórmula do
/// overall. Depois de rodar na produção, pode ser apagada.
/// </summary>
public static class AjusteTreinoDybala
{
    private const int PlayerId = 1827;
    private const int Pontos = 5;
    private const string De = "Aceleração", Para = "Contato Físico";
    public const string Motivo = "Ajuste do treino (Aceleração → Contato Físico)";

    /// <summary>Devolve true se ajustou agora; false se já tinha sido feito ou não se aplica a este banco.</summary>
    public static async Task<bool> AplicarAsync(DraftDbContext db, CancellationToken ct = default)
    {
        if (await db.EvolucoesPes.AnyAsync(e => e.PlayerId == PlayerId && e.Motivo == Motivo, ct)) return false;
        var jogador = await db.Players.Include(p => p.Atributos).FirstOrDefaultAsync(p => p.PlayerId == PlayerId, ct);
        if (jogador?.Atributos is null || !jogador.Name.Contains("Dybala")) return false;

        // Do treino mais novo para o mais velho.
        var treinos = await db.TreinosSemanais
            .Where(t => t.PlayerId == PlayerId && (t.Atributo == De || t.AtributoDoPadrinho == De || t.AtributoDoJogo == De))
            .OrderByDescending(t => t.Semana)
            .ToListAsync(ct);
        var faltam = Pontos;
        foreach (var t in treinos)
        {
            if (faltam > 0 && t.AtributoDoJogo == De) { t.AtributoDoJogo = Para; faltam--; }
            if (faltam > 0 && t.AtributoDoPadrinho == De) { t.AtributoDoPadrinho = Para; faltam--; }
            if (faltam > 0 && t.Atributo == De) { t.Atributo = Para; faltam--; }
        }
        if (faltam > 0)
        {
            // Banco sem esses treinos (cópia antiga): não mexe em nada.
            db.ChangeTracker.Clear();
            return false;
        }

        var dto = AtributosPes.ParaDto(jogador.Atributos);
        var antes = OverallPes.Valores(dto);
        dto.Aceleracao -= Pontos;
        dto.ContatoFisico += Pontos;
        AtributosPes.Aplicar(dto, jogador.Atributos);

        var overallAntes = jogador.Overall;
        OverallPes.Recalcular(jogador);
        db.EvolucoesPes.Add(new EvolucaoPes
        {
            PlayerId = PlayerId,
            Motivo = Motivo,
            CriadaEmUtc = DateTime.UtcNow,
            OverallAntes = overallAntes,
            OverallDepois = jogador.Overall,
            Mudancas = EvolucaoPes.EscreverMudancas(antes, OverallPes.Valores(dto)),
        });
        await db.SaveChangesAsync(ct);
        return true;
    }
}
