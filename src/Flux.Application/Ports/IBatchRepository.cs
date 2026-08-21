using Flux.Domain.Entities;

namespace Flux.Application.Ports;

/// <summary>
/// Хранилище партий и их версий.
/// </summary>
public interface IBatchRepository
{
    /// <summary>Добавляет партию.</summary>
    Task AddAsync(Batch batch, CancellationToken cancellationToken = default);

    /// <summary>Возвращает партию по идентификатору или null.</summary>
    Task<Batch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Добавляет версию партии.</summary>
    Task AddVersionAsync(BatchVersion version, CancellationToken cancellationToken = default);

    /// <summary>Возвращает текущую версию партии или null.</summary>
    Task<BatchVersion?> GetCurrentVersionAsync(Guid batchId, CancellationToken cancellationToken = default);

    /// <summary>Находит версию по ИНП или null.</summary>
    Task<BatchVersion?> GetVersionByInpAsync(string inp, CancellationToken cancellationToken = default);

    /// <summary>Добавляет связь lineage.</summary>
    Task AddLineageAsync(BatchLineage lineage, CancellationToken cancellationToken = default);
}
