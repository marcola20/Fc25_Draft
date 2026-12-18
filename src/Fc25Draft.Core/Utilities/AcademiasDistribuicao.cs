using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Regras da distribuição dos atletas pelas academias: nota do ranking, níveis pelas cotas e o sorteio equilibrado.
/// Tudo puro (sem banco), para testar e para o serviço só juntar os dados.
/// </summary>
public static class AcademiasDistribuicao
{
    public static readonly NivelAtleta[] Niveis = [NivelAtleta.Diamante, NivelAtleta.Ouro, NivelAtleta.Prata, NivelAtleta.Bronze];

    public static string Nome(NivelAtleta n) => n switch
    {
        NivelAtleta.Diamante => "Diamante",
        NivelAtleta.Ouro => "Ouro",
        NivelAtleta.Prata => "Prata",
        _ => "Bronze"
    };

    /// <summary>
    /// Cotas de partida (por academia de cada categoria): a pirâmide combinada com o João em 17/12, editável na tela.
    /// Elite 2/3/5/8 = 18, Nacional 0/2/5/9 = 16, Regional 0/1/4/9 = 14 — fecha nas vagas de cada categoria.
    /// </summary>
    public static readonly IReadOnlyList<(CategoriaAcademia Categoria, NivelAtleta Nivel, int Quantidade)> CotasPadrao =
    [
        (CategoriaAcademia.Elite, NivelAtleta.Diamante, 2), (CategoriaAcademia.Elite, NivelAtleta.Ouro, 3),
        (CategoriaAcademia.Elite, NivelAtleta.Prata, 5), (CategoriaAcademia.Elite, NivelAtleta.Bronze, 8),
        (CategoriaAcademia.Nacional, NivelAtleta.Diamante, 0), (CategoriaAcademia.Nacional, NivelAtleta.Ouro, 2),
        (CategoriaAcademia.Nacional, NivelAtleta.Prata, 5), (CategoriaAcademia.Nacional, NivelAtleta.Bronze, 9),
        (CategoriaAcademia.Regional, NivelAtleta.Diamante, 0), (CategoriaAcademia.Regional, NivelAtleta.Ouro, 1),
        (CategoriaAcademia.Regional, NivelAtleta.Prata, 4), (CategoriaAcademia.Regional, NivelAtleta.Bronze, 9),
    ];

    /// <summary>
    /// Parte do desempenho na nota: (média − referência) × peso, limitada a ±limite. Com menos de
    /// <paramref name="jogosMinimos"/> jogos (ou sem nota) não conta: fica só o potencial.
    /// </summary>
    public static decimal Desempenho(int jogos, decimal? media, decimal referencia, decimal peso, decimal limite, int jogosMinimos)
    {
        if (media is not decimal m || jogos < Math.Max(1, jogosMinimos)) return 0m;
        var limiteAbs = Math.Abs(limite);
        return Math.Clamp(Math.Round((m - referencia) * peso, 2, MidpointRounding.AwayFromZero), -limiteAbs, limiteAbs);
    }

    public sealed record Ranqueavel(int PlayerId, decimal Nota, int Overall, int Idade, string Nome, NivelAtleta? NivelFixo);

    /// <summary>Ordem do ranking: nota, depois o mais novo, depois o overall, depois o nome.</summary>
    public static List<Ranqueavel> Ordenar(IEnumerable<Ranqueavel> atletas) =>
        atletas.OrderByDescending(a => a.Nota).ThenBy(a => a.Idade).ThenByDescending(a => a.Overall).ThenBy(a => a.Nome, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Nível de cada um. Quem tem nível fixo fica nele (e ocupa a vaga do nível); os outros enchem os níveis em ordem
    /// de ranking, do diamante para baixo, até o tamanho de cada um. O bronze leva todo o resto, mesmo passando da cota
    /// (o sorteio deixa os últimos sem academia).
    /// </summary>
    public static Dictionary<int, NivelAtleta> DarNiveis(IReadOnlyList<Ranqueavel> ordenados, IReadOnlyDictionary<NivelAtleta, int> tamanhos)
    {
        var r = new Dictionary<int, NivelAtleta>();
        var livres = Niveis.ToDictionary(n => n, n => Math.Max(0, tamanhos.GetValueOrDefault(n)));
        foreach (var a in ordenados.Where(a => a.NivelFixo is not null))
        {
            r[a.PlayerId] = a.NivelFixo!.Value;
            livres[a.NivelFixo.Value] = Math.Max(0, livres[a.NivelFixo.Value] - 1);
        }

        var nivel = 0;
        foreach (var a in ordenados.Where(a => a.NivelFixo is null))
        {
            while (nivel < Niveis.Length - 1 && livres[Niveis[nivel]] == 0) nivel++;
            var n = Niveis[nivel];
            r[a.PlayerId] = n;
            if (livres[n] > 0) livres[n]--;
        }
        return r;
    }

    /// <param name="JaTem">Atletas que já estão nela (mantidos), por setor: contam para o elenco ficar jogável.</param>
    public sealed record AcademiaNoSorteio(Guid AcademiaId, CategoriaAcademia Categoria, int VagasLivres,
        IReadOnlyDictionary<SelecaoDaRodada.Setor, int>? JaTem = null);

    /// <summary>
    /// Elenco mínimo para o time da academia jogar a Liga de Base com banco: 2 goleiros, 5 defensores, 5 meias, 3 atacantes.
    /// O que faltar a CBFV cobre com os complementos (até <see cref="ComplementosPorTime"/> por time).
    /// </summary>
    public static readonly IReadOnlyDictionary<SelecaoDaRodada.Setor, int> MinimoPorSetor = new Dictionary<SelecaoDaRodada.Setor, int>
    {
        [SelecaoDaRodada.Setor.Goleiro] = 2, [SelecaoDaRodada.Setor.Defesa] = 5,
        [SelecaoDaRodada.Setor.Meio] = 5, [SelecaoDaRodada.Setor.Ataque] = 3,
    };

    public const int ComplementosPorTime = 4;

    public static readonly SelecaoDaRodada.Setor[] Setores =
        [SelecaoDaRodada.Setor.Goleiro, SelecaoDaRodada.Setor.Defesa, SelecaoDaRodada.Setor.Meio, SelecaoDaRodada.Setor.Ataque];

    /// <summary>Quanto falta de cada setor para o mínimo (só os setores em falta).</summary>
    public static Dictionary<SelecaoDaRodada.Setor, int> Faltam(Func<SelecaoDaRodada.Setor, int> tem) =>
        Setores.Select(s => (s, f: MinimoPorSetor[s] - tem(s))).Where(x => x.f > 0).ToDictionary(x => x.s, x => x.f);

    /// <summary>
    /// Nota de quão "injogável" fica um elenco: o que passa dos complementos pesa muito, cada falta pesa um pouco e
    /// setor muito cheio (acima de 1,6× o mínimo) pesa pouco — assim os atletas que sobram de um setor vão para quem precisa.
    /// </summary>
    private static int Penalidade(IReadOnlyDictionary<SelecaoDaRodada.Setor, int> tem)
    {
        var faltas = Setores.Sum(s => Math.Max(0, MinimoPorSetor[s] - tem.GetValueOrDefault(s)));
        var excesso = Setores.Sum(s => Math.Max(0, tem.GetValueOrDefault(s) * 10 - MinimoPorSetor[s] * 16));
        return 1000 * Math.Max(0, faltas - ComplementosPorTime) + 50 * faltas + excesso;
    }

    public sealed record AtletaNoSorteio(int PlayerId, NivelAtleta Nivel, int Ranking, SelecaoDaRodada.Setor Setor);

    /// <summary><paramref name="AcademiaId"/> nulo: não coube (acabaram as cotas do nível).</summary>
    public sealed record Sorteado(int Ordem, int PlayerId, Guid? AcademiaId);

    /// <summary>
    /// Sorteia a academia de cada atleta, nível por nível (diamante primeiro) e, dentro do nível, pela ordem do ranking.
    /// Pode ir para qualquer academia que ainda tenha cota daquele nível e vaga; entre elas, ficam só as que têm menos
    /// gente do mesmo setor (goleiro, defesa, meio, ataque) em proporção ao tamanho dela, e o sorteio é entre essas — assim ninguém fica com três
    /// goleiros enquanto outra não tem nenhum.
    /// </summary>
    public static List<Sorteado> Sortear(
        IReadOnlyList<AtletaNoSorteio> atletas,
        IReadOnlyList<AcademiaNoSorteio> academias,
        Func<CategoriaAcademia, NivelAtleta, int> cota,
        Random rnd)
    {
        var restante = academias.ToDictionary(a => a.AcademiaId, a => Niveis.ToDictionary(n => n, n => Math.Max(0, cota(a.Categoria, n))));
        var vagas = academias.ToDictionary(a => a.AcademiaId, a => Math.Max(0, a.VagasLivres));
        var porSetor = academias.ToDictionary(a => a.AcademiaId, a => (a.JaTem ?? new Dictionary<SelecaoDaRodada.Setor, int>()).ToDictionary(x => x.Key, x => x.Value));
        // Tamanho de cada uma no sorteio: o equilíbrio é proporcional (a Elite, maior, leva mais de cada setor).
        var capacidade = academias.ToDictionary(a => a.AcademiaId,
            a => (decimal)Math.Max(1, Math.Min(vagas[a.AcademiaId], restante[a.AcademiaId].Values.Sum())));
        decimal Carga(Guid academiaId, SelecaoDaRodada.Setor setor) =>
            porSetor[academiaId].GetValueOrDefault(setor) / capacidade[academiaId];

        var resultado = new List<Sorteado>();
        var ordem = 0;
        foreach (var atleta in atletas.OrderBy(a => a.Nivel).ThenBy(a => a.Ranking))
        {
            var candidatas = academias
                .Where(a => restante[a.AcademiaId][atleta.Nivel] > 0 && vagas[a.AcademiaId] > 0)
                .ToList();
            if (candidatas.Count == 0)
            {
                resultado.Add(new Sorteado(++ordem, atleta.PlayerId, null));
                continue;
            }

            var menor = candidatas.Min(a => Carga(a.AcademiaId, atleta.Setor));
            var finalistas = candidatas.Where(a => Carga(a.AcademiaId, atleta.Setor) == menor).ToList();
            var escolhida = finalistas[rnd.Next(finalistas.Count)];

            restante[escolhida.AcademiaId][atleta.Nivel]--;
            vagas[escolhida.AcademiaId]--;
            porSetor[escolhida.AcademiaId][atleta.Setor] = porSetor[escolhida.AcademiaId].GetValueOrDefault(atleta.Setor) + 1;
            resultado.Add(new Sorteado(++ordem, atleta.PlayerId, escolhida.AcademiaId));
        }

        Equilibrar(resultado, atletas.ToDictionary(a => a.PlayerId), porSetor, rnd);
        return resultado;
    }

    /// <summary>
    /// Depois do sorteio, troca atletas do MESMO nível entre duas academias quando a troca deixa os dois elencos mais
    /// jogáveis (menos faltas de goleiro/defesa/meio/ataque). As cotas de cada nível não mudam e as trocas são tentadas em
    /// ordem aleatória, então o resultado continua sorteado; só não sai time sem goleiro com outro tendo quatro.
    /// </summary>
    private static void Equilibrar(List<Sorteado> resultado, Dictionary<int, AtletaNoSorteio> atletas,
        Dictionary<Guid, Dictionary<SelecaoDaRodada.Setor, int>> porSetor, Random rnd)
    {
        for (var volta = 0; volta < 50; volta++)
        {
            var melhorou = false;
            var colocados = resultado.Select((s, i) => (s, i)).Where(x => x.s.AcademiaId is not null).ToList();
            var pares = new List<(int, int)>();
            for (var x = 0; x < colocados.Count; x++)
                for (var y = x + 1; y < colocados.Count; y++)
                {
                    var (a, b) = (colocados[x].s, colocados[y].s);
                    var (ja, jb) = (atletas[a.PlayerId], atletas[b.PlayerId]);
                    if (a.AcademiaId != b.AcademiaId && ja.Nivel == jb.Nivel && ja.Setor != jb.Setor)
                        pares.Add((colocados[x].i, colocados[y].i));
                }
            foreach (var (i, j) in pares.OrderBy(_ => rnd.Next()))
            {
                var (a, b) = (resultado[i], resultado[j]);
                if (a.AcademiaId == b.AcademiaId) continue;
                var (sa, sb) = (atletas[a.PlayerId].Setor, atletas[b.PlayerId].Setor);
                if (sa == sb) continue;
                var (ta, tb) = (porSetor[a.AcademiaId!.Value], porSetor[b.AcademiaId!.Value]);
                var antes = Penalidade(ta) + Penalidade(tb);
                Mover(ta, sa, sb); Mover(tb, sb, sa);
                if (Penalidade(ta) + Penalidade(tb) < antes)
                {
                    resultado[i] = a with { AcademiaId = b.AcademiaId };
                    resultado[j] = b with { AcademiaId = a.AcademiaId };
                    melhorou = true;
                }
                else
                {
                    Mover(ta, sb, sa); Mover(tb, sa, sb);
                }
            }
            if (!melhorou) break;
        }

        static void Mover(Dictionary<SelecaoDaRodada.Setor, int> t, SelecaoDaRodada.Setor sai, SelecaoDaRodada.Setor entra)
        {
            t[sai] = t.GetValueOrDefault(sai) - 1;
            t[entra] = t.GetValueOrDefault(entra) + 1;
        }
    }

    /// <summary>Uma academia na hora de sortear complementos: quanto tem por setor (atletas + complementos) e quantos complementos ainda cabem.</summary>
    public sealed record AcademiaNosComplementos(Guid AcademiaId, IReadOnlyDictionary<SelecaoDaRodada.Setor, int> Tem, int ComplementosLivres);

    /// <summary>
    /// Sorteia complementos para cobrir o que falta de cada setor (<see cref="MinimoPorSetor"/>), até o limite de cada academia.
    /// Vai em rodadas: um por academia (em ordem aleatória) por vez, para que, se faltar goleiro na lista, a falta se espalhe.
    /// Candidatos por faixa (0 = preferidos, 1, 2…): a faixa seguinte só entra quando a anterior acaba; dentro dela, ao acaso.
    /// </summary>
    public static List<(Guid AcademiaId, int PlayerId, SelecaoDaRodada.Setor Setor)> SortearComplementos(
        IReadOnlyList<AcademiaNosComplementos> academias,
        IReadOnlyDictionary<SelecaoDaRodada.Setor, IReadOnlyList<(int PlayerId, int Faixa)>> candidatos,
        Random rnd)
    {
        var fila = Setores.ToDictionary(s => s, s => new Queue<int>((candidatos.GetValueOrDefault(s) ?? Array.Empty<(int, int)>())
            .OrderBy(c => c.Faixa).ThenBy(_ => rnd.Next()).Select(c => c.PlayerId)));
        var falta = academias.ToDictionary(a => a.AcademiaId, a => Faltam(s => a.Tem.GetValueOrDefault(s)));
        var livres = academias.ToDictionary(a => a.AcademiaId, a => a.ComplementosLivres);
        var escolhidos = new List<(Guid, int, SelecaoDaRodada.Setor)>();
        foreach (var setor in Setores)
        {
            bool algum;
            do
            {
                algum = false;
                foreach (var a in academias.OrderBy(_ => rnd.Next()))
                {
                    var f = falta[a.AcademiaId];
                    if (f.GetValueOrDefault(setor) <= 0 || livres[a.AcademiaId] <= 0 || fila[setor].Count == 0) continue;
                    escolhidos.Add((a.AcademiaId, fila[setor].Dequeue(), setor));
                    f[setor]--;
                    livres[a.AcademiaId]--;
                    algum = true;
                }
            } while (algum);
        }
        return escolhidos;
    }
}
