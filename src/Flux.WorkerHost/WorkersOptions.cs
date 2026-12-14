namespace Flux.WorkerHost;

/// <summary>
/// Интервалы опроса воркеров.
/// </summary>
public sealed class WorkersOptions
{
    /// <summary>Имя секции в appsettings.</summary>
    public const string SectionName = "Workers";

    /// <summary>Пауза Sender, секунды.</summary>
    public int SenderPollSeconds { get; set; } = 2;

    /// <summary>Пауза Check, секунды.</summary>
    public int CheckPollSeconds { get; set; } = 5;

    /// <summary>Пауза Health, секунды.</summary>
    public int HealthPollSeconds { get; set; } = 60;

    /// <summary>Сколько New-запросов за тик.</summary>
    public int SenderBatchSize { get; set; } = 10;

    /// <summary>Сколько due Check за тик.</summary>
    public int CheckBatchSize { get; set; } = 10;

    /// <summary>Пауза архива giis_request, секунды.</summary>
    public int ArchivePollSeconds { get; set; } = 60;

    /// <summary>Сколько терминальных запросов переносить за тик.</summary>
    public int ArchiveBatchSize { get; set; } = 50;

    /// <summary>Пауза захвата CADAS, секунды.</summary>
    public int InboundPollSeconds { get; set; } = 10;

    /// <summary>Сколько 1010 за тик.</summary>
    public int InboundBatchSize { get; set; } = 10;

    /// <summary>Пауза write-back, секунды.</summary>
    public int OutboundPollSeconds { get; set; } = 10;

    /// <summary>Сколько Completed/Failed за тик.</summary>
    public int OutboundBatchSize { get; set; } = 10;

    /// <summary>Пауза ожидания ведомости, секунды.</summary>
    public int ParentWatchPollSeconds { get; set; } = 30;

    /// <summary>Сколько Waiting за тик.</summary>
    public int ParentWatchBatchSize { get; set; } = 20;

    /// <summary>Пауза планировщика, секунды.</summary>
    public int GoalProgressPollSeconds { get; set; } = 3;

    /// <summary>Сколько целей Planning/Executing за тик.</summary>
    public int GoalProgressBatchSize { get; set; } = 10;

    /// <summary>
    /// Захват задач CADAS, ожидание ведомости, планировщик лота и запись результата в CADAS.
    /// Пока выключено: служба только шлёт и проверяет уже созданные giis_request.
    /// </summary>
    public bool EnableCadasWorkers { get; set; }
}
