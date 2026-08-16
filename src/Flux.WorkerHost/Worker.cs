namespace Flux.WorkerHost;

/// <summary>
/// Фоновый хост Flux. На этапе MVP-scaffold только логирует запуск;
/// позже здесь регистрируются Inbound, Sender, Check, GoalProgress и Outbound workers.
/// </summary>
public sealed class Worker(ILogger<Worker> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Flux WorkerHost запущен. MVP scaffold — workers пока не подключены.");

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
