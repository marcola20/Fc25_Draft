using System.Globalization;
using System.Text;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Casa nomes vindos do PES 2021 (lidos por OCR) com o cadastro: times pelo nome
/// normalizado + apelidos, jogadores por aproximação dentro de uma lista de candidatos.
/// Na dúvida não casa — melhor "não identificado" do que gol no jogador errado.
/// </summary>
public static class NomesPes
{
    /// <summary>
    /// Jogador que pode estar no jogo. <paramref name="PositionId"/> (posição do cadastro) e
    /// <paramref name="Camisa"/> (número no time) só servem para separar homônimos em <see cref="CasarLista"/>.
    /// </summary>
    public record Candidato(int Id, string Nome, short PositionId = 0, short? Camisa = null);

    /// <summary>Id nulo = não casou; Motivo explica por quê. Empatados: os ids do "ambíguo".</summary>
    public record Casamento(int? Id, string? Motivo, IReadOnlyList<int>? Empatados = null);

    /// <summary>
    /// Um nome lido do jogo e o que ajuda a separar homônimos: a camisa (aba de notas) e a posição em
    /// campo na sigla do PES ("LD", "VOL"; registro individual).
    /// </summary>
    public record Leitura(string? Nome, int? Numero = null, string? Posicao = null);

    // Sigla da posição em campo no PES 2021 (em português) → PositionType do cadastro.
    private static readonly Dictionary<string, short> PosicoesPes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GO"] = 1, ["ZC"] = 2, ["LE"] = 3, ["LD"] = 4, ["VOL"] = 5, ["MLG"] = 6, ["MAT"] = 7,
        ["ME"] = 8, ["PTE"] = 9, ["MD"] = 10, ["PTD"] = 11, ["CA"] = 12, ["SA"] = 13,
    };

    // Nome do time no PES → nome no cadastro, quando diferem (chaves já normalizadas).
    private static readonly Dictionary<string, string> ApelidosTimes = new()
    {
        ["inter"] = "internacional",
        ["ec juventude"] = "juventude",
    };

    // Pontuação mínima para aceitar: sobrenome igual (ex.: "Kun Agüero" x "Sergio Agüero").
    private const int PontuacaoMinima = 60;

    public static bool MesmoTime(string? nomePes, string nomeCadastro) =>
        !string.IsNullOrWhiteSpace(nomePes) && ChaveTime(nomePes) == ChaveTime(nomeCadastro);

    private static string ChaveTime(string nome)
    {
        var chave = Normalizar(nome);
        return ApelidosTimes.GetValueOrDefault(chave, chave);
    }

    /// <summary>Sem acento, minúsculo, sem apóstrofo; outra pontuação vira espaço.</summary>
    private static readonly Dictionary<char, string> LetrasSemDecomposicao = new()
    {
        ['æ'] = "ae", ['ø'] = "o", ['œ'] = "oe", ['ß'] = "ss", ['ł'] = "l", ['đ'] = "d", ['ð'] = "d", ['þ'] = "th", ['ı'] = "i"
    };

    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";

        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is '\'' or '’' or '‘' or '`' or '´') continue; // D’Alessandro = DAlessandro
            // Letras que não se desmontam em base + acento: Kjær = Kjaer, Sørensen = Sorensen.
            if (LetrasSemDecomposicao.TryGetValue(char.ToLowerInvariant(c), out var troca)) { sb.Append(troca); continue; }
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static Casamento Casar(string? nomePes, IEnumerable<Candidato> candidatos)
    {
        var alvo = Normalizar(nomePes);
        if (alvo.Length == 0)
            return new Casamento(null, "nome ilegível no vídeo");

        var pontuados = candidatos
            .DistinctBy(c => c.Id)
            .Select(c => (c, Pontos: Pontuar(alvo, Normalizar(c.Nome))))
            .Where(x => x.Pontos >= PontuacaoMinima)
            .ToList();

        if (pontuados.Count == 0)
            return new Casamento(null, "nenhum jogador parecido no elenco");

        var melhor = pontuados.Max(x => x.Pontos);
        var empatados = pontuados.Where(x => x.Pontos == melhor).Select(x => x.c).ToList();
        if (empatados.Count > 1)
            return new Casamento(null, "ambíguo: " + string.Join(", ", empatados.Select(c => c.Nome).OrderBy(n => n)),
                empatados.Select(c => c.Id).ToList());

        return new Casamento(empatados[0].Id, null);
    }

    /// <summary>
    /// Casa uma lista inteira de um time (as notas ou o registro individual), separando homônimos: o Vitória
    /// tem dois "Paulinho" (o LD camisa 2 e o MLG camisa 8), e pelo nome os dois empatam. Entre os empatados,
    /// na ordem: a camisa igual à do cadastro; a posição em campo igual à do cadastro; e, sobrando uma leitura
    /// e um jogador, um é o outro. O que ainda empatar continua "ambíguo". Um jogador nunca casa com duas
    /// leituras do mesmo grupo.
    /// </summary>
    public static List<Casamento> CasarLista(IReadOnlyList<Leitura> leituras, IReadOnlyCollection<Candidato> candidatos)
    {
        var saida = leituras.Select(l => Casar(l.Nome, candidatos)).ToList();

        var grupos = Enumerable.Range(0, leituras.Count)
            .Where(i => saida[i].Empatados is { Count: > 1 })
            .GroupBy(i => string.Join(",", saida[i].Empatados!.OrderBy(id => id)));
        foreach (var grupo in grupos)
        {
            var ids = saida[grupo.First()].Empatados!;
            var livres = candidatos.Where(c => ids.Contains(c.Id)).DistinctBy(c => c.Id).ToList();
            var pendentes = grupo.ToList();

            void Separar(Func<Leitura, Candidato, bool> confere)
            {
                foreach (var i in pendentes.ToList())
                {
                    var certos = livres.Where(c => confere(leituras[i], c)).ToList();
                    if (certos.Count != 1) continue;
                    saida[i] = new Casamento(certos[0].Id, null);
                    livres.Remove(certos[0]);
                    pendentes.Remove(i);
                }
            }

            Separar((l, c) => l.Numero is int n && c.Camisa == n);
            Separar((l, c) => l.Posicao is string p && PosicoesPes.TryGetValue(p.Trim(), out var pos) && c.PositionId == pos);
            if (pendentes.Count == 1 && livres.Count == 1)
                saida[pendentes[0]] = new Casamento(livres[0].Id, null);
        }
        return saida;
    }

    /// <summary>
    /// 100 = igual; 95 = igual sem espaços ("Van der Sar" x "Vandersar");
    /// 80 = um nome contido no outro ("Kun Agüero" x "Agüero", "Thiago" x "Thiago Alcântara");
    /// 60 = mesmo sobrenome ("Leo Messi" x "Lionel Messi"); 0 = diferente.
    /// </summary>
    private static int Pontuar(string a, string b)
    {
        if (b.Length == 0) return 0;
        if (a == b) return 100;
        if (a.Replace(" ", "") == b.Replace(" ", "")) return 95;

        var ta = a.Split(' ');
        var tb = b.Split(' ');
        var (curto, longo) = ta.Length <= tb.Length ? (ta, tb) : (tb, ta);

        // Contido: toda palavra do nome curto está no longo, e ao menos uma não é só inicial.
        // Palavra inteira do curto não vale pela inicial do longo: senão "Ricardinho" cabe
        // em "R. Cabella" e empata com "Rémy Cabella".
        if (curto.All(p => longo.Any(q => (p.Length == 1 || q.Length > 1) && MesmaPalavra(p, q)))
            && curto.Any(p => p.Length >= 3))
            return 80;

        // Sobrenome: só a última palavra — "Thiago Silva" não pode virar "Thiago Alcântara".
        if (ta[^1].Length >= 4 && MesmaPalavra(ta[^1], tb[^1]))
            return 60;

        // Sobrenome curto (4 letras) com um erro de OCR — "K. Clik" x "K. Glik", "Simon Kjar" x "Simon Kjaer" —
        // só com o primeiro nome (ou a inicial) batendo também, para não juntar sobrenomes curtos parecidos.
        if (ta.Length > 1 && tb.Length > 1 && ta[0][0] == tb[0][0]
            && Math.Min(ta[^1].Length, tb[^1].Length) >= 4 && DistanciaAteUm(ta[^1], tb[^1]))
            return 60;

        return 0;
    }

    /// <summary>Igual; inicial ("J." x "Júlio"); ou um erro de OCR em palavra de 5+ letras.</summary>
    private static bool MesmaPalavra(string a, string b)
    {
        if (a == b) return true;
        if (a.Length == 1 || b.Length == 1) return a[0] == b[0];
        return Math.Min(a.Length, b.Length) >= 5 && DistanciaAteUm(a, b);
    }

    private static bool DistanciaAteUm(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        int i = 0, j = 0, diferencas = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++diferencas > 1) return false;
            if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }
        return diferencas + (a.Length - i) + (b.Length - j) <= 1;
    }
}
