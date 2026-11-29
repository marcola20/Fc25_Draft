using Fc25Draft.Core.Enums;

namespace Fc25Draft.Core.Utilities;

/// <summary>Nota de um jogador num jogo, com o que a seleção da rodada precisa para escolher.</summary>
public sealed record NotaDoJogo(int JogadorId, string Nome, int PositionId, Guid TimeId, string TimeNome, decimal Nota, bool MelhorEmCampo);

/// <summary>Jogador escolhido e a linha do campo em que ele entrou (o setor da vaga, não o do cadastro).</summary>
public sealed record EscolhidoDaSelecao(NotaDoJogo Jogador, SelecaoDaRodada.Setor Linha);

/// <summary>
/// Seleção da rodada pela nota oficial (a da liga, ver NotasOficiais; a do PES só em jogo antigo sem registro). Não tem formação fixa: cada formação da lista é montada com os de maior
/// nota de cada vaga e fica a que soma mais. Defesa com 4 é lateral-direito, 2 zagueiros e lateral-esquerdo; com
/// 3, três zagueiros; com 5, os laterais e 3 zagueiros. Meio e ataque aceitam qualquer um do setor.
/// <para>
/// Vaga sem gente da posição fica com o melhor que sobrou do mesmo setor (lateral de zagueiro, perde 0,3 na conta)
/// e, se nem assim, com o melhor de linha (perde 1,0); goleiro só entra no gol. A penalidade é só para escolher a
/// formação: a nota mostrada é a do jogo. Empate na soma fica com a que vem antes na lista.
/// </para>
/// </summary>
public static class SelecaoDaRodada
{
    public enum Setor { Goleiro, Defesa, Meio, Ataque }

    private sealed record Vaga(Setor Setor, Func<int, bool> Aceita);

    private const decimal PenalidadeMesmoSetor = 0.3m, PenalidadeOutroSetor = 1.0m;

    /// <summary>Defensores, meias e atacantes de cada formação, na ordem de preferência do empate.</summary>
    public static readonly (int Defesa, int Meio, int Ataque)[] Formacoes =
    [
        (4, 3, 3), (4, 4, 2), (3, 4, 3), (4, 2, 4), (3, 5, 2), (3, 3, 4), (4, 5, 1), (5, 3, 2), (5, 4, 1),
    ];

    private static readonly Vaga Goleiro = new(Setor.Goleiro, p => p == (int)PositionType.Goleiro);
    private static readonly Vaga LateralDireito = new(Setor.Defesa, p => p == (int)PositionType.LateralDireito);
    private static readonly Vaga Zagueiro = new(Setor.Defesa, p => p == (int)PositionType.Zagueiro);
    private static readonly Vaga LateralEsquerdo = new(Setor.Defesa, p => p == (int)PositionType.LateralEsquerdo);
    private static readonly Vaga Meio = new(Setor.Meio, p => SetorDa(p) == Setor.Meio);
    private static readonly Vaga Ataque = new(Setor.Ataque, p => SetorDa(p) == Setor.Ataque);

    public static Setor SetorDa(int positionId) => (PositionType)positionId switch
    {
        PositionType.Goleiro => Setor.Goleiro,
        PositionType.Zagueiro or PositionType.LateralEsquerdo or PositionType.LateralDireito => Setor.Defesa,
        PositionType.PontaEsquerda or PositionType.PontaDireita or PositionType.Centroavante or PositionType.SegundoAtacante => Setor.Ataque,
        _ => Setor.Meio
    };

    /// <summary>"4-3-3" a partir das linhas dos escolhidos.</summary>
    public static string NomeDaFormacao(IEnumerable<Setor> linhas)
    {
        var lista = linhas.ToList();
        return $"{lista.Count(l => l == Setor.Defesa)}-{lista.Count(l => l == Setor.Meio)}-{lista.Count(l => l == Setor.Ataque)}";
    }

    private static Vaga[] Vagas((int Defesa, int Meio, int Ataque) f)
    {
        var defesa = f.Defesa == 3
            ? new[] { Zagueiro, Zagueiro, Zagueiro }
            : new[] { LateralDireito }.Concat(Enumerable.Repeat(Zagueiro, f.Defesa - 2)).Append(LateralEsquerdo);
        return new[] { Goleiro }
            .Concat(defesa)
            .Concat(Enumerable.Repeat(Meio, f.Meio))
            .Concat(Enumerable.Repeat(Ataque, f.Ataque))
            .ToArray();
    }

    public static IReadOnlyList<EscolhidoDaSelecao> Montar(IEnumerable<NotaDoJogo> notas)
    {
        // Melhor nota de cada jogador; desempate: melhor em campo e depois o nome.
        var disponiveis = notas
            .GroupBy(n => n.JogadorId)
            .Select(g => g.OrderByDescending(n => n.Nota).ThenByDescending(n => n.MelhorEmCampo).First())
            .OrderByDescending(n => n.Nota)
            .ThenByDescending(n => n.MelhorEmCampo)
            .ThenBy(n => n.Nome)
            .ToList();

        // A que preenche mais vagas; depois a de maior soma; depois a primeira da lista.
        return Formacoes
            .Select(f => Preencher(Vagas(f), disponiveis))
            .Select((m, i) => (m.Escolhidos, m.Soma, Ordem: i))
            .OrderByDescending(m => m.Escolhidos.Count)
            .ThenByDescending(m => m.Soma)
            .ThenBy(m => m.Ordem)
            .First()
            .Escolhidos;
    }

    private static (IReadOnlyList<EscolhidoDaSelecao> Escolhidos, decimal Soma) Preencher(Vaga[] vagas, List<NotaDoJogo> disponiveis)
    {
        var escolhidos = new NotaDoJogo?[vagas.Length];
        var penalidade = 0m;
        bool Livre(NotaDoJogo n) => !escolhidos.Contains(n);

        // 1º a posição certa; 2º o mesmo setor; 3º qualquer jogador de linha.
        var criterios = new (Func<Vaga, NotaDoJogo, bool> Aceita, decimal Penalidade)[]
        {
            ((v, n) => v.Aceita(n.PositionId), 0m),
            ((v, n) => SetorDa(n.PositionId) == v.Setor, PenalidadeMesmoSetor),
            ((v, n) => v.Setor != Setor.Goleiro && SetorDa(n.PositionId) != Setor.Goleiro, PenalidadeOutroSetor),
        };
        foreach (var (aceita, perde) in criterios)
            for (int i = 0; i < vagas.Length; i++)
            {
                if (escolhidos[i] is not null) continue;
                escolhidos[i] = disponiveis.FirstOrDefault(n => Livre(n) && aceita(vagas[i], n));
                if (escolhidos[i] is not null) penalidade += perde;
            }

        var lista = vagas
            .Zip(escolhidos, (v, n) => (v, n))
            .Where(x => x.n is not null)
            .Select(x => new EscolhidoDaSelecao(x.n!, x.v.Setor))
            .ToList();
        return (lista, lista.Sum(e => e.Jogador.Nota) - penalidade);
    }
}
