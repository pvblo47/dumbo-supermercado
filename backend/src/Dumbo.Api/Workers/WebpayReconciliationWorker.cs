using Dumbo.Infrastructure.Persistence;

namespace Dumbo.Api.Workers;

public sealed class WebpayReconciliationWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    ILogger<WebpayReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Reconcile existing orders even when starting new transactions has been switched off.
        if (string.IsNullOrWhiteSpace(configuration["Webpay:CommerceCode"]) ||
            string.IsNullOrWhiteSpace(configuration["Webpay:ApiKey"]))
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<WebpayOrderResults>().CheckDueAsync(8, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Falló la conciliación de Webpay ({Error}). El próximo ciclo volverá a consultar.",
                    exception.GetType().Name);
            }
        }
    }
}
