using Fc25Draft.Core.Interfaces;

namespace Fc25Draft.Web.Services;

/// <summary>
/// Confere a base do chat de dúvidas a cada 10 minutos (e logo depois de o site subir): anúncio novo ou
/// editado, regulamento salvo ou Manual mudado no deploy viram trechos novos, e as respostas que usavam
/// o texto antigo vão para a fila. Também termina o "sentido" dos trechos que ficaram sem (limite do Gemini).
/// </summary>
public sealed class ChatBaseRelogio : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(10);
    private static readonly SemaphoreSlim Acordar = new(0, 1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ChatBaseRelogio> _logger;

    public ChatBaseRelogio(IServiceScopeFactory scopes, ILogger<ChatBaseRelogio> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <summary>O admin pediu para refazer agora.</summary>
    public static void AtualizarJa()
    {
        if (Acordar.CurrentCount == 0)
        {
            try { Acordar.Release(); } catch (SemaphoreFullException) { }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Deixa o site subir primeiro.
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var escopo = _scopes.CreateAsyncScope();
                await escopo.ServiceProvider.GetRequiredService<IChatBaseService>().AtualizarAsync(false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Chat: erro ao atualizar a base");
            }

            try { await Acordar.WaitAsync(Intervalo, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
