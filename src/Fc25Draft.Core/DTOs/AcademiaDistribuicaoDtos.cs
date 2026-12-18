using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.DTOs;

/// <summary>Distribuição dos atletas pelas academias, como o admin vê (com potencial e nota).</summary>
public sealed record AcademiaDistribuicaoDto(
    Guid DistribuicaoId,
    int Temporada,
    StatusDistribuicao Status,
    string? LigaBase,
    decimal MediaReferencia,
    decimal PesoDesempenho,
    decimal LimiteDesempenho,
    int JogosMinimos,
    DateTime DadosEm,
    DateTime? SorteadaEm,
    DateTime? AplicadaEm,
    IReadOnlyList<AcademiaDistribuicaoCotaDto> Cotas,
    IReadOnlyList<AcademiaDistribuicaoAcademiaDto> Academias,
    IReadOnlyList<AcademiaDistribuicaoAtletaDto> Atletas,
    IReadOnlyList<string> Problemas)
{
    public int Cota(CategoriaAcademia categoria, NivelAtleta nivel) =>
        Cotas.FirstOrDefault(c => c.Categoria == categoria && c.Nivel == nivel)?.Quantidade ?? 0;

    /// <summary>Soma das cotas do nível em todas as academias.</summary>
    public int TamanhoDoNivel(NivelAtleta nivel) => Academias.Sum(a => Cota(a.Categoria, nivel));
}

public sealed record AcademiaDistribuicaoCotaDto(CategoriaAcademia Categoria, NivelAtleta Nivel, int Quantidade);

/// <param name="Mantidos">Atletas que já estão nela e ficam fora do sorteio (ocupam vaga).</param>
/// <param name="MantidosPorSetor">Dos mantidos, quantos de cada setor (goleiro, defesa, meio, ataque).</param>
public sealed record AcademiaDistribuicaoAcademiaDto(Guid AcademiaId, string Nome, CategoriaAcademia Categoria, int Vagas, int Mantidos, string TimeBaseNome,
    IReadOnlyDictionary<Fc25Draft.Core.Utilities.SelecaoDaRodada.Setor, int> MantidosPorSetor,
    IReadOnlyDictionary<Fc25Draft.Core.Utilities.SelecaoDaRodada.Setor, int> ComplementosPorSetor);

public sealed record AcademiaDistribuicaoAtletaDto(
    int PlayerId,
    string Nome,
    string? Posicao,
    int PositionId,
    int? Idade,
    int Overall,
    int Potencial,
    int Jogos,
    decimal? Media,
    decimal Desempenho,
    decimal Ajuste,
    decimal Nota,
    int? Ranking,
    NivelAtleta? Nivel,
    NivelAtleta? NivelFixo,
    bool Excluido,
    string? AcademiaAtual,
    Guid? AcademiaSorteadaId,
    string? AcademiaSorteada,
    int? OrdemSorteio);
