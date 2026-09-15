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

    /// <summary>Пауза архива gis_request, секунды.</summary>
    public int ArchivePollSeconds { get; set; } = 60;

    /// <summary>Сколько терминальных запросов переносить за тик.</summary>
    public int ArchiveBatchSize { get; set; } = 50;
}
