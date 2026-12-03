namespace Fc25Draft.Core.Entities;

/// <summary>
/// Relatório de scout (Art. 39 e 48): revela ao clube administrador a faixa (Nível II) ou o número exato (Nível III) do
/// potencial de um atleta, no dia do relatório. Privado para o clube que pediu.
/// </summary>
public class AcademiaScoutRelatorio
{
    public Guid Id { get; set; }
    public int Temporada { get; set; }

    /// <summary>Academia cuja cota foi usada.</summary>
    public Guid AcademiaId { get; set; }

    /// <summary>Clube que pediu (o administrador) e o único que vê.</summary>
    public Guid TeamId { get; set; }
    public int PlayerId { get; set; }
    public bool Exato { get; set; }
    public int Potencial { get; set; }
    public string Faixa { get; set; } = null!;

    /// <summary>"DEPARTAMENTO" (cota do departamento) ou "CAMPEA" (oportunidade extra da campeã da Liga de Base, Art. 52).</summary>
    public string Origem { get; set; } = null!;
    public DateTime CriadoEm { get; set; }

    public Academia Academia { get; set; } = null!;
    public Team Team { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}

/// <summary>
/// Indicação de atleta sem clube e fora das academias (Art. 58–59). A CBFV (admin) aprova e escolhe a academia, ou recusa.
/// Status: PENDENTE, APROVADA, RECUSADA, CANCELADA.
/// </summary>
public class AcademiaIndicacao
{
    public Guid Id { get; set; }
    public Guid AcademiaId { get; set; }
    public Guid TeamId { get; set; }
    public int PlayerId { get; set; }
    public string? Observacao { get; set; }
    public string Status { get; set; } = null!;
    public DateTime CriadaEm { get; set; }
    public DateTime? DecididaEm { get; set; }
    public Guid? AcademiaDestinoId { get; set; }
    public string? Resposta { get; set; }

    public Academia Academia { get; set; } = null!;
    public Team Team { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}

/// <summary>Premiação da Liga de Base de uma temporada (Art. 52 + PR de campeã e vice). Trava: uma por temporada.</summary>
public class AcademiaPremiacao
{
    public int Temporada { get; set; }
    public Guid LigaId { get; set; }
    public Guid CampeaTimeId { get; set; }
    public Guid? CampeaAcademiaId { get; set; }
    public Guid? ViceTimeId { get; set; }
    public Guid? ViceAcademiaId { get; set; }
    public decimal Premio { get; set; }
    public DateTime PagaEm { get; set; }
    public string Resumo { get; set; } = null!;
}
