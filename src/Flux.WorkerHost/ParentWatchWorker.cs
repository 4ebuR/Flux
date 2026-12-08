using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Waiting → Planning, когда в CADAS появился DmdkCode ведомости. Письмо не повторяет.
/// </summary>
public sealed class ParentWatchWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ParentWatchWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(15, workersOptions.Value.ParentWatchPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var watch = scope.ServiceProvider.GetRequiredService<LotLoadParentWatch>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var take = Math.Max(1, workersOptions.Value.ParentWatchBatchSize);
                var resumed = await watch.ResumeReadyAsync(take, stoppingToken);
                if (resumed > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("ParentWatchWorker: резюм {Count} целей Waiting.", resumed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ParentWatchWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
