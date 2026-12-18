using Dumbo.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dumbo.Reports;

public sealed class DailyReportWorker(IServiceScopeFactory scopes, ILogger<DailyReportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Checking often, instead of sleeping until 03:00, recovers a cut missed while the VM was off.
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ReportPublisher>().PublishAsync(manual: false, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "No se publicó el corte. Sigue vigente el anterior y se reintentará en 5 minutos.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
