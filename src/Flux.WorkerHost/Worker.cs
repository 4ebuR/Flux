using Flux.Application.Ports;
using Flux.Infrastructure.Persistence;

namespace Flux.WorkerHost;

/// <summary>
/// Фоновый хост Flux. На этапе MVP-scaffold проверяет БД;
/// позже здесь регистрируются Inbound, Sender, Check, GoalProgress и Outbound workers.
/// </summary>
public sealed class Worker(
    ILogger<Worker> logger,
    IGiisMethodRepository giisMethodRepository) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var methods = await giisMethodRepository.ListAllAsync(stoppingToken);
        logger.LogInformation(
            "Flux WorkerHost запущен. Каталог giis_method: {Count} метод(ов). Workers оркестрации — в следующей фазе.",
            methods.Count);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
