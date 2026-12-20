using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Contas de texto do chat de dúvidas que não precisam de IA: limpar HTML, cortar em trechos,
/// comparar pergunta com pergunta e achar trechos pelas palavras quando o Gemini não está.
/// </summary>
public static partial class ChatTextos
{
    /// <summary>Tamanho alvo de um trecho: cabe uma seção do regulamento sem virar um texto enorme.</summary>
    public const int TamanhoDoTrecho = 1400;

    private static readonly HashSet<string> PalavrasVazias = new(StringComparer.Ordinal)
    {
        "a", "o", "as", "os", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "por", "para", "pra", "pro", "com", "sem", "que", "qual", "quais", "quanto", "quantos", "quanta", "quantas",
        "como", "quando", "onde", "e", "ou", "se", "eu", "meu", "minha", "meus", "minhas", "voce", "vc", "ele", "ela",
        "isso", "esse", "essa", "este", "esta", "ao", "aos", "ja", "mais", "menos", "muito", "tem", "ter", "ser", "sao",
        "foi", "vai", "pode", "posso", "tenho", "sobre", "funciona", "funcionam", "funcionar", "nao", "sim", "mas", "porque", "pq", "the"
    };

    /// <summary>Pergunta sem acento, minúscula, sem pontuação e com espaço simples: "Como funciona o PR?" → "como funciona o pr".</summary>
    public static string NormalizarPergunta(string? texto)
    {
        var limpo = TextoBusca.Normalizar(texto);
        var sb = new StringBuilder(limpo.Length);
        foreach (var c in limpo)
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return EspacosRegex().Replace(sb.ToString(), " ").Trim();
    }

    /// <summary>Palavras que dizem algo (sem "o", "de", "como"...), já normalizadas.</summary>
    public static IReadOnlyList<string> PalavrasChave(string? texto) =>
        NormalizarPergunta(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => (p.Length >= 2 || char.IsDigit(p[0])) && !PalavrasVazias.Contains(p))
            .Select(Radical)
            .Distinct()
            .ToList();

    // Singular e plural contam igual ("academias" = "academia", "jogadores" = "jogador").
    private static string Radical(string palavra)
    {
        if (palavra.Length > 5 && palavra.EndsWith("oes")) return palavra[..^3] + "ao";
        if (palavra.Length > 5 && palavra.EndsWith("res")) return palavra[..^2];
        if (palavra.Length > 4 && palavra.EndsWith('s')) return palavra[..^1];
        return palavra;
    }

    /// <summary>HTML do regulamento em texto corrido, com quebra de linha nos blocos e "## " nos títulos.</summary>
    public static string HtmlParaTexto(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var t = ScriptRegex().Replace(html, " ");
        t = TituloRegex().Replace(t, m => "\n## " + m.Groups[2].Value + "\n");
        t = ItemRegex().Replace(t, "\n- ");
        t = QuebraRegex().Replace(t, "\n");
        t = TagRegex().Replace(t, " ");
        t = WebUtility.HtmlDecode(t);
        var linhas = t.Split('\n')
            .Select(l => EspacosRegex().Replace(l, " ").Trim())
            .Where(l => l.Length > 0 && l != "-");
        return string.Join('\n', linhas);
    }

    /// <summary>
    /// Corta o texto em trechos de até <see cref="TamanhoDoTrecho"/> caracteres, de preferência nos títulos
    /// ("## ") e nos parágrafos. Cada trecho leva o último título de cima, para não perder o assunto.
    /// </summary>
    public static IReadOnlyList<string> Partir(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return Array.Empty<string>();

        var trechos = new List<string>();
        var atual = new StringBuilder();
        string? titulo = null;

        void Fechar()
        {
            var t = atual.ToString().Trim();
            if (t.Length > 0 && t != titulo) trechos.Add(t);
            atual.Clear();
        }

        foreach (var linhaBruta in texto.Replace("\r", "").Split('\n'))
        {
            var linha = linhaBruta.TrimEnd();
            if (linha.Length == 0) { if (atual.Length > 0) atual.Append('\n'); continue; }

            if (linha.StartsWith("## ") || linha.StartsWith("# "))
            {
                Fechar();
                titulo = linha.TrimStart('#', ' ');
                atual.Append(titulo).Append('\n');
                continue;
            }

            // Linha grande demais sozinha: corta nas frases.
            foreach (var pedaco in PartirLinha(linha))
            {
                if (atual.Length + pedaco.Length + 1 > TamanhoDoTrecho && atual.Length > 0)
                {
                    Fechar();
                    if (titulo is not null) atual.Append(titulo).Append(" (cont.)\n");
                }
                atual.Append(pedaco).Append('\n');
            }
        }
        Fechar();
        return trechos;
    }

    private static IEnumerable<string> PartirLinha(string linha)
    {
        if (linha.Length <= TamanhoDoTrecho) { yield return linha; yield break; }
        var sb = new StringBuilder();
        foreach (var frase in FraseRegex().Split(linha))
        {
            if (sb.Length + frase.Length > TamanhoDoTrecho && sb.Length > 0)
            {
                yield return sb.ToString().Trim();
                sb.Clear();
            }
            sb.Append(frase).Append(' ');
        }
        if (sb.Length > 0) yield return sb.ToString().Trim();
    }

    public static string Hash(string texto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto))).ToLowerInvariant();

    /// <summary>Quão parecidos são dois vetores de sentido (1 = iguais).</summary>
    public static double Cosseno(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        double ab = 0, aa = 0, bb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            ab += a[i] * b[i];
            aa += a[i] * a[i];
            bb += b[i] * b[i];
        }
        return aa == 0 || bb == 0 ? 0 : ab / (Math.Sqrt(aa) * Math.Sqrt(bb));
    }

    /// <summary>
    /// Nota de um trecho pelas palavras da pergunta (sem IA): cada palavra achada vale mais quanto mais rara
    /// ela é entre os trechos. Serve quando o Gemini não está e para reforçar a busca por sentido.
    /// </summary>
    public static IReadOnlyList<(T Item, double Nota)> PorPalavras<T>(
        string pergunta, IReadOnlyList<T> itens, Func<T, string> texto, int quantos)
    {
        var chaves = PalavrasChave(pergunta);
        if (chaves.Count == 0 || itens.Count == 0) return Array.Empty<(T, double)>();

        var normalizados = itens.Select(i => " " + NormalizarPergunta(texto(i)) + " ").ToList();
        var notas = new double[itens.Count];
        foreach (var chave in chaves)
        {
            var procurada = " " + chave;
            var comEla = 0;
            var achou = new bool[itens.Count];
            for (var i = 0; i < normalizados.Count; i++)
                if (normalizados[i].Contains(procurada, StringComparison.Ordinal)) { achou[i] = true; comEla++; }
            if (comEla == 0) continue;

            var peso = Math.Log(1 + (double)itens.Count / comEla);
            for (var i = 0; i < notas.Length; i++)
                if (achou[i]) notas[i] += peso;
        }

        return notas.Select((n, i) => (itens[i], n))
            .Where(x => x.n > 0)
            .OrderByDescending(x => x.n)
            .Take(quantos)
            .ToList();
    }

    [GeneratedRegex(@"\s+")] private static partial Regex EspacosRegex();
    [GeneratedRegex(@"<(script|style)[\s\S]*?</\1>", RegexOptions.IgnoreCase)] private static partial Regex ScriptRegex();
    [GeneratedRegex(@"<h([1-6])[^>]*>([\s\S]*?)</h\1>", RegexOptions.IgnoreCase)] private static partial Regex TituloRegex();
    [GeneratedRegex(@"<li[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ItemRegex();
    [GeneratedRegex(@"<(br|/p|/div|/li|/tr|/ul|/ol|/table|/section|/h[1-6])[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex QuebraRegex();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex TagRegex();
    [GeneratedRegex(@"(?<=[.!?;:])\s+")] private static partial Regex FraseRegex();
}
