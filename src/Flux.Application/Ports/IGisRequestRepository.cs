using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Ports;

/// <summary>
/// Хранилище транспортных запросов GIIS.
/// </summary>
public interface IGisRequestRepository
{
    /// <summary>Добавляет новый транспортный запрос.</summary>
    Task AddAsync(GisRequest request, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запрос по идентификатору или null.</summary>
    Task<GisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает новые запросы, готовые к Send.</summary>
    Task<IReadOnlyList<GisRequest>> ListReadyToSendAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запросы, для которых наступило время Check.</summary>
    Task<IReadOnlyList<GisRequest>> ListDueForCheckAsync(DateTimeOffset utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>Возвращает запрос по ключу идемпотентности или null.</summary>
    Task<GisRequest?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>Обновляет транспортный запрос.</summary>
    Task UpdateAsync(GisRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Переносит терминальные строки в архив и удаляет их из очереди Check.
    /// </summary>
    Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default);

    /// <summary>Последние запросы метода, новые сверху. Для экрана, не для Sender.</summary>
    Task<IReadOnlyList<GisRequest>> ListRecentByMethodAsync(
        string methodName,
        int take,
        GisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    /// <summary>Последние архивные запросы метода, новые сверху.</summary>
    Task<IReadOnlyList<GisRequestArchive>> ListRecentArchiveByMethodAsync(
        string methodName,
        int take,
        GisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    /// <summary>Сколько запросов метода в очереди и архиве по каждому статусу.</summary>
    Task<IReadOnlyDictionary<GisRequestStatus, int>> CountByMethodAsync(
        string methodName,
        CancellationToken cancellationToken = default);
}
