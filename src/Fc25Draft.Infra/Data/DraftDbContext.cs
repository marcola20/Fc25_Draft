using Fc25Draft.Core.Entities;
using Fc25Draft.Infra.Services;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Data;

public class DraftDbContext : DbContext
{
    public DraftDbContext(DbContextOptions<DraftDbContext> options) : base(options)
    {
        // Avisos novos gravados: as telas abertas desses times atualizam o sino na hora.
        SavedChanges += (_, e) =>
        {
            if (e.EntitiesSavedCount > 0) DadosGravados?.Invoke();
            if (TimesComAvisoNovo.Count == 0) return;
            var times = TimesComAvisoNovo.ToArray();
            TimesComAvisoNovo.Clear();
            AvisosGravados?.Invoke(times);
        };
        SaveChangesFailed += (_, _) => TimesComAvisoNovo.Clear();
    }

    /// <summary>Times que ganharam aviso desde o último SaveChanges deste contexto.</summary>
    internal HashSet<Guid> TimesComAvisoNovo { get; } = new();

    /// <summary>Disparado depois de gravar avisos, com os times que os receberam.</summary>
    public static event Action<IReadOnlyCollection<Guid>>? AvisosGravados;

    /// <summary>
    /// Disparado depois de qualquer gravação que mudou algo. Telas que ficam abertas só lendo (a Central CBFV)
    /// usam para se atualizar; quem assina não pode demorar nem lançar exceção, porque roda dentro do save.
    /// </summary>
    public static event Action? DadosGravados;

    // No mesmo save: quem sai do elenco sai das escalações do time (EscalacoesDeQuemSaiu) e a competição
    // encerrada com campeão entra no Hall da Fama (HallDaFamaAutomatico).
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await EscalacoesDeQuemSaiu.TirarAsync(this, cancellationToken);
        await HallDaFamaAutomatico.AtualizarAsync(this, cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EscalacoesDeQuemSaiu.TirarAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        HallDaFamaAutomatico.AtualizarAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<PlayerAtributos> PlayerAtributos => Set<PlayerAtributos>();
    public DbSet<EvolucaoPes> EvolucoesPes => Set<EvolucaoPes>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Draft> Drafts => Set<Draft>();
    public DbSet<DraftRound> DraftRounds => Set<DraftRound>();
    public DbSet<DraftPick> DraftPicks => Set<DraftPick>();
    public DbSet<DraftProtecao> DraftProtecoes => Set<DraftProtecao>();
    public DbSet<DraftAutoPick> DraftAutoPicks => Set<DraftAutoPick>();
    public DbSet<DraftAutoPickRodada> DraftAutoPickRodadas => Set<DraftAutoPickRodada>();
    public DbSet<DraftAutoPickItem> DraftAutoPickItens => Set<DraftAutoPickItem>();
    public DbSet<DraftPlanejadoRodada> DraftPlanejadoRodadas => Set<DraftPlanejadoRodada>();
    public DbSet<DraftAutoPickPrevia> DraftAutoPickPrevias => Set<DraftAutoPickPrevia>();
    public DbSet<DraftAutoPickPreviaRodada> DraftAutoPickPreviaRodadas => Set<DraftAutoPickPreviaRodada>();
    public DbSet<DraftAutoPickPreviaItem> DraftAutoPickPreviaItens => Set<DraftAutoPickPreviaItem>();
    public DbSet<TeamObservacao> TeamObservacoes => Set<TeamObservacao>();
    public DbSet<LigaCopaPote> LigaCopaPotes => Set<LigaCopaPote>();
    public DbSet<Premiacao> Premiacoes => Set<Premiacao>();
    public DbSet<Treinador> Treinadores => Set<Treinador>();
    public DbSet<PerfilTreinador> PerfisTreinadores => Set<PerfilTreinador>();
    public DbSet<TreinadorPassagem> TreinadorPassagens => Set<TreinadorPassagem>();
    public DbSet<BolaoPalpite> BolaoPalpites => Set<BolaoPalpite>();
    public DbSet<BolaoPremio> BolaoPremios => Set<BolaoPremio>();
    public DbSet<Rivalidade> Rivalidades => Set<Rivalidade>();
    public DbSet<Idolo> Idolos => Set<Idolo>();
    public DbSet<ClassicoPremio> ClassicoPremios => Set<ClassicoPremio>();
    public DbSet<ColetivaConfig> ColetivaConfigs => Set<ColetivaConfig>();
    public DbSet<ColetivaPergunta> ColetivaPerguntas => Set<ColetivaPergunta>();
    public DbSet<Coletiva> Coletivas => Set<Coletiva>();
    public DbSet<ColetivaItem> ColetivaItens => Set<ColetivaItem>();
    public DbSet<ColetivaVoto> ColetivaVotos => Set<ColetivaVoto>();
    public DbSet<ColetivaFrase> ColetivaFrases => Set<ColetivaFrase>();
    public DbSet<TreinoSemanal> TreinosSemanais => Set<TreinoSemanal>();
    public DbSet<Apadrinhamento> Apadrinhamentos => Set<Apadrinhamento>();
    public DbSet<ComissaoContrato> ComissaoContratos => Set<ComissaoContrato>();
    public DbSet<PickDoDraft> PicksDoDraft => Set<PickDoDraft>();
    public DbSet<TransferOfferPick> TransferOfferPicks => Set<TransferOfferPick>();
    public DbSet<DireitoDeRecompra> DireitosDeRecompra => Set<DireitoDeRecompra>();
    public DbSet<VotacaoPremios> VotacoesPremios => Set<VotacaoPremios>();
    public DbSet<PremioCandidato> PremiosCandidatos => Set<PremioCandidato>();
    public DbSet<PremioVoto> PremiosVotos => Set<PremioVoto>();
    public DbSet<PremioEstatistica> PremiosEstatistica => Set<PremioEstatistica>();
    public DbSet<Regulamento> Regulamentos => Set<Regulamento>();
    public DbSet<CatalogoEscalacaoSalvo> CatalogoEscalacao => Set<CatalogoEscalacaoSalvo>();
    public DbSet<AbaEscondida> AbasEscondidas => Set<AbaEscondida>();
    public DbSet<MedicaoNavegador> MedicoesNavegador => Set<MedicaoNavegador>();
    public DbSet<Anuncio> Anuncios => Set<Anuncio>();
    public DbSet<ChatTrecho> ChatTrechos => Set<ChatTrecho>();
    public DbSet<ChatResposta> ChatRespostas => Set<ChatResposta>();
    public DbSet<ChatPergunta> ChatPerguntas => Set<ChatPergunta>();
    public DbSet<EleicaoAssociacao> AssociacaoEleicoes => Set<EleicaoAssociacao>();
    public DbSet<ChapaAssociacao> AssociacaoChapas => Set<ChapaAssociacao>();
    public DbSet<ChapaMembro> AssociacaoChapaMembros => Set<ChapaMembro>();
    public DbSet<EleicaoEleitor> AssociacaoEleitores => Set<EleicaoEleitor>();
    public DbSet<EleicaoVoto> AssociacaoVotos => Set<EleicaoVoto>();
    public DbSet<AberturaTemporada> AberturasTemporada => Set<AberturaTemporada>();
    public DbSet<PremiacaoItem> PremiacaoItens => Set<PremiacaoItem>();
    public DbSet<PremiacaoPagamento> PremiacaoPagamentos => Set<PremiacaoPagamento>();
    public DbSet<MetaDiretoria> MetasDiretoria => Set<MetaDiretoria>();
    public DbSet<DiretoriaPagamento> DiretoriaPagamentos => Set<DiretoriaPagamento>();
    public DbSet<PedidoDemissao> PedidosDemissao => Set<PedidoDemissao>();
    public DbSet<EnvelhecimentoTemporada> EnvelhecimentosTemporada => Set<EnvelhecimentoTemporada>();
    public DbSet<EvolucaoDaTemporada> EvolucoesDaTemporada => Set<EvolucaoDaTemporada>();
    public DbSet<VariacaoDaTemporada> VariacoesDaTemporada => Set<VariacaoDaTemporada>();
    public DbSet<TeamRoster> TeamRosters => Set<TeamRoster>();
    public DbSet<TeamLineup> TeamLineups => Set<TeamLineup>();
    public DbSet<TeamLineupSlot> TeamLineupSlots => Set<TeamLineupSlot>();
    public DbSet<TeamLineupOffensiveInstructions> TeamLineupOffensiveInstructions => Set<TeamLineupOffensiveInstructions>();
    public DbSet<TeamLineupDefensiveInstructions> TeamLineupDefensiveInstructions => Set<TeamLineupDefensiveInstructions>();
    public DbSet<TeamLineupAdvancedInstructions> TeamLineupAdvancedInstructions => Set<TeamLineupAdvancedInstructions>();
    public DbSet<AdminActionsLog> AdminActionsLogs => Set<AdminActionsLog>();
    public DbSet<MarketCycle> MarketCycles => Set<MarketCycle>();
    public DbSet<MarketItem> MarketItems => Set<MarketItem>();
    public DbSet<MarketBid> MarketBids => Set<MarketBid>();
    public DbSet<MarketTransaction> MarketTransactions => Set<MarketTransaction>();
    public DbSet<TransferHistory> TransferHistories => Set<TransferHistory>();
    public DbSet<BudgetLedger> BudgetLedgers => Set<BudgetLedger>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<TransferOffer> TransferOffers => Set<TransferOffer>();
    public DbSet<TransferOfferPlayer> TransferOfferPlayers => Set<TransferOfferPlayer>();
    public DbSet<Emprestimo> Emprestimos => Set<Emprestimo>();
    public DbSet<AdminToken> AdminTokens => Set<AdminToken>();

    public DbSet<Liga> Ligas => Set<Liga>();
    public DbSet<LigaRodada> LigaRodadas => Set<LigaRodada>();
    public DbSet<LigaPartida> LigaPartidas => Set<LigaPartida>();
    public DbSet<LigaEventoPartida> LigaEventos => Set<LigaEventoPartida>();
    public DbSet<LigaEscalacaoPartida> LigaEscalacoes => Set<LigaEscalacaoPartida>();
    public DbSet<LigaPartidaImportacao> LigaPartidaImportacoes => Set<LigaPartidaImportacao>();
    public DbSet<LigaNotaJogador> LigaNotasJogadores => Set<LigaNotaJogador>();
    public DbSet<LigaEstatisticaJogador> LigaEstatisticasJogadores => Set<LigaEstatisticaJogador>();
    public DbSet<LigaGoleiroPartida> LigaGoleirosPartida => Set<LigaGoleiroPartida>();
    public DbSet<JogosAnotados> JogosAnotados => Set<JogosAnotados>();
    public DbSet<ResultadoPesPendente> ResultadosPesPendentes => Set<ResultadoPesPendente>();
    public DbSet<ResultadoPesConfig> ResultadosPesConfig => Set<ResultadoPesConfig>();
    public DbSet<EscalacaoTravada> EscalacoesTravadas => Set<EscalacaoTravada>();
    public DbSet<AvisoTime> AvisosTimes => Set<AvisoTime>();
    public DbSet<ClausulaRevenda> ClausulasRevenda => Set<ClausulaRevenda>();
    public DbSet<InscricaoPush> InscricoesPush => Set<InscricaoPush>();
    public DbSet<ChavePush> ChavesPush => Set<ChavePush>();
    public DbSet<NotificacaoEnviada> NotificacoesEnviadas => Set<NotificacaoEnviada>();
    public DbSet<FotoJogador> FotosJogadores => Set<FotoJogador>();
    public DbSet<PedidoArte> PedidosArte => Set<PedidoArte>();
    public DbSet<ArtesConfig> ArtesConfig => Set<ArtesConfig>();
    public DbSet<PartidaChatMensagem> PartidaChatMensagens => Set<PartidaChatMensagem>();
    public DbSet<PartidaReacao> PartidaReacoes => Set<PartidaReacao>();
    public DbSet<Mosaico> Mosaicos => Set<Mosaico>();
    public DbSet<MosaicoRodada> MosaicoRodadas => Set<MosaicoRodada>();
    public DbSet<MosaicoReacao> MosaicoReacoes => Set<MosaicoReacao>();
    public DbSet<LigaClassificacao> LigaClassificacoes => Set<LigaClassificacao>();
    public DbSet<LigaPunicao> LigaPunicoes => Set<LigaPunicao>();
    public DbSet<LigaKnockoutJogo> LigaKnockoutJogos => Set<LigaKnockoutJogo>();
    public DbSet<LigaLoteria> LigaLoterias => Set<LigaLoteria>();
    public DbSet<LigaLoteriaPick> LigaLoteriaPicks => Set<LigaLoteriaPick>();
    public DbSet<LigaGrupoTime> LigaGruposTimes => Set<LigaGrupoTime>();
    public DbSet<LigaTime> LigaTimes => Set<LigaTime>();
    public DbSet<LigaBaseJogador> LigaBaseJogadores => Set<LigaBaseJogador>();

    public DbSet<Academia> Academias => Set<Academia>();
    public DbSet<AcademiaConcessao> AcademiaConcessoes => Set<AcademiaConcessao>();
    public DbSet<AcademiaLeilao> AcademiaLeiloes => Set<AcademiaLeilao>();
    public DbSet<AcademiaLance> AcademiaLances => Set<AcademiaLance>();
    public DbSet<AcademiaVinculo> AcademiaVinculos => Set<AcademiaVinculo>();
    public DbSet<AcademiaCessao> AcademiaCessoes => Set<AcademiaCessao>();
    public DbSet<AcademiaProtecao> AcademiaProtecoes => Set<AcademiaProtecao>();
    public DbSet<AcademiaCompraFacilitada> AcademiaComprasFacilitadas => Set<AcademiaCompraFacilitada>();
    public DbSet<AcademiaProposta> AcademiaPropostas => Set<AcademiaProposta>();
    public DbSet<AcademiaEgresso> AcademiaEgressos => Set<AcademiaEgresso>();
    public DbSet<AcademiaInfluencia> AcademiaInfluencias => Set<AcademiaInfluencia>();
    public DbSet<AcademiaMovimento> AcademiaMovimentos => Set<AcademiaMovimento>();
    public DbSet<AcademiaCobranca> AcademiaCobrancas => Set<AcademiaCobranca>();
    public DbSet<AcademiaDepartamento> AcademiaDepartamentos => Set<AcademiaDepartamento>();
    public DbSet<AcademiaPotencial> AcademiaPotenciais => Set<AcademiaPotencial>();
    public DbSet<AcademiaPdAtleta> AcademiaPdAtletas => Set<AcademiaPdAtleta>();
    public DbSet<AcademiaPdLancamento> AcademiaPdLancamentos => Set<AcademiaPdLancamento>();
    public DbSet<AcademiaPdFechamento> AcademiaPdFechamentos => Set<AcademiaPdFechamento>();
    public DbSet<AcademiaPdPrazo> AcademiaPdPrazos => Set<AcademiaPdPrazo>();
    public DbSet<AcademiaReputacao> AcademiaReputacoes => Set<AcademiaReputacao>();
    public DbSet<AcademiaScoutRelatorio> AcademiaScoutRelatorios => Set<AcademiaScoutRelatorio>();
    public DbSet<AcademiaIndicacao> AcademiaIndicacoes => Set<AcademiaIndicacao>();
    public DbSet<AcademiaPremiacao> AcademiaPremiacoes => Set<AcademiaPremiacao>();
    public DbSet<AcademiaDistribuicao> AcademiaDistribuicoes => Set<AcademiaDistribuicao>();
    public DbSet<AcademiaDistribuicaoCota> AcademiaDistribuicaoCotas => Set<AcademiaDistribuicaoCota>();
    public DbSet<AcademiaDistribuicaoAtleta> AcademiaDistribuicaoAtletas => Set<AcademiaDistribuicaoAtleta>();

    public DbSet<PricingConfig> PricingConfigs => Set<PricingConfig>();
    public DbSet<TransferConfig> TransferConfigs => Set<TransferConfig>();

    public DbSet<HallOfFameEntry> HallOfFame => Set<HallOfFameEntry>();

    public DbSet<DraftWishlistEdicao> DraftWishlistEdicoes => Set<DraftWishlistEdicao>();
    public DbSet<DraftWishlistEntry> DraftWishlistEntries => Set<DraftWishlistEntry>();

    public DbSet<Album> Albuns => Set<Album>();
    public DbSet<Figurinha> Figurinhas => Set<Figurinha>();
    public DbSet<FigurinhaArte> FigurinhasArtes => Set<FigurinhaArte>();
    public DbSet<FigurinhaDoTreinador> FigurinhasDosTreinadores => Set<FigurinhaDoTreinador>();
    public DbSet<PacoteGanho> PacotesGanhos => Set<PacoteGanho>();
    public DbSet<AlbumConquista> AlbumConquistas => Set<AlbumConquista>();
    public DbSet<TrocaFigurinhas> TrocasFigurinhas => Set<TrocaFigurinhas>();
    public DbSet<TrocaFigurinhaItem> TrocasFigurinhasItens => Set<TrocaFigurinhaItem>();
    public DbSet<EvolucaoVendaRapida> EvolucoesVendaRapida => Set<EvolucaoVendaRapida>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.HasPostgresExtension("unaccent");
        mb.ApplyConfigurationsFromAssembly(typeof(DraftDbContext).Assembly);
    }
}
