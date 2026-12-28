using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.DTOs;

/// <summary>Um jogador do elenco na tela do treino.</summary>
/// <param name="PorQueNaoTreina">Nulo = pode treinar.</param>
/// <param name="Foco">O foco escolhido nesta semana (nulo = não está no treino).</param>
/// <param name="GanhosNaTemporada">Atributos que já subiram no treino nesta temporada.</param>
/// <param name="Emprestado">Está no clube por empréstimo: treina, mas não entra no apadrinhamento.</param>
public record TreinoJogadorDto(
    int PlayerId,
    string Nome,
    string Posicao,
    int Overall,
    int? Idade,
    bool Goleiro,
    string? PorQueNaoTreina,
    FocoDoTreino? Foco,
    int GanhosNaTemporada,
    GrupoDePosicao Grupo = GrupoDePosicao.Meio,
    bool JogouNaSemana = false,
    bool Emprestado = false);

/// <summary>O treino que aconteceu (ou não) numa semana.</summary>
/// <param name="AtributoDoJogo">O que subiu a mais por ele ter entrado em campo na semana.</param>
/// <param name="EsperandoJogo">Treinou, mas o jogo da semana ainda não tem resultado: o +1 de quem jogou vem depois.</param>
public record TreinoResultadoDto(
    DateTime Semana,
    int PlayerId,
    string Nome,
    FocoDoTreino Foco,
    string? Atributo,
    int? OverallAntes,
    int? OverallDepois,
    string? SemEfeito,
    DateTime? AplicadoEm,
    string? AtributoDoPadrinho = null,
    string? AtributoDoJogo = null,
    bool EsperandoJogo = false)
{
    /// <summary>Quantos pontos de atributo ele ganhou nessa semana.</summary>
    public int Ganho => Atributo is null
        ? 0
        : TreinoCriterios.GanhoPorSemana
          + (AtributoDoPadrinho is null ? 0 : PadrinhoCriterios.ExtraNoTreino)
          + (AtributoDoJogo is null ? 0 : TreinoCriterios.ExtraPorJogar);

    /// <summary>Os atributos que subiram nessa semana (o do treino, o do padrinho e o de quem jogou).</summary>
    public IEnumerable<string> Subiram => new[] { Atributo, AtributoDoPadrinho, AtributoDoJogo }.OfType<string>();
}

/// <param name="Semana">Primeiro dia da semana, domingo (Brasília).</param>
/// <param name="FechaEm">Quando o treino acontece (domingo seguinte, 0h de Brasília).</param>
/// <param name="UltimaSemana">O que aconteceu no treino da semana passada.</param>
public record TreinoDoTimeDto(
    DateTime Semana,
    DateTime FechaEm,
    IReadOnlyList<TreinoJogadorDto> Jogadores,
    IReadOnlyList<TreinoResultadoDto> UltimaSemana,
    PadrinhoDto? Padrinho = null,
    IReadOnlyList<PadrinhoCandidatoDto>? Veteranos = null,
    bool PodeApadrinhar = false,
    int Vagas = TreinoCriterios.JogadoresPorSemana,
    int IdadeMaxima = TreinoCriterios.IdadeMaxima,
    bool TreinadorDeGoleiros = false)
{
    public int Escolhidos => Jogadores.Count(j => j.Foco is not null);
}

public record TreinoEscolhaRequest(int PlayerId, FocoDoTreino Foco);

/// <summary>O par de padrinho e afilhado do time na temporada.</summary>
/// <param name="Treinos">Semanas que o afilhado já treinou com o padrinho (o bônus da virada pede PadrinhoCriterios.TreinosParaOBonus).</param>
public record PadrinhoDto(int PadrinhoId, string PadrinhoNome, int AfilhadoId, string AfilhadoNome, int Treinos);

/// <summary>Veterano do elenco que pode ser padrinho.</summary>
public record PadrinhoCandidatoDto(int PlayerId, string Nome, string Posicao, int? Idade, int Overall, GrupoDePosicao Grupo);

public record ApadrinharRequest(int PadrinhoId, int AfilhadoId);

/// <summary>O treino de um time no painel do admin.</summary>
/// <param name="PodemTreinar">Jogadores do elenco que podem treinar.</param>
public record TreinoDoTimeNaLigaDto(Guid TeamId, string TeamName, TreinoDoTimeDto Treino, int PodemTreinar)
{
    /// <summary>Quantos dá para escolher nesta semana (as vagas, ou menos se não há tanta gente que pode).</summary>
    public int Cabem => Math.Min(Treino.Vagas, PodemTreinar);
    public bool Montou => Treino.Escolhidos >= Cabem;
}

/// <summary>O treino da semana de todos os times (painel do admin).</summary>
/// <param name="EvolucoesPendentes">Evoluções do treino que ainda não foram para o save do PES.</param>
public record TreinoDaLigaDto(DateTime Semana, DateTime FechaEm, IReadOnlyList<TreinoDoTimeNaLigaDto> Times, int EvolucoesPendentes);

/// <summary>Um treino que já aconteceu nesta temporada, com o time em que foi feito (histórico do admin).</summary>
public record TreinoHistoricoDto(Guid TeamId, TreinoResultadoDto Resultado);
