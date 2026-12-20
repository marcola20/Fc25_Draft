using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Metas da compra facilitada (regra do Marcola, 20/12/2026), contadas na temporada seguinte à compra e conferidas na virada dela.
/// A exigência vem da faixa do potencial (gravada na compra): Baixo até 84, Médio 85–89, Alto 90+.
/// Jogo = titular ou entrou, em Série A/B, Copa e Supercopa (Liga de Base fora). Média de nota = a "sem a pior" dos rankings.
/// <list type="bullet">
/// <item>Baixo: 3 jogos.</item>
/// <item>Médio: 5 jogos + média 6,0.</item>
/// <item>Alto: 8 jogos + média 6,5 + meta da posição: atacante/ponta 5 G+A, meia 3 G+A, volante nenhuma,
/// zagueiro/lateral e goleiro 3 jogos sem sofrer gol (jogou e o time não levou gol).</item>
/// </list>
/// Clube na Série B: jogos, G+A e jogos sem sofrer gol na proporção das rodadas (14 de 18), arredondando para cima.
/// O treino da semana não entra.
/// </summary>
public static class MetasCompraFacilitada
{
    public const int PotencialMedio = 85;
    public const int PotencialAlto = 90;
    public const int RodadasSerieA = 18;
    public const int RodadasSerieB = 14;

    public enum MetaDaPosicao { Nenhuma, GolsEAssistencias, SemSofrerGol }

    /// <summary>O que o atleta precisa fazer na temporada.</summary>
    public sealed record Metas(FaixaPotencial Faixa, int Jogos, decimal? Nota, MetaDaPosicao Tipo, int Quantidade);

    /// <summary>O que ele fez na temporada.</summary>
    public sealed record Feito(int Jogos, IReadOnlyCollection<decimal> Notas, int GolsEAssistencias, int SemSofrerGol);

    public sealed record Resultado(bool Cumpriu, string Texto);

    public static FaixaPotencial Faixa(int potencial) =>
        potencial >= PotencialAlto ? FaixaPotencial.Alta : potencial >= PotencialMedio ? FaixaPotencial.Media : FaixaPotencial.Baixa;

    public static string NomeDaFaixa(FaixaPotencial f) => f switch
    {
        FaixaPotencial.Alta => "potencial alto",
        FaixaPotencial.Media => "potencial médio",
        _ => "potencial baixo"
    };

    /// <summary>Meta da posição no potencial alto: G+A para meias e atacantes (volante não tem), jogos sem sofrer gol para defesa e goleiro.</summary>
    public static (MetaDaPosicao Tipo, int Quantidade) DaPosicao(int? positionId)
    {
        if (positionId is not int p) return (MetaDaPosicao.Nenhuma, 0);
        if (p == (int)PositionType.Volante) return (MetaDaPosicao.Nenhuma, 0);
        return SelecaoDaRodada.SetorDa(p) switch
        {
            SelecaoDaRodada.Setor.Ataque => (MetaDaPosicao.GolsEAssistencias, 5),
            SelecaoDaRodada.Setor.Meio => (MetaDaPosicao.GolsEAssistencias, 3),
            SelecaoDaRodada.Setor.Defesa => (MetaDaPosicao.SemSofrerGol, 3),
            SelecaoDaRodada.Setor.Goleiro => (MetaDaPosicao.SemSofrerGol, 3),
            _ => (MetaDaPosicao.Nenhuma, 0)
        };
    }

    /// <summary>Na Série B: proporcional às rodadas (14 de 18), arredondando para cima.</summary>
    public static int NaSerieB(int quantidade) => (quantidade * RodadasSerieB + RodadasSerieA - 1) / RodadasSerieA;

    public static Metas Para(FaixaPotencial faixa, int? positionId, bool serieB)
    {
        int Ajuste(int n) => serieB ? NaSerieB(n) : n;
        var (tipo, qtd) = DaPosicao(positionId);
        return faixa switch
        {
            FaixaPotencial.Alta => new Metas(faixa, Ajuste(8), 6.5m, tipo, Ajuste(qtd)),
            FaixaPotencial.Media => new Metas(faixa, Ajuste(5), 6.0m, MetaDaPosicao.Nenhuma, 0),
            _ => new Metas(faixa, Ajuste(3), null, MetaDaPosicao.Nenhuma, 0)
        };
    }

    /// <summary>"8 jogos, média 6,5 e 5 G+A".</summary>
    public static string Descrever(Metas m)
    {
        var partes = new List<string> { $"{m.Jogos} jogo{(m.Jogos == 1 ? "" : "s")}" };
        if (m.Nota is decimal n) partes.Add($"média {n:0.0}");
        if (m.Tipo == MetaDaPosicao.GolsEAssistencias) partes.Add($"{m.Quantidade} G+A");
        if (m.Tipo == MetaDaPosicao.SemSofrerGol) partes.Add($"{m.Quantidade} jogo{(m.Quantidade == 1 ? "" : "s")} sem sofrer gol");
        return partes.Count == 1 ? partes[0] : string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1];
    }

    /// <summary>"Potencial alto: na Série A 8 jogos, média 6,5 e 5 G+A; na Série B 7 jogos, média 6,5 e 4 G+A".</summary>
    public static string DescreverAsDuas(FaixaPotencial faixa, int? positionId)
    {
        var a = Descrever(Para(faixa, positionId, false));
        var b = Descrever(Para(faixa, positionId, true));
        var nome = NomeDaFaixa(faixa);
        return a == b
            ? $"{char.ToUpperInvariant(nome[0])}{nome[1..]}: {a}"
            : $"{char.ToUpperInvariant(nome[0])}{nome[1..]}: na Série A {a}; na Série B {b}";
    }

    public static Resultado Avaliar(Metas m, Feito f)
    {
        var partes = new List<string>();
        var okJogos = f.Jogos >= m.Jogos;
        partes.Add($"{f.Jogos} de {m.Jogos} jogos {(okJogos ? "✔" : "✘")}");

        var okNota = true;
        if (m.Nota is decimal minima)
        {
            var media = f.Notas.Count == 0 ? 0m : MediaDeNotas.SemAPior(f.Notas);
            okNota = f.Notas.Count > 0 && media >= minima;
            partes.Add(f.Notas.Count == 0 ? $"sem nota (precisava de média {minima:0.0}) ✘" : $"média {media:0.00} (precisava de {minima:0.0}) {(okNota ? "✔" : "✘")}");
        }

        var okPosicao = true;
        if (m.Tipo == MetaDaPosicao.GolsEAssistencias)
        {
            okPosicao = f.GolsEAssistencias >= m.Quantidade;
            partes.Add($"{f.GolsEAssistencias} de {m.Quantidade} G+A {(okPosicao ? "✔" : "✘")}");
        }
        else if (m.Tipo == MetaDaPosicao.SemSofrerGol)
        {
            okPosicao = f.SemSofrerGol >= m.Quantidade;
            partes.Add($"{f.SemSofrerGol} de {m.Quantidade} jogos sem sofrer gol {(okPosicao ? "✔" : "✘")}");
        }

        return new Resultado(okJogos && okNota && okPosicao, $"{NomeDaFaixa(m.Faixa)}: " + string.Join("; ", partes));
    }
}
