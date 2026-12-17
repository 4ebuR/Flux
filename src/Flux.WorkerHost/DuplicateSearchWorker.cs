using Flux.Application.Giis;
using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Дочитывает страницы поиска дубликатов. Не включает захват CADAS и планировщик лота.
/// </summary>
public sealed class DuplicateSearchWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<DuplicateSearchWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(2, workersOptions.Value.GoalProgressPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var progress = scope.ServiceProvider.GetRequiredService<DuplicateSearchProgress>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var take = Math.Max(1, workersOptions.Value.GoalProgressBatchSize);
                var n = await progress.TickAsync(take, stoppingToken);
                if (n > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("DuplicateSearchWorker: обработано {Count} поисков.", n);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "DuplicateSearchWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
