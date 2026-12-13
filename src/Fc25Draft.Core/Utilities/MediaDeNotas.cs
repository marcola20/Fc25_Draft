namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Média de notas dos rankings de "Melhor nota": a partir de <see cref="JogosParaDescartar"/> jogos, a pior nota
/// fica de fora (nota de corte, como no carnaval). Um jogo de 1 minuto sem fazer nada não derruba a média de quem
/// joga bem. Usada na capa, no ranking da competição, no texto do WhatsApp, nos prêmios e nos ídolos.
/// Com menos jogos, média simples (descartar deixaria um jogo só valendo tudo).
/// </summary>
public static class MediaDeNotas
{
    public const int JogosParaDescartar = 3;

    public static bool DescartaPior(int jogos) => jogos >= JogosParaDescartar;

    public static decimal SemAPior(IEnumerable<decimal> notas)
    {
        var lista = notas.ToList();
        if (lista.Count == 0) return 0;
        if (!DescartaPior(lista.Count)) return Math.Round(lista.Average(), 2);
        return Math.Round((lista.Sum() - lista.Min()) / (lista.Count - 1), 2);
    }
}
