namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Aviso em memória de que algo mudou nas academias (lance, parceria, encerramento…): as telas de /academias abertas
/// recarregam os leilões no próximo segundo. Um processo só, como o sorteio ao vivo.
/// </summary>
public static class AcademiaLeiloesAoVivo
{
    public static event Action? Mudou;

    /// <summary>Dispara fora da chamada atual, para a tela que deu o lance não recarregar no meio da própria operação.</summary>
    public static void Avisar()
    {
        if (Mudou is null) return;
        ThreadPool.QueueUserWorkItem(_ => { try { Mudou?.Invoke(); } catch { /* tela fechada */ } });
    }
}
