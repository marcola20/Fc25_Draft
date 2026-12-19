namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Metas fixas da compra facilitada (19/12/2026), conferidas na virada da temporada das metas:
/// titular em pelo menos 50% dos jogos do clube E (média de nota ≥ 6,5 OU treino da semana em 75% das semanas,
/// este só para quem podia treinar na compra). A média é a "sem a pior" dos rankings.
/// </summary>
public static class MetasCompraFacilitada
{
    public const decimal TitularMinimo = 0.50m;
    public const decimal NotaMinima = 6.5m;
    public const decimal TreinoMinimo = 0.75m;

    public sealed record Resultado(bool Cumpriu, bool Titular, bool Nota, bool Treino, string Texto);

    public static Resultado Avaliar(int jogosDoClube, int titular, IReadOnlyCollection<decimal> notas, bool podeTreinar,
        int semanasTreinadas, int semanasDaTemporada)
    {
        var okTitular = jogosDoClube > 0 && titular >= Math.Ceiling(jogosDoClube * TitularMinimo);
        var media = notas.Count == 0 ? 0m : MediaDeNotas.SemAPior(notas);
        var okNota = notas.Count > 0 && media >= NotaMinima;
        var okTreino = podeTreinar && semanasDaTemporada > 0 && semanasTreinadas >= Math.Ceiling(semanasDaTemporada * TreinoMinimo);

        var partes = new List<string>
        {
            $"titular em {titular} de {jogosDoClube} jogos (precisava de {Math.Ceiling(jogosDoClube * TitularMinimo)}) {(okTitular ? "✔" : "✘")}",
            notas.Count == 0 ? "sem nota ✘" : $"média {media:0.00} (precisava de {NotaMinima:0.0}) {(okNota ? "✔" : "✘")}"
        };
        if (podeTreinar)
            partes.Add($"treinou {semanasTreinadas} de {semanasDaTemporada} semanas (precisava de {Math.Ceiling(semanasDaTemporada * TreinoMinimo)}) {(okTreino ? "✔" : "✘")}");

        var cumpriu = okTitular && (okNota || okTreino);
        return new Resultado(cumpriu, okTitular, okNota, okTreino, string.Join("; ", partes));
    }
}
