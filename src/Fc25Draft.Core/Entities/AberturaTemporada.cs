namespace Fc25Draft.Core.Entities;

/// <summary>
/// Dia em que a temporada abre (o da Supercopa). Todo o calendário da temporada — rodadas,
/// janelas de transferência e playoff — sai desta data; cada temporada guarda a sua.
/// </summary>
public class AberturaTemporada
{
    /// <summary>Ano da temporada (2010, 2011...), igual ao da Liga.</summary>
    public int Temporada { get; set; }

    public DateTime Abertura { get; set; }

    /// <summary>Janela de transferências no meio da temporada: quando abre (nula = sem janela do meio).</summary>
    public DateTime? JanelaDoMeioAbre { get; set; }

    /// <summary>Quando a janela do meio fecha.</summary>
    public DateTime? JanelaDoMeioFecha { get; set; }

    /// <summary>Dia do playoff de acesso; nulo = no sábado seguinte ao último jogo.</summary>
    public DateTime? PlayoffAcesso { get; set; }

    /// <summary>Dia da final da Copa; nulo = no sábado seguinte às semifinais.</summary>
    public DateTime? FinalDaCopa { get; set; }

    /// <summary>Último dia (inclusive) em que o admin reabriu a contratação da comissão técnica; nulo = só o prazo normal.</summary>
    public DateTime? ComissaoReabertaAte { get; set; }

    public DateTime AtualizadoEm { get; set; }
}
