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

    public sealed record AcademiaNoSorteio(Guid AcademiaId, CategoriaAcademia Categoria, int VagasLivres);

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
        var porSetor = academias.ToDictionary(a => a.AcademiaId, _ => new Dictionary<SelecaoDaRodada.Setor, int>());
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
        return resultado;
    }
}
