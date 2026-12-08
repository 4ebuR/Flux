using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Write-back Completed/Failed в CADAS overlay. Без SOAP.
/// </summary>
public sealed class OutboundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboundWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(5, workersOptions.Value.OutboundPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var outbound = scope.ServiceProvider.GetRequiredService<LotLoadOutbound>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var take = Math.Max(1, workersOptions.Value.OutboundBatchSize);
                var published = await outbound.PublishFinishedAsync(take, stoppingToken);
                if (published > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("OutboundWorker: write-back {Count} целей.", published);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "OutboundWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
