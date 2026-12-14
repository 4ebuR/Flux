using Flux.Application.Ports;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Перенос терминальных giis_request в giis_request_archive, чтобы CheckWorker не сканировал закрытые строки.
/// </summary>
public sealed class ArchiveWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ArchiveWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(15, workersOptions.Value.ArchivePollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var requests = scope.ServiceProvider.GetRequiredService<IGiisRequestRepository>();
                var clock = scope.ServiceProvider.GetRequiredService<IClock>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var take = Math.Max(1, workersOptions.Value.ArchiveBatchSize);
                var moved = await requests.ArchiveTerminalAsync(take, clock.UtcNow, stoppingToken);
                if (moved > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("ArchiveWorker: перенесено {Count} giis_request.", moved);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ArchiveWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }
}
