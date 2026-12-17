namespace Fc25Draft.Core.Entities;

/// <summary>Nível do atleta no ranking da distribuição: cada categoria de academia tem uma cota de cada nível.</summary>
public enum NivelAtleta
{
    Diamante = 1,
    Ouro = 2,
    Prata = 3,
    Bronze = 4
}

public enum StatusDistribuicao
{
    /// <summary>Ranking, cotas e ajustes ainda mudam.</summary>
    Rascunho = 1,

    /// <summary>Academias sorteadas e gravadas (dá para mostrar ao vivo ou desfazer).</summary>
    Sorteada = 2,

    /// <summary>Virou vínculo nas academias: não muda mais.</summary>
    Aplicada = 3
}

/// <summary>
/// Distribuição dos atletas sem clube (15–23) pelas academias: ranking por potencial + desempenho na Liga de Base,
/// níveis (diamante, ouro, prata, bronze) pelas cotas de cada categoria e sorteio ao vivo de qual academia leva cada um.
/// Uma por temporada. O ranking e as cotas mudam à vontade até o sorteio; o sorteio pode ser desfeito até aplicar.
/// </summary>
public class AcademiaDistribuicao
{
    public Guid DistribuicaoId { get; set; }
    public int Temporada { get; set; }
    public StatusDistribuicao Status { get; set; } = StatusDistribuicao.Rascunho;

    // Fórmula da nota: potencial + (média − referência) × peso, limitado a ±limite, com JogosMinimos+ jogos.
    public decimal MediaReferencia { get; set; } = 6.5m;
    public decimal PesoDesempenho { get; set; } = 4m;
    public decimal LimiteDesempenho { get; set; } = 4m;
    public int JogosMinimos { get; set; } = 3;

    public DateTime CriadaEm { get; set; }

    /// <summary>Última vez que potencial, jogos e médias foram lidos de novo.</summary>
    public DateTime DadosEm { get; set; }
    public DateTime? SorteadaEm { get; set; }
    public DateTime? AplicadaEm { get; set; }

    public ICollection<AcademiaDistribuicaoCota> Cotas { get; set; } = new List<AcademiaDistribuicaoCota>();
    public ICollection<AcademiaDistribuicaoAtleta> Atletas { get; set; } = new List<AcademiaDistribuicaoAtleta>();
}

/// <summary>Quantos atletas de cada nível cada academia da categoria recebe.</summary>
public class AcademiaDistribuicaoCota
{
    public Guid DistribuicaoId { get; set; }
    public CategoriaAcademia Categoria { get; set; }
    public NivelAtleta Nivel { get; set; }
    public int Quantidade { get; set; }

    public AcademiaDistribuicao Distribuicao { get; set; } = null!;
}

/// <summary>
/// Atleta no ranking. Potencial, jogos e média são uma foto (refeita em "Atualizar dados"); ajuste, nível fixo e exclusão
/// são do admin e sobrevivem à atualização. Academia e ordem só existem depois do sorteio.
/// </summary>
public class AcademiaDistribuicaoAtleta
{
    public Guid Id { get; set; }
    public Guid DistribuicaoId { get; set; }
    public int PlayerId { get; set; }

    public int Potencial { get; set; }
    public int Jogos { get; set; }
    public decimal? Media { get; set; }

    /// <summary>Pontos somados à nota pelo admin (positivo sobe, negativo desce).</summary>
    public decimal Ajuste { get; set; }

    /// <summary>Nível escolhido à mão: o jogador fica nele, seja qual for a nota.</summary>
    public NivelAtleta? NivelFixo { get; set; }

    /// <summary>Fora do sorteio (continua onde está).</summary>
    public bool Excluido { get; set; }

    // Gravados no sorteio.
    public NivelAtleta? Nivel { get; set; }
    public int? Ranking { get; set; }
    public Guid? AcademiaId { get; set; }
    public int? OrdemSorteio { get; set; }

    public AcademiaDistribuicao Distribuicao { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
    public Academia? Academia { get; set; }
}
