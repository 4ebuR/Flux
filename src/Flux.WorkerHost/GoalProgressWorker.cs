using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Planning/Executing → IGoalPlanner. Без SOAP и без SQL к CADAS, кроме overlay через порт.
/// </summary>
public sealed class GoalProgressWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<GoalProgressWorker> logger,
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
                var progress = scope.ServiceProvider.GetRequiredService<GoalProgress>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var take = Math.Max(1, workersOptions.Value.GoalProgressBatchSize);
                var n = await progress.TickAsync(take, stoppingToken);
                if (n > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("GoalProgressWorker: обработано {Count} целей.", n);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "GoalProgressWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
