using Flux.Application.LotLoad;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Poll CADAS 1010 → inbound_registry + снимок. Worker не считает массу и не ходит в SOAP.
/// </summary>
public sealed class InboundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<InboundWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(5, workersOptions.Value.InboundPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var inbound = scope.ServiceProvider.GetRequiredService<LotLoadInbound>();
                var take = Math.Max(1, workersOptions.Value.InboundBatchSize);
                var claimed = await inbound.ClaimReadyAsync(take, stoppingToken);
                if (claimed > 0)
                {
                    logger.LogInformation("InboundWorker: захвачено {Count} задач LotLoad.", claimed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "InboundWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
