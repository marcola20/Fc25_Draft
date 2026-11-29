using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Utilities;

namespace Fc25Draft.Core.Interfaces;

public interface ILigaPublicService
{
    Task<LigaDto?> GetAtualAsync(CancellationToken ct);
    Task<LigaDto?> GetByIdAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaDto>> ListAtivasAsync(CancellationToken ct);

    /// <summary>Todas as edições (em andamento e encerradas) com o resumo do formato de cada uma.</summary>
    Task<IReadOnlyList<LigaEdicaoDto>> ListEdicoesAsync(CancellationToken ct);
    Task<IReadOnlyList<LigaClassificacaoItemDto>> GetClassificacaoAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaArtilheiroDto>> GetArtilheirosAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaArtilheiroDto>> GetAssistenciasAsync(Guid ligaId, CancellationToken ct);
    /// <summary>Clean sheets dos goleiros na competição, do que mais tem para o que menos tem.</summary>
    Task<IReadOnlyList<LigaCleanSheetDto>> GetCleanSheetsAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaCartaoEstatDto>> GetCartoesEstatAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaKnockoutJogoDto>> GetKnockoutAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaRodadaComPartidasDto>> GetRodadasComPartidasAsync(Guid ligaId, CancellationToken ct);

    /// <summary>
    /// Jogos da Liga fora das rodadas normais, que não entram na tabela: mini liga e jogo decisivo do
    /// título e playoff de acesso (guardado na Série A; a Série B da mesma temporada mostra o mesmo jogo).
    /// </summary>
    Task<IReadOnlyList<LigaRodadaComPartidasDto>> GetJogosExtrasAsync(Guid ligaId, CancellationToken ct);

    /// <summary>Seleção de cada rodada da competição (a formação que soma mais nota do PES), pela RodadaId.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<SelecaoRodadaJogadorDto>>> GetSelecoesDasRodadasAsync(Guid ligaId, CancellationToken ct);

    /// <summary>Média das notas do PES de cada jogador na competição, da maior para a menor.</summary>
    Task<IReadOnlyList<NotaMediaJogadorDto>> GetMediasNotasAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaGrupoTimeDto>> GetGruposAsync(Guid ligaId, CancellationToken ct);
    Task<IReadOnlyList<LigaEventoDto>> GetEventosPartidaAsync(Guid partidaId, CancellationToken ct);

    /// <summary>Gols (inclusive contra) de todas as partidas de uma rodada, em ordem de minuto.</summary>
    Task<IReadOnlyList<LigaEventoDto>> GetGolsRodadaAsync(Guid rodadaId, CancellationToken ct);
    Task<PartidaEscalacoesDto?> GetEscalacoesPartidaAsync(Guid partidaId, CancellationToken ct);

    /// <summary>Dados do telão de um jogo: times, competição e o vídeo do YouTube.</summary>
    Task<TelaoJogoDto?> GetTelaoJogoAsync(Guid partidaId, CancellationToken ct);
    /// <summary>Gols e assistências por jogador, de todas as competições ou só das de uma temporada.</summary>
    Task<IReadOnlyList<HistoricoArtilheiroDto>> GetHistoricoArtilheirosAsync(int? temporada, CancellationToken ct);
    Task<HistoricoArtilheiroDto?> GetHistoricoArtilheiroDetalheAsync(int jogadorId, CancellationToken ct);
    Task<IReadOnlyList<HistoricoGoleiroDto>> GetHistoricoGoleirosAsync(int? temporada, CancellationToken ct);

    /// <summary>Temporadas que já têm competição, da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<int>> GetTemporadasAsync(CancellationToken ct);
    Task<MomentosDosGolsDto> GetMomentosDosGolsAsync(Guid ligaId, CancellationToken ct);

    /// <summary>Duplas de gol de uma competição, ou de todas (ligaId nulo); temporada restringe às dela.</summary>
    Task<IReadOnlyList<DuplaDto>> GetDuplasAsync(Guid? ligaId, int? temporada, CancellationToken ct);

    /// <summary>Jogadores e os times contra quem marcaram, em todas as competições ou só nas de uma temporada.</summary>
    Task<IReadOnlyList<CarrascoDto>> GetCarrascosAsync(int? temporada, CancellationToken ct);

    /// <summary>Histórico de gols/assistências dos jogadores enquanto defenderam este time (inclui quem já saiu).</summary>
    Task<TimeHistoricoDto?> GetHistoricoTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Trajetória do time por temporada: divisão, posição, títulos, acessos e rebaixamentos.</summary>
    Task<IReadOnlyList<TimeTrajetoriaDto>> GetTrajetoriaTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Copas e Supercopas encerradas que o time venceu, da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<TimeTituloCopaDto>> GetTitulosCopasTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Campanha do time nas competições ativas + números do elenco atual na temporada.</summary>
    Task<TimeTemporadaDto?> GetTemporadaTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Jogos do time em todas as competições: forma, sequências, recordes, próximos jogos e confrontos.</summary>
    Task<TimePerfilDto> GetPerfilTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Artilheiros de um conjunto de partidas (os jogos de um confronto), do que mais marcou.</summary>
    Task<IReadOnlyList<ArtilheiroDoConfrontoDto>> GetArtilheirosDasPartidasAsync(IReadOnlyCollection<Guid> partidaIds, CancellationToken ct);

    /// <summary>Recordes de todas as temporadas: jogos, sequências, campanhas e jogadores.</summary>
    Task<RecordesLigaDto> GetRecordesAsync(CancellationToken ct);

    /// <summary>Destaques do momento para a página inicial: líderes, melhor fase, artilheiro e maior transferência.</summary>
    Task<DestaquesDto> GetDestaquesAsync(CancellationToken ct);

    /// <summary>Plantão CBFV: notícias geradas de jogos, gols, títulos e transferências, da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<PlantaoNoticiaDto>> GetPlantaoAsync(CancellationToken ct);

    /// <summary>Chegadas e saídas do time, com o que gastou e recebeu.</summary>
    Task<TimeTransferenciasDto> GetTransferenciasTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Suspensões (3 amarelos ou vermelho) e pendurados da competição; nulo fora de Liga e Copa.</summary>
    Task<DisciplinaDto?> GetDisciplinaAsync(Guid ligaId, CancellationToken ct);

    /// <summary>Extrato do caixa do time: cada entrada e saída, com o saldo depois de cada uma.</summary>
    Task<ExtratoTimeDto?> GetExtratoTimeAsync(Guid timeId, CancellationToken ct);

    /// <summary>Carreira do jogador: números por competição e time, títulos e trajetória (draft e transferências).</summary>
    Task<JogadorCarreiraDto?> GetCarreiraJogadorAsync(int jogadorId, CancellationToken ct);

    /// <summary>
    /// Ranking de Clubes de todas as temporadas, calculado na hora a partir dos jogos já
    /// encerrados (inclusive os da temporada em andamento), títulos, finais, semis e posições.
    /// </summary>
    Task<IReadOnlyList<RankingClubeDto>> GetRankingClubesAsync(CancellationToken ct);

    /// <summary>
    /// Power Ranking dos times com elenco: força do XI, rating Elo de todos os jogos e forma recente,
    /// com a variação de posição desde o dia de jogos anterior.
    /// </summary>
    Task<PowerRankingDto> GetPowerRankingAsync(CancellationToken ct);

    /// <summary>
    /// Calendário da temporada mais recente como está marcado: a conta a partir da abertura, com a
    /// data gravada nas rodadas que já têm uma. Datas vazias se a abertura ainda não foi definida.
    /// </summary>
    Task<CalendarioTemporadaDto?> GetCalendarioAtualAsync(CancellationToken ct);
}
