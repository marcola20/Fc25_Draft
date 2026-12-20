namespace Fc25Draft.Core.Entities;

/// <summary>Departamentos da academia (Art. 45). Os quatro primeiros dão PD; Observação e Captação dá relatórios de scout.</summary>
public enum DepartamentoAcademia
{
    CentroDeTreinamento = 1,
    DesenvolvimentoTecnico = 2,
    PreparacaoFisica = 3,
    AnaliseDeDesempenho = 4,
    ObservacaoECaptacao = 5
}

/// <summary>
/// Departamento comprado por uma academia (Nível II ou III). Fica com a academia (não com a concessão).
/// <see cref="TotalPago"/> acumula o que já foi pago: do II para o III paga-se só a diferença.
/// </summary>
public class AcademiaDepartamento
{
    public Guid Id { get; set; }
    public Guid AcademiaId { get; set; }
    public DepartamentoAcademia Tipo { get; set; }

    /// <summary>2 ou 3.</summary>
    public int Nivel { get; set; }
    public decimal TotalPago { get; set; }
    public DateTime CompradoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }

    public Academia Academia { get; set; } = null!;
}

/// <summary>
/// Potencial dinâmico do atleta de academia (oculto para os clubes; o admin vê). Um por jogador, calculado quando ele
/// entra numa academia pela primeira vez e atualizado uma vez por temporada, na aplicação dos PD.
/// </summary>
public class AcademiaPotencial
{
    public int PlayerId { get; set; }
    public int Potencial { get; set; }
    public int PotencialInicial { get; set; }

    /// <summary>Idade e overall usados no cálculo inicial.</summary>
    public int IdadeInicial { get; set; }
    public int OverallInicial { get; set; }
    public DateTime CalculadoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }

    /// <summary>Temporadas seguidas sem receber PD (estagnação: −2 na 1ª, −4 da 2ª em diante; abandono: −5).</summary>
    public int TemporadasSemPd { get; set; }

    /// <summary>Pontos perdidos por estagnação/abandono que ainda podem voltar pela recuperação (+2 por temporada).</summary>
    public int PerdaARecuperar { get; set; }

    /// <summary>Última temporada em que o potencial foi atualizado (trava: uma vez por temporada).</summary>
    public int? UltimaTemporada { get; set; }

    public Player Jogador { get; set; } = null!;
}

/// <summary>
/// Conta de PD de um atleta numa temporada e a distribuição final (dos donos + potencial, ou do admin na academia sem dono). Enquanto <see cref="AplicadoEm"/> é nulo,
/// é rascunho (recalculado a cada abertura, preservando a distribuição). Depois de aplicado fica congelado.
/// </summary>
public class AcademiaPdAtleta
{
    public Guid Id { get; set; }
    public int Temporada { get; set; }
    public int PlayerId { get; set; }
    public Guid AcademiaId { get; set; }

    public int Idade { get; set; }
    public int Jogos { get; set; }
    public double? Media { get; set; }
    public int PotencialAntes { get; set; }

    public int PdBase { get; set; }
    public int PdIdade { get; set; }
    public int PdPotencial { get; set; }
    public int PdDesempenho { get; set; }
    public int PdCentro { get; set; }
    public int PdEspecial { get; set; }
    public int PdAnalise { get; set; }

    /// <summary>Total limitado a 0–8.</summary>
    public int Total { get; set; }

    /// <summary>Departamento do PD especial (Técnico: Passe/Finalização; Físico: grupo Físico). Nulo sem PD especial.</summary>
    public DepartamentoAcademia? Especial { get; set; }

    /// <summary>PD livres por atributo: 25 números separados por vírgula, na ordem de <c>AtributosPes.Todos</c>.</summary>
    public string? Livres { get; set; }

    /// <summary>Índice do atributo (em <c>AtributosPes.Todos</c>) que recebe o PD especial.</summary>
    public int? AtributoEspecial { get; set; }

    public DateTime AtualizadoEm { get; set; }
    public DateTime? AplicadoEm { get; set; }
    public int? OverallAntes { get; set; }
    public int? OverallDepois { get; set; }
    public int? EvolucaoPesId { get; set; }

    public int? PotencialDepois { get; set; }
    public string? PotencialMotivo { get; set; }

    // ── Escolha dos donos (Marcola, 20/12/2026) ──────────────────────────────────
    // Academia com dono: os donos distribuem até o prazo (AcademiaPdPrazo) os PD SEM o do potencial; na dupla, um propõe e
    // o outro confirma (proposta sem resposta vale no fim do prazo). No fim do prazo a escolha é juntada em Livres com o
    // PD do potencial (pela sugestão); quem não escolheu fica com a sugestão inteira. Depois disso o admin pode ajustar.

    /// <summary>PD dos donos por atributo (25 números), sem o PD do potencial. Nulo = ainda não escolheram.</summary>
    public string? DonosLivres { get; set; }
    public int? DonosAtributoEspecial { get; set; }

    /// <summary>Clube que salvou a escolha dos donos (na dupla, quem propôs).</summary>
    public Guid? DonosPropostoPorId { get; set; }
    public DateTime? DonosPropostoEm { get; set; }

    /// <summary>Confirmada pelo outro sócio (ou dono sozinho, que já vale ao salvar).</summary>
    public DateTime? DonosConfirmadoEm { get; set; }

    /// <summary>Quando a escolha dos donos foi juntada em <see cref="Livres"/> (fim do prazo). Nulo = ainda não.</summary>
    public DateTime? JuntadoEm { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}

/// <summary>Prazo para os donos das academias escolherem os PD da temporada (o admin marca quando a Liga de Base acaba).</summary>
public class AcademiaPdPrazo
{
    public int Temporada { get; set; }

    /// <summary>Fim do prazo (UTC).</summary>
    public DateTime FechaEm { get; set; }
    public DateTime MarcadoEm { get; set; }
}

/// <summary>Registro de cada PD aplicado: atleta, atributo, quantidade, origem e temporada (Art. 36).</summary>
public class AcademiaPdLancamento
{
    public Guid Id { get; set; }
    public int Temporada { get; set; }
    public int PlayerId { get; set; }
    public Guid AcademiaId { get; set; }
    public int AtributoIndice { get; set; }
    public string Atributo { get; set; } = null!;
    public int Quantidade { get; set; }

    /// <summary>"ACADEMIA" (PD livre: base, idade, potencial, desempenho, CT, análise), "TECNICO" ou "FISICO".</summary>
    public string Origem { get; set; } = null!;
    public int? EvolucaoPesId { get; set; }
    public DateTime CriadoEm { get; set; }
}

/// <summary>Trava: os PD da temporada foram aplicados (uma vez por temporada).</summary>
public class AcademiaPdFechamento
{
    public int Temporada { get; set; }
    public DateTime AplicadoEm { get; set; }
    public int Atletas { get; set; }
    public int Pontos { get; set; }
}

/// <summary>
/// Pontos de Reputação (PR) de um clube administrador, por conquista da academia (Art. 16). Entram na influência da
/// temporada seguinte. Marcos de atleta valem uma vez por atleta (índice único em Tipo + PlayerId).
/// </summary>
public class AcademiaReputacao
{
    public Guid Id { get; set; }
    public int Temporada { get; set; }
    public Guid TeamId { get; set; }
    public Guid? AcademiaId { get; set; }
    public int? PlayerId { get; set; }

    /// <summary>Ver <c>AcademiasRegras.Reputacao</c>: SERIE_A, SERIE_B, SELECAO, OVERALL_80, OVERALL_85, NEGOCIADO, CAMPEA, VICE, AJUSTE.</summary>
    public string Tipo { get; set; } = null!;
    public int Pontos { get; set; }
    public string Descricao { get; set; } = null!;
    public DateTime CriadaEm { get; set; }

    public Team Team { get; set; } = null!;
}
