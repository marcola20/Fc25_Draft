using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Options;
using Fc25Draft.Infra.Repositories;
using Fc25Draft.Infra.Services;
using Fc25Draft.Web.Hubs;
using Fc25Draft.Web.Options;
using Fc25Draft.Web.Security;
using Fc25Draft.Web.Services;

namespace Fc25Draft.Web.Extensions.DI
{
    public static class CoreDI
    {
        public static IServiceCollection AddCoreServices(this IServiceCollection services, IConfiguration cfg)
        {
            // Options
            services.Configure<AppOptions>(cfg.GetSection(AppOptions.SectionName));
            services.Configure<SecurityOptions>(cfg.GetSection(SecurityOptions.SectionName));
            services.Configure<MarketOptions>(cfg.GetSection(MarketOptions.SectionName));
            services.Configure<EconomiaOptions>(cfg.GetSection(EconomiaOptions.SectionName));
            services.Configure<PushOptions>(cfg.GetSection(PushOptions.SectionName));
            services.Configure<ChatOptions>(cfg.GetSection(ChatOptions.SectionName));

            // Core/Infra
            // AddComConexaoPropria: serviços usados direto pelas páginas, cada um com a sua conexão
            // (ver InfraDI). Os que dividem transação com outro serviço continuam AddScoped.
            services.AddScoped<DraftService>();
            services.AddScoped<DraftStateService>();
            services.AddScoped<DraftExpansaoService>();
            services.AddScoped<DraftAutoPickService>();
            services.AddSingleton<DraftAvisoTempoEsgotado>();
            services.AddHostedService<DraftRelogioService>();
            services.AddHostedService<PropostasExpiradasService>();
            services.AddHostedService<AcademiaLeiloesRelogioService>();
            services.AddHostedService<NotificacoesService>();
            services.AddHostedService<PacotesDoAlbumService>();
            services.AddScoped<DraftAdminService>();
            services.AddComConexaoPropria<ITeamService, TeamService>();
            services.AddComConexaoPropria<IBuscaService, BuscaService>();
            services.AddScoped<IPlayerService, PlayerService>();
            services.AddScoped<IBasePesService, BasePesService>();
            services.AddComConexaoPropria<ISincronizacaoPesService, SincronizacaoPesService>();
            services.AddComConexaoPropria<IPositionService, PositionService>();
            services.AddComConexaoPropria<IParticipacaoService, ParticipacaoService>();
            services.AddComConexaoPropria<IPedidoDeSaidaService, PedidoDeSaidaService>();
            services.AddComConexaoPropria<IPapelNoElencoService, PapelNoElencoService>();
            services.AddComConexaoPropria<ITreinoService, TreinoService>();
            services.AddComConexaoPropria<ICamisasService, CamisasService>();
            services.AddComConexaoPropria<ICatalogoEscalacaoService, CatalogoEscalacaoService>();
            services.AddComConexaoPropria<IAbasEscondidasService, AbasEscondidasService>();
            services.AddComConexaoPropria<IMedicoesNavegadorService, MedicoesNavegadorService>();
            services.AddSingleton<AbasEscondidas>();
            services.AddComConexaoPropria<IComissaoService, ComissaoService>();
            services.AddComConexaoPropria<IPicksDoDraftService, PicksDoDraftService>();
            services.AddComConexaoPropria<ISobeEDesceService, SobeEDesceService>();
            services.AddComConexaoPropria<IValorDoJogadorService, ValorDoJogadorService>();
            services.AddScoped<IPricingService, PricingService>();
            services.AddTambemComConexaoPropria<IPricingService, PricingService>();
            services.AddComConexaoPropria<IPricingConfigService, PricingConfigService>();
            services.AddComConexaoPropria<ITransferConfigService, TransferConfigService>();
            services.AddComConexaoPropria<IEvolucaoVendaRapidaService, EvolucaoVendaRapidaService>();
            services.AddScoped<IMarketCycleGenerator, MarketCycleGenerator>();
            services.AddScoped<IMarketCycleAdminService, MarketCycleAdminService>();
            services.AddScoped<IMarketCycleService, MarketCycleService>();
            services.AddScoped<IMarketItemGenerationService, MarketItemGenerationService>();
            services.AddScoped<IMarketService, MarketService>();
            services.AddScoped<IAuctionSettlementService, AuctionSettlementService>();
            services.AddScoped<ITransactionLogService, TransactionLogService>();
            services.AddScoped<IMarketItemPublicationService, MarketItemPublicationService>();
            services.AddScoped<IMarketItemsQueryService, MarketItemsQueryService>();
            services.AddScoped<IBudgetService, BudgetService>();
            services.AddScoped<AdminTransferService>();
            services.AddScoped<ITransfersQueryService, TransfersQueryService>();
            services.AddScoped<ITransferHistoryService, TransferHistoryService>();
            services.AddScoped<ITeamQuickSellService, TeamQuickSellService>();
            services.AddScoped<ITeamLineupService, TeamLineupService>();
            services.AddScoped<ITransferOfferService, TransferOfferService>();
            services.AddTambemComConexaoPropria<ITransferOfferService, TransferOfferService>();
            services.AddComConexaoPropria<IEmprestimoService, EmprestimoService>();
            services.AddScoped<ILigaAdminService, LigaAdminService>();
            // Divide o DbContext (e a transação) com o LigaAdminService para recalcular a classificação.
            services.AddScoped<IResultadoPesService, ResultadoPesService>();
            services.AddComConexaoPropria<ITravaEscalacaoService, TravaEscalacaoService>();
            services.AddScoped<ILigaBaseService, LigaBaseService>();
            services.AddTambemComConexaoPropria<ILigaBaseService, LigaBaseService>();
            services.AddComConexaoPropria<ILigaPublicService, LigaPublicService>();
            services.AddComConexaoPropria<ITermometroMercadoService, TermometroMercadoService>();
            services.AddComConexaoPropria<IMinhaAreaService, MinhaAreaService>();
            services.AddComConexaoPropria<IAvisosService, AvisosService>();
            services.AddComConexaoPropria<IAdminLogService, AdminLogService>();
            services.AddComConexaoPropria<IPushService, PushService>();
            services.AddComConexaoPropria<IFotosJogadoresService, FotosJogadoresService>();
            services.AddComConexaoPropria<IJogadorHistoricoService, JogadorHistoricoService>();
            services.AddComConexaoPropria<IJogosAnotadosService, JogosAnotadosService>();
            services.AddComConexaoPropria<IEstatisticasPesService, EstatisticasPesService>();
            services.AddScoped<IPartidasDoTimeService, PartidasDoTimeService>();
            services.AddComConexaoPropria<IRetrospectivaService, RetrospectivaService>();
            services.AddComConexaoPropria<IPreviaService, PreviaService>();
            services.AddComConexaoPropria<IValorElencoService, ValorElencoService>();
            services.AddComConexaoPropria<ICalendarioService, CalendarioService>();
            services.AddScoped<ILigaTemporadaService, LigaTemporadaService>();
            services.AddComConexaoPropria<IPremiacaoService, PremiacaoService>();
            services.AddComConexaoPropria<IDiretoriaService, DiretoriaService>();
            services.AddComConexaoPropria<IIdadesService, IdadesService>();
            services.AddComConexaoPropria<IEvolucaoTemporadaService, EvolucaoTemporadaService>();
            services.AddComConexaoPropria<IAposentadoriaService, AposentadoriaService>();
            services.AddComConexaoPropria<IRegulamentoService, RegulamentoService>();
            services.AddComConexaoPropria<IAnuncioService, AnuncioService>();
            services.AddComConexaoPropria<IAssociacaoService, AssociacaoService>();
            services.AddComConexaoPropria<IHallOfFameService, HallOfFameService>();
            services.AddComConexaoPropria<ITreinadorService, TreinadorService>();
            services.AddComConexaoPropria<IAdministradorService, AdministradorService>();
            services.AddComConexaoPropria<IBolaoService, BolaoService>();
            services.AddComConexaoPropria<IClassicoService, ClassicoService>();
            services.AddComConexaoPropria<IColetivaService, ColetivaService>();
            services.AddComConexaoPropria<IAcademiaService, AcademiaService>();
            services.AddComConexaoPropria<IAcademiaDesenvolvimentoService, AcademiaDesenvolvimentoService>();
            services.AddComConexaoPropria<IAcademiaGestaoService, AcademiaGestaoService>();
            services.AddComConexaoPropria<IAcademiaNegociosService, AcademiaNegociosService>();
            services.AddComConexaoPropria<IAcademiaDistribuicaoService, AcademiaDistribuicaoService>();
            services.AddComConexaoPropria<IIdoloService, IdoloService>();
            services.AddComConexaoPropria<IPremiosService, PremiosService>();
            services.AddComConexaoPropria<IPremiosEstatisticaService, PremiosEstatisticaService>();
            services.AddComConexaoPropria<IResumoRodadaService, ResumoRodadaService>();
            services.AddComConexaoPropria<IPartidaChatService, PartidaChatService>();
            services.AddComConexaoPropria<IPartidaReacaoService, PartidaReacaoService>();
            services.AddComConexaoPropria<IMosaicoService, MosaicoService>();
            services.AddComConexaoPropria<IAlbumService, AlbumService>();
            services.AddComConexaoPropria<IPerfilTreinadorService, PerfilTreinadorService>();

            // Chat de dúvidas: o Gemini é um só (guarda a pausa do limite); a base se confere sozinha.
            services.AddSingleton<Fc25Draft.Infra.Services.Chat.GeminiCliente>();
            services.AddSingleton<IChatTextosDoSite, ChatTextosDoSite>();
            services.AddComConexaoPropria<IChatDuvidasService, Fc25Draft.Infra.Services.Chat.ChatDuvidasService>();
            services.AddComConexaoPropria<IChatBaseService, Fc25Draft.Infra.Services.Chat.ChatBaseService>();
            services.AddHostedService<ChatBaseRelogio>();
            services.AddScoped<IDraftWishlistService, DraftWishlistService>();
            services.AddSingleton<LotteryStateService>();
            services.AddSingleton<CopaSorteioAoVivoService>();
            services.AddSingleton<AcademiaSorteioAoVivoService>();
            services.AddSingleton<TelaoJogoAoVivoService>();
            services.AddSingleton<MarketUpdateService>();
            services.AddSingleton<IMarketBroadcaster>(sp => sp.GetRequiredService<MarketUpdateService>());

            // Web layer
            services.AddScoped<AdminAuthService>();
            services.AddScoped<OrigemDoCliente>();
            services.AddScoped<PreviaDosLinks>();
            services.AddSingleton<Fc25Draft.Web.Security.LimiteDeTentativas>();
            services.AddScoped<ApiClientFactory>();
            services.AddSingleton<EnderecoInterno>();
            services.AddScoped<PlayersApiClient>();
            services.AddScoped<DraftAdminApiClient>();
            services.AddScoped<TeamsApiClient>();
            services.AddScoped<LineupsApiClient>();
            services.AddScoped<AdminLineupsApiClient>();
            services.AddScoped<AdminTransfersApiClient>();
            services.AddScoped<BudgetsApiClient>();
            services.AddScoped<MarketApiClient>();
            services.AddScoped<MarketClient>();
            services.AddScoped<TransfersClient>();
            services.AddScoped<TransferOffersApiClient>();
            services.AddScoped<TreinoApiClient>();
            services.AddScoped<DraftWishlistApiClient>();
            services.AddScoped<MarketCycleClient>();
            services.AddScoped<IMarketItemGenerationClient, MarketItemGenerationClient>();
            services.AddScoped<MarketHubClient>();
            services.AddScoped<TeamAccessService>();
            services.AddScoped<ToastService>();
            services.AddSingleton<EscudoService>();
            services.AddScoped<LayoutNavigationService>();
            services.AddScoped<LayoutState>();
            services.AddScoped<AbasService>();
            services.AddScoped<UltimaLigaVista>();

            services.AddHttpClient();
            services.AddSignalR();

            return services;
        }
    }
}
