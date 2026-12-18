using Fc25Draft.Core.Interfaces;

namespace Fc25Draft.Web.Services;

/// <summary>
/// De minuto em minuto encerra os leilões de concessão de academia cujo relógio acabou
/// (o mesmo encerramento do botão do admin: maior lance válido leva, paga na hora).
/// </summary>
public class AcademiaLeiloesRelogioService : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AcademiaLeiloesRelogioService> _logger;

    public AcademiaLeiloesRelogioService(IServiceScopeFactory scopes, ILogger<AcademiaLeiloesRelogioService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Intervalo);
        do
        {
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var resumos = await scope.ServiceProvider.GetRequiredService<IAcademiaService>().EncerrarVencidosAsync(stoppingToken);
                foreach (var r in resumos)
                    _logger.LogInformation("Leilão de academia encerrado pelo relógio: {Resumo}", r);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha ao encerrar os leilões de academia vencidos");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
