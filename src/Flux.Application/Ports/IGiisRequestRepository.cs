using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Ports;

/// <summary>
/// Хранилище транспортных запросов GIIS.
/// </summary>
public interface IGiisRequestRepository
{
    /// <summary>Добавляет новый транспортный запрос.</summary>
    Task AddAsync(GiisRequest request, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запрос по идентификатору или null.</summary>
    Task<GiisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запрос очереди по SeqId или null.</summary>
    Task<GiisRequest?> GetBySeqIdAsync(long seqId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает архивный запрос по SeqId или null.</summary>
    Task<GiisRequestArchive?> GetArchiveBySeqIdAsync(long seqId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает новые запросы, готовые к Send.</summary>
    Task<IReadOnlyList<GiisRequest>> ListReadyToSendAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запросы, для которых наступило время Check.</summary>
    Task<IReadOnlyList<GiisRequest>> ListDueForCheckAsync(DateTimeOffset utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запрос по ключу идемпотентности или null.</summary>
    Task<GiisRequest?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>Обновляет транспортный запрос.</summary>
    Task UpdateAsync(GiisRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Переносит терминальные строки в архив и удаляет их из очереди Check.
    /// </summary>
    Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default);

    /// <summary>Строки очереди для экрана. Отбор до лимита take.</summary>
    Task<IReadOnlyList<GiisRequest>> ListForScreenAsync(
        GiisQueueFilter filter,
        CancellationToken cancellationToken = default);

    /// <summary>Строки архива для экрана. Отбор до лимита take.</summary>
    Task<IReadOnlyList<GiisRequestArchive>> ListArchiveForScreenAsync(
        GiisQueueFilter filter,
        CancellationToken cancellationToken = default);

    /// <summary>Разные SourceDocument, в которых есть фрагмент. Очередь и архив.</summary>
    Task<IReadOnlyList<string>> ListSourceDocumentsAsync(
        string fragment,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Сколько запросов метода в очереди и архиве по каждому статусу.</summary>
    Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(
        string? methodName,
        bool? isManual = null,
        CancellationToken cancellationToken = default);

    /// <summary>Добавляет сбой. Номер попытки назначается здесь.</summary>
    Task AddErrorAsync(GiisRequestError error, CancellationToken cancellationToken = default);

    /// <summary>Сбои запроса по возрастанию номера. Переживают архив.</summary>
    Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(
        Guid gisRequestId,
        CancellationToken cancellationToken = default);

    /// <summary>Запросы шагов: очередь и архив.</summary>
    Task<IReadOnlyList<GiisStepRequest>> ListByPlanStepIdsAsync(
        IReadOnlyCollection<Guid> planStepIds,
        CancellationToken cancellationToken = default);
}

/// <summary>Запрос шага для экрана задач.</summary>
public sealed record GiisStepRequest(
    Guid Id,
    long SeqId,
    Guid PlanStepId,
    GiisRequestStatus Status,
    Guid? MessageId,
    string? ErrorCode,
    string? ErrorInfoJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Какую таблицу читает экран.</summary>
public enum GiisQueuePlace
{
    /// <summary>Очередь и архив.</summary>
    Any = 0,

    /// <summary>Только операционная очередь.</summary>
    Queue = 1,

    /// <summary>Только архив.</summary>
    Archive = 2,
}

/// <summary>Отбор экрана очереди. Счётчики статусов от него не зависят.</summary>
public sealed record GiisQueueFilter(
    int Take,
    GiisRequestStatus? Status,
    string? Search,
    IReadOnlyList<string> Keys,
    string? MethodName,
    GiisQueuePlace Place,
    string? RequestIdPrefix,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    bool? IsManual = null,
    bool MatchDocument = false);
