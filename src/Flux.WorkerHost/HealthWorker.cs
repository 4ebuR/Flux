using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Периодический Health ProxyService. Не ходит в CADAS и не принимает бизнес-решений.
/// </summary>
public sealed class HealthWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<HealthWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(5, workersOptions.Value.HealthPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var health = scope.ServiceProvider.GetRequiredService<IGiisHealthClient>();
                var result = await health.HealthAsync(stoppingToken);
                if (result.IsSuccess)
                {
                    logger.LogInformation("GIIS Health OK: {Result}", result.Result);
                }
                else
                {
                    logger.LogWarning("GIIS Health FAIL: {Error}", result.ErrorMessage);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "HealthWorker: сбой вызова Health.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
