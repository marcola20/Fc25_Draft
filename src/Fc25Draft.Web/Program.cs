using Fc25Draft.Core.Interfaces;
using Fc25Draft.Infra.Data;
using Fc25Draft.Web.Endpoints.Market;
using Fc25Draft.Web.Extensions.Endpoints;
using Fc25Draft.Web.Extensions;
using Fc25Draft.Web.Extensions.DI;
using Fc25Draft.Web.Hubs;
using Fc25Draft.Web.Security;
using Fc25Draft.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Blazored.Toast;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddInfra(builder.Configuration, builder.Environment)
    .AddCoreServices(builder.Configuration)
    .AddMarketHistoryFeature()
    .AddArtesFeature();

builder.Services
    .AddAuthentication(opts => {
        opts.DefaultAuthenticateScheme = AdminTokenAuthenticationHandler.SchemeName;
        opts.DefaultChallengeScheme = AdminTokenAuthenticationHandler.SchemeName;
    })
    .AddScheme<AuthenticationSchemeOptions, AdminTokenAuthenticationHandler>(
        AdminTokenAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("AdminOnly", p => p.RequireRole("Admin"));
    o.AdicionarPoliticasPorArea();
});
// A API de dados do time (/api/meu-time/...) pode ser chamada de um app do treinador em outro endereço.
builder.Services.AddCors(o => o.AddPolicy(MeuTimeEndpoints.PoliticaCors, p => p
    .AllowAnyOrigin()
    .WithMethods("GET")
    .WithHeaders("Authorization", "X-Team-Token")));
builder.Services.AddRazorPages();
// A foto que sobe (jogador e perfil do treinador, até 300 KB) chega pela conexão do Blazor, que por padrão
// recusa mensagem acima de 32 KB.
builder.Services.AddServerSideBlazor(o => o.DetailedErrors = builder.Environment.IsDevelopment())
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 512 * 1024);
builder.Services.AddBlazoredToast();
// O Render cobra o tráfego de saída que passa de 5 GB no mês: páginas, CSS, JS e JSON saem comprimidos.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["image/svg+xml", "application/manifest+json"]);
});
// O padrão (Fastest) deixava o CSS do caminho crítico ~40% maior (bootstrap 48 KB contra 31 KB). Optimal custa
// poucos ms por arquivo, e o CSS/JS versionado (?v=) fica no cache do navegador, então quase nunca é refeito.
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.AddSingleton<IIdempotencyStore, PostgresIdempotencyStore>();
// O /medicao (velocidade medida no navegador) é público: no máximo 30 lotes por minuto de cada IP.
builder.Services.AddRateLimiter(o => MedicaoEndpoints.ConfigurarLimite(o));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DraftDbContext>();
    await db.Database.MigrateAsync();

    // Correção de uma vez só: 5 pontos do treino do Dybala, de Aceleração para Contato Físico.
    try
    {
        if (await Fc25Draft.Infra.Services.AjusteTreinoDybala.AplicarAsync(db))
            app.Logger.LogInformation("Treino do Dybala ajustado: 5 pontos de Aceleração para Contato Físico");
    }
    catch (Exception ex)
    {
        db.ChangeTracker.Clear();
        app.Logger.LogError(ex, "Falha ao ajustar o treino do Dybala; tenta de novo na próxima subida");
    }

    // Formações e posições da escalação editadas em /admin/formacoes (sem nada salvo, vale o catálogo de fábrica).
    try
    {
        await scope.ServiceProvider.GetRequiredService<ICatalogoEscalacaoService>().CarregarAsync(CancellationToken.None);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao carregar o catálogo da escalação; seguindo com o de fábrica");
    }

    // Itens do menu escondidos em /admin/abas.
    try
    {
        var escondidas = await scope.ServiceProvider.GetRequiredService<IAbasEscondidasService>().ListarAsync(CancellationToken.None);
        app.Services.GetRequiredService<AbasEscondidas>().Usar(escondidas);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao carregar as abas escondidas; o menu aparece inteiro");
    }

    // País dos jogadores que ainda não têm (vem da nacionalidade na base do PES).
    try
    {
        await scope.ServiceProvider.GetRequiredService<IBasePesService>().PreencherPaisesAsync(CancellationToken.None);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao preencher o país dos jogadores");
    }

    // Notas do PES das importações que ainda não têm notas gravadas (as feitas antes de existir a tabela).
    try
    {
        var notas = await scope.ServiceProvider.GetRequiredService<IResultadoPesService>()
            .ReprocessarNotasAsync(somenteSemNotas: true, CancellationToken.None);
        if (notas > 0)
            app.Logger.LogInformation("Notas do PES extraídas dos JSONs já importados: {Notas}", notas);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao extrair as notas dos JSONs já importados");
    }

    // Números por jogador dos JSONs já importados que ainda não estão na tabela (enviados antes de ela existir).
    try
    {
        var linhas = await scope.ServiceProvider.GetRequiredService<IResultadoPesService>()
            .ReprocessarEstatisticasAsync(somenteSemEstatisticas: true, CancellationToken.None);
        if (linhas > 0)
            app.Logger.LogInformation("Números por jogador extraídos dos JSONs já importados: {Linhas}", linhas);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao extrair os números por jogador dos JSONs já importados");
    }

    // Nota oficial = nota da liga, recalculada com os pesos atuais (NotaDaLiga) em todas as partidas com registro.
    try
    {
        var oficiais = await scope.ServiceProvider.GetRequiredService<IResultadoPesService>()
            .AtualizarNotasOficiaisAsync(CancellationToken.None);
        if (oficiais > 0)
            app.Logger.LogInformation("Notas da liga recalculadas: {Notas}", oficiais);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao recalcular as notas da liga");
    }

    // Jogos do mata-mata já definidos antes de a partida nascer agendada: ganham a partida, e o bolão os vê.
    try
    {
        var agendados = await scope.ServiceProvider.GetRequiredService<ILigaAdminService>()
            .AgendarJogosDoMataMataAsync(null, CancellationToken.None);
        if (agendados > 0)
            app.Logger.LogInformation("Jogos do mata-mata agendados para o bolão: {Jogos}", agendados);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao agendar os jogos do mata-mata");
    }

    // Cria tabelas de loteria se ainda não existirem (sem migration)
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "LigaLoterias" (
            "LoteraiaId"  uuid        NOT NULL,
            "LigaId"      uuid        NOT NULL,
            "LigaNome"    text        NOT NULL,
            "IsFinished"  boolean     NOT NULL DEFAULT false,
            "CriadoEm"   timestamptz NOT NULL,
            CONSTRAINT "PK_LigaLoterias" PRIMARY KEY ("LoteraiaId")
        );
        CREATE TABLE IF NOT EXISTS "LigaLoteriaPicks" (
            "PickId"      uuid    NOT NULL,
            "LoteraiaId"  uuid    NOT NULL,
            "Rodada"      integer NOT NULL,
            "PickNumero"  integer NOT NULL,
            "TimeId"      uuid    NOT NULL,
            "TimeNome"    text    NOT NULL,
            "Posicao"     integer NOT NULL,
            CONSTRAINT "PK_LigaLoteriaPicks"   PRIMARY KEY ("PickId"),
            CONSTRAINT "FK_LigaLoteriaPicks_LigaLoterias"
                FOREIGN KEY ("LoteraiaId") REFERENCES "LigaLoterias"("LoteraiaId") ON DELETE CASCADE
        );

        ALTER TABLE "TransferHistories" ADD COLUMN IF NOT EXISTS "CycleId" uuid NULL;

        -- Backfill CycleId para contratações via mercado (MarketAuction = 1) existentes
        UPDATE "TransferHistories" th
        SET "CycleId" = mi."CycleId"
        FROM "MarketTransactions" mt
        JOIN "MarketItems" mi ON mt."ItemId" = mi."ItemId"
        WHERE th."CycleId" IS NULL
          AND th."Type" = 1
          AND th."PlayerId" = mi."PlayerId"
          AND mt."Type" IN (3, 5);

        ALTER TABLE "Ligas" ADD COLUMN IF NOT EXISTS "Tipo" integer NOT NULL DEFAULT 0;
        ALTER TABLE "LigaClassificacoes" ADD COLUMN IF NOT EXISTS "Grupo" integer NULL;

        CREATE TABLE IF NOT EXISTS "LigaGruposTimes" (
            "Id"      uuid    NOT NULL,
            "LigaId"  uuid    NOT NULL,
            "TimeId"  uuid    NOT NULL,
            "Grupo"   integer NOT NULL,
            CONSTRAINT "PK_LigaGruposTimes" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_LigaGruposTimes_Ligas"
                FOREIGN KEY ("LigaId") REFERENCES "Ligas"("LigaId") ON DELETE CASCADE,
            CONSTRAINT "FK_LigaGruposTimes_Teams"
                FOREIGN KEY ("TimeId") REFERENCES "Teams"("TeamId") ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_LigaGruposTimes_LigaId_TimeId"
            ON "LigaGruposTimes"("LigaId", "TimeId");
        CREATE INDEX IF NOT EXISTS "IX_LigaGruposTimes_LigaId_Grupo"
            ON "LigaGruposTimes"("LigaId", "Grupo");
        """);

    // Restaura última loteria finalizada no serviço singleton
    var lotteryService = app.Services.GetRequiredService<LotteryStateService>();
    var lastLoteria = await db.LigaLoterias
        .Include(x => x.Picks)
        .Where(x => x.IsFinished)
        .OrderByDescending(x => x.CriadoEm)
        .FirstOrDefaultAsync();

    if (lastLoteria is not null)
    {
        var r1 = lastLoteria.Picks.Where(p => p.Rodada == 1).OrderBy(p => p.PickNumero).ToList();
        var r2 = lastLoteria.Picks.Where(p => p.Rodada == 2).OrderBy(p => p.PickNumero).ToList();
        var rodada = r2.Count > 0 ? 2 : 1;

        var state = new LotteryState
        {
            LigaId   = lastLoteria.LigaId,
            LigaNome = lastLoteria.LigaNome,
            Rodada   = rodada,
            IsFinished = true,
        };

        var revealed = rodada == 2 ? r2 : r1;
        state.Revealed.AddRange(revealed.Select(p =>
            new LotteryPickItem(p.PickNumero, p.TimeId, p.TimeNome, p.Posicao, p.Origem)));

        if (r1.Count > 0 && rodada == 2)
            state.Round1Results = r1.Select(p =>
                new LotteryPickItem(p.PickNumero, p.TimeId, p.TimeNome, p.Posicao, p.Origem)).ToList();

        lotteryService.Start(state);
    }

    // A ligação jogador ↔ PES não é mais feita sozinha ao subir: quem liga é o Editor PES
    // (PUT /api/admin/pes/ligacoes), com as ligações conferidas lá.
}
if (!app.Environment.IsEnvironment("Testing"))
{
    await app.SeedDatabaseAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// No Render o site só recebe pedidos pelo proxy dele, que não é local: sem limpar as listas de proxies
// conhecidos o X-Forwarded-For é ignorado e todo mundo aparece com o IP do proxy (e dividiria o mesmo
// limite de tentativas de login). Com ForwardLimit 1 vale só o último IP da lista, o que o proxy acrescentou.
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit = 1
};
forwardedOptions.KnownNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);
// Pedidos acima de Rastreio:PedidoLentoMs vão para o log como aviso (ver Services/Rastreio.cs).
app.UseMiddleware<PedidosLentosMiddleware>();

// As chamadas internas (telas → API e hubs, ver EnderecoInterno) chegam em http pelo endereço local do
// contêiner: redirecioná-las para https mandaria para uma porta em que ninguém escuta.
app.UseWhen(ctx => !ChamadaInterna.EhInterna(ctx.Request), b => b.UseHttpsRedirection());
app.UseResponseCompression();
// O WebSocket do Blazor (/_blazor) vai comprimido; e nenhum outro site abre o CBFV num iframe (Services/CompressaoBlazor.cs).
app.UseCompressaoNoWebSocketDoBlazor();

// Com ?v= (asp-append-version ou versão posta à mão) o endereço muda junto com o arquivo, então fica no cache
// para sempre. Sem versão (escudos, logo, html2canvas, blazor.server.js) o navegador guarda por um tempo e
// depois só confere pelo ETag (304, sem baixar de novo). Service worker e manifest são sempre conferidos.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var nome = ctx.File.Name;
        ctx.Context.Response.Headers.CacheControl =
            nome is "sw.js" or "manifest.json" ? "no-cache"
            : ctx.Context.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable"
            : Path.GetExtension(nome) is ".png" or ".svg" or ".jpg" or ".webp" or ".ico" ? "public, max-age=604800"
            : "public, max-age=86400";
    }
});

app.UseRouting();
app.UseRateLimiter();
app.UseCors();
app.UseAuthentication();
app.UseMiddleware<LimiteDeTentativasMiddleware>();
app.UseAuthorization();

app.MapHub<DraftHub>("/hubs/draft");
app.MapHub<MarketHub>("/hubs/market");

var api = app.MapGroup("/api");
api.MapDraftEndpoints()
   .MapPlayerEndpoints()
   .MapTeamEndpoints()
   .MapBudgetEndpoints()
   .MapPricingEndpoints()
   .MapTransfersEndpoints()
   .MapTransferOffersEndpoints()
   .MapTreinoEndpoints()
   .MapMarketEndpoints()
   .MapMarketHistoryEndpoints()
   .MapDraftWishlistEndpoints()
   .MapAdminEndpoints()
   .MapPesEndpoints()
   .MapLigaEndpoints()
   .MapArtesEndpoints()
   .MapChatEndpoints()
   .MapMeuTimeEndpoints();

app.MapFotosEndpoints();
app.MapCalendarioEndpoints();
app.MapMedicaoEndpoints();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");
app.MapHealthChecks("/health");

app.Run();
