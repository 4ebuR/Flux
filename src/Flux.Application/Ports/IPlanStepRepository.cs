using Flux.Domain.Entities;

namespace Flux.Application.Ports;

/// <summary>
/// Хранилище шагов плана.
/// </summary>
public interface IPlanStepRepository
{
    /// <summary>Добавляет шаг плана.</summary>
    Task AddAsync(PlanStep step, CancellationToken cancellationToken = default);

    /// <summary>Добавляет несколько шагов одной волны.</summary>
    Task AddRangeAsync(IEnumerable<PlanStep> steps, CancellationToken cancellationToken = default);

    /// <summary>Возвращает шаг по идентификатору или null.</summary>
    Task<PlanStep?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает все шаги цели.</summary>
    Task<IReadOnlyList<PlanStep>> ListByGoalIdAsync(Guid businessGoalId, CancellationToken cancellationToken = default);

    /// <summary>Шаги нескольких целей, по волне и времени создания.</summary>
    Task<IReadOnlyList<PlanStep>> ListByGoalIdsAsync(
        IReadOnlyCollection<Guid> businessGoalIds,
        CancellationToken cancellationToken = default);

    /// <summary>Обновляет шаг плана.</summary>
    Task UpdateAsync(PlanStep step, CancellationToken cancellationToken = default);
}
