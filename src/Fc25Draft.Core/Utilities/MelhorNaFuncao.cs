using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Utilities;

/// <summary>
/// Quem é o "Melhor na função" entre os titulares, quando a escalação deixa a função sem jogador: o Editor PES grava
/// esse jogador no jogo (em vez de deixar o jogo escolher). Só conta quem tem atributos do PES.
/// <list type="bullet">
/// <item>Capitão: quem tem Liderança; depois o maior overall; depois o mais velho.</item>
/// <item>Faltas curtas (1 e 2, jogadores diferentes): bola parada, curva e finalização; +3 por Folha Seca e por
/// Chute sem Rotação.</item>
/// <item>Falta longa: bola parada, passe alto e curva.</item>
/// <item>Pênaltis: bola parada e finalização; +5 para Especialista em Pênaltis.</item>
/// <item>Escanteios (os dois lados): bola parada, curva e passe alto; +3 para Cruzamento Preciso.</item>
/// <item>Os 3 que atacam: cabeceio, impulsão, contato físico e altura; +3 para a habilidade Cabeceio. Não entram o
/// goleiro nem quem bate os escanteios.</item>
/// </list>
/// Goleiro só entra na conta do capitão.
/// </summary>
public static class MelhorNaFuncao
{
    public sealed record Candidato(int PlayerId, short PositionId, int Overall, int? Idade, PlayerAtributos? A);

    public const string Capitao = "capitao", FaltaCurta1 = "faltaCurta1", FaltaCurta2 = "faltaCurta2",
        FaltaLonga = "faltaLonga", Penaltis = "penaltis", EscanteioEsquerdo = "escanteioEsquerdo",
        EscanteioDireito = "escanteioDireito", Ataque1 = "ataque1", Ataque2 = "ataque2", Ataque3 = "ataque3";

    private static int Hab(PlayerAtributos a, string nome)
    {
        var i = IndiceDa(nome);
        return a.Habilidades is long m && i >= 0 && (m >> i & 1) == 1 ? 1 : 0;
    }

    private static int IndiceDa(string nome)
    {
        for (var i = 0; i < HabilidadesPes.Habilidades.Count; i++)
            if (HabilidadesPes.Habilidades[i] == nome) return i;
        return -1;
    }

    public static double FaltaCurta(PlayerAtributos a) =>
        a.BolaParada * 0.5 + a.Curva * 0.3 + a.Finalizacao * 0.2 + 3 * (Hab(a, "Folha Seca") + Hab(a, "Chute sem Rotação"));

    public static double FaltaLongaNota(PlayerAtributos a) => a.BolaParada * 0.5 + a.PasseAlto * 0.3 + a.Curva * 0.2;

    public static double Penalti(PlayerAtributos a) =>
        a.BolaParada * 0.5 + a.Finalizacao * 0.5 + 5 * Hab(a, "Especialista em Pênaltis");

    public static double Escanteio(PlayerAtributos a) =>
        a.BolaParada * 0.4 + a.Curva * 0.3 + a.PasseAlto * 0.3 + 3 * Hab(a, "Cruzamento Preciso");

    public static double JogoAereo(PlayerAtributos a) =>
        a.Cabeceio * 0.5 + a.Impulsao * 0.2 + a.ContatoFisico * 0.2 + ((a.Altura ?? 180) - 180) * 0.5 + 3 * Hab(a, "Cabeceio");

    /// <summary>
    /// Completa as funções que vieram vazias (nulas) com o melhor titular. <paramref name="definidas"/> = função ->
    /// jogador escolhido no site (nulo = "Melhor na função"). Devolve as funções preenchidas (as do site ficam como
    /// estão) e quais foram escolhidas aqui.
    /// </summary>
    public static (IReadOnlyDictionary<string, int?> Funcoes, IReadOnlySet<string> Escolhidas) Completar(
        IReadOnlyDictionary<string, int?> definidas, IReadOnlyList<Candidato> titulares)
    {
        var f = new Dictionary<string, int?>(definidas);
        var escolhidas = new HashSet<string>();
        var comAtributos = titulares.Where(t => t.A != null).ToList();
        var deLinha = comAtributos.Where(t => t.PositionId != 1).ToList();

        void Escolher(string funcao, IEnumerable<Candidato> ordem, IEnumerable<int?>? evitar = null)
        {
            if (f.GetValueOrDefault(funcao) != null) return;
            var fora = (evitar ?? []).Where(x => x != null).Select(x => x!.Value).ToHashSet();
            var c = ordem.FirstOrDefault(t => !fora.Contains(t.PlayerId));
            if (c == null) return;
            f[funcao] = c.PlayerId;
            escolhidas.Add(funcao);
        }

        Escolher(Capitao, comAtributos
            .OrderByDescending(t => Hab(t.A!, "Liderança"))
            .ThenByDescending(t => t.Overall)
            .ThenByDescending(t => t.Idade ?? 0));

        var faltaCurta = deLinha.OrderByDescending(t => FaltaCurta(t.A!)).ToList();
        Escolher(FaltaCurta1, faltaCurta, [f.GetValueOrDefault(FaltaCurta2)]);
        Escolher(FaltaCurta2, faltaCurta, [f.GetValueOrDefault(FaltaCurta1)]);
        Escolher(FaltaLonga, deLinha.OrderByDescending(t => FaltaLongaNota(t.A!)));
        Escolher(Penaltis, deLinha.OrderByDescending(t => Penalti(t.A!)));
        var escanteio = deLinha.OrderByDescending(t => Escanteio(t.A!)).ToList();
        Escolher(EscanteioEsquerdo, escanteio);
        Escolher(EscanteioDireito, escanteio);

        var batedores = new[] { f.GetValueOrDefault(EscanteioEsquerdo), f.GetValueOrDefault(EscanteioDireito) };
        var aereo = deLinha.OrderByDescending(t => JogoAereo(t.A!)).ToList();
        foreach (var funcao in new[] { Ataque1, Ataque2, Ataque3 })
            Escolher(funcao, aereo, batedores.Concat([f.GetValueOrDefault(Ataque1), f.GetValueOrDefault(Ataque2), f.GetValueOrDefault(Ataque3)]));

        return (f, escolhidas);
    }
}
