using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.Entities;

/// <summary>Ajustes da entrevista coletiva (uma linha só).</summary>
public class ColetivaConfig
{
    public const int UnicoId = 1;

    public int Id { get; set; } = UnicoId;

    /// <summary>Desligada, nenhum jogo novo abre coletiva (as já abertas seguem até o prazo).</summary>
    public bool Ativa { get; set; } = true;

    /// <summary>Quanto a confiança da diretoria sobe para quem responde. Vale para as coletivas respondidas daqui em diante.</summary>
    public int Moral { get; set; } = Coletivas.MoralPadrao;

    public int HorasParaResponder { get; set; } = Coletivas.HorasPadrao;

    /// <summary>Só jogo encerrado depois disto abre coletiva: os antigos não geram uma enxurrada de avisos.</summary>
    public DateTime Desde { get; set; }
}

/// <summary>Pergunta do banco da imprensa: o site preenche as {variáveis} com os dados do jogo.</summary>
public class ColetivaPergunta
{
    public Guid PerguntaId { get; set; }
    public SituacaoColetiva Situacao { get; set; }
    public string Texto { get; set; } = null!;

    /// <summary>Respostas prontas (de 2 a 4), também com {variáveis}.</summary>
    public string[] Respostas { get; set; } = Array.Empty<string>();

    public bool Ativa { get; set; } = true;
    public DateTime CriadaEm { get; set; }
}

/// <summary>A coletiva de um clube depois de um jogo: uma por clube e partida. Responde o técnico ou o auxiliar.</summary>
public class Coletiva
{
    public Guid ColetivaId { get; set; }
    public Guid PartidaId { get; set; }
    public Guid TimeId { get; set; }

    /// <summary>O placar de quando as perguntas foram montadas: corrigido o resultado antes da resposta, elas são refeitas.</summary>
    public int GolsPro { get; set; }
    public int GolsContra { get; set; }

    /// <summary>Quem comandava o clube quando a imprensa chamou.</summary>
    public Guid? TecnicoId { get; set; }

    public DateTime CriadaEm { get; set; }
    public DateTime FechaEm { get; set; }

    public DateTime? RespondidaEm { get; set; }

    /// <summary>Quem respondeu (técnico ou auxiliar).</summary>
    public Guid? TreinadorId { get; set; }

    /// <summary>Quanto a resposta valeu na confiança da diretoria (fica gravado: mudar o ajuste não mexe no passado).</summary>
    public int Moral { get; set; }

    public LigaPartida Partida { get; set; } = null!;
    public Team Time { get; set; } = null!;
    public Treinador? Tecnico { get; set; }
    public Treinador? Treinador { get; set; }
    public ICollection<ColetivaItem> Itens { get; set; } = new List<ColetivaItem>();
}

/// <summary>Uma pergunta feita numa coletiva, com o texto já preenchido.</summary>
public class ColetivaItem
{
    public Guid ItemId { get; set; }
    public Guid ColetivaId { get; set; }
    public int Ordem { get; set; }

    /// <summary>De onde veio (para não repetir); nulo se a pergunta foi apagada do banco.</summary>
    public Guid? PerguntaId { get; set; }

    public SituacaoColetiva Situacao { get; set; }
    public string Pergunta { get; set; } = null!;
    public string[] Opcoes { get; set; } = Array.Empty<string>();
    public string? Resposta { get; set; }

    /// <summary>O treinador escreveu a resposta em vez de escolher uma pronta.</summary>
    public bool Propria { get; set; }

    /// <summary>Tirada do ar pelo admin: some do site e da votação.</summary>
    public bool Oculta { get; set; }

    public Coletiva Coletiva { get; set; } = null!;
    public ColetivaPergunta? Origem { get; set; }
}

/// <summary>Voto na frase da rodada: um por pessoa e rodada, pode trocar até fechar.</summary>
public class ColetivaVoto
{
    public Guid RodadaId { get; set; }
    public Guid TreinadorId { get; set; }
    public Guid ItemId { get; set; }
    public DateTime Em { get; set; }

    public LigaRodada Rodada { get; set; } = null!;
    public Treinador Treinador { get; set; } = null!;
    public ColetivaItem Item { get; set; } = null!;
}

/// <summary>Votação apurada de uma rodada; sem item, ninguém votou.</summary>
public class ColetivaFrase
{
    public Guid RodadaId { get; set; }
    public Guid? ItemId { get; set; }
    public int Votos { get; set; }
    public DateTime ApuradaEm { get; set; }

    public LigaRodada Rodada { get; set; } = null!;
    public ColetivaItem? Item { get; set; }
}
