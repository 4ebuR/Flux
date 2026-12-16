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

    /// <summary>Последние запросы метода, новые сверху. Для экрана, не для Sender.</summary>
    Task<IReadOnlyList<GiisRequest>> ListRecentByMethodAsync(
        string? methodName,
        int take,
        GiisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    /// <summary>Последние архивные запросы метода, новые сверху.</summary>
    Task<IReadOnlyList<GiisRequestArchive>> ListRecentArchiveByMethodAsync(
        string? methodName,
        int take,
        GiisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    /// <summary>Сколько запросов метода в очереди и архиве по каждому статусу.</summary>
    Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(
        string? methodName,
        CancellationToken cancellationToken = default);

    /// <summary>Добавляет сбой. Номер попытки назначается здесь.</summary>
    Task AddErrorAsync(GiisRequestError error, CancellationToken cancellationToken = default);

    /// <summary>Сбои запроса по возрастанию номера. Переживают архив.</summary>
    Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(
        Guid gisRequestId,
        CancellationToken cancellationToken = default);
}
