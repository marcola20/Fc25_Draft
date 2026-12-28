using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.Entities;

/// <summary>
/// Um jogador escolhido para o treino da semana (até 3 por time). Quando a semana fecha, o treino acontece: o
/// atributo sobe (com a <see cref="EvolucaoPes"/> pendente para o Editor PES) ou fica o motivo de não ter subido.
/// </summary>
public class TreinoSemanal
{
    public Guid TreinoId { get; set; }
    public Guid TeamId { get; set; }
    public int PlayerId { get; set; }

    /// <summary>Primeiro dia da semana: domingo, ou segunda até a de 28/12/2026 (data de Brasília, sem hora).</summary>
    public DateTime Semana { get; set; }

    public FocoDoTreino Foco { get; set; }
    public DateTime EscolhidoEm { get; set; }

    /// <summary>Quando o treino aconteceu (a semana fechou); nulo = ainda vai acontecer.</summary>
    public DateTime? AplicadoEm { get; set; }

    /// <summary>Atributo que subiu (nome do PES); nulo se não subiu.</summary>
    public string? Atributo { get; set; }

    /// <summary>Atributo que subiu a mais por ele ter padrinho no clube; nulo se não teve.</summary>
    public string? AtributoDoPadrinho { get; set; }

    /// <summary>Atributo que subiu a mais por ele ter entrado em campo na semana; nulo se não jogou.</summary>
    public string? AtributoDoJogo { get; set; }

    /// <summary>
    /// Quando se conferiu se ele jogou na semana; nulo = treinou, mas o jogo da semana ainda não tinha resultado (o +1
    /// de quem jogou vem depois).
    /// </summary>
    public DateTime? JogoConferidoEm { get; set; }

    public int? OverallAntes { get; set; }
    public int? OverallDepois { get; set; }

    /// <summary>Por que não subiu (saiu do clube, atributos no máximo); nulo se subiu ou ainda não aconteceu.</summary>
    public string? SemEfeito { get; set; }

    public int? EvolucaoPesId { get; set; }

    public Team Team { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
