using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Ports;

/// <summary>
/// Хранилище бизнес-целей.
/// </summary>
public interface IBusinessGoalRepository
{
    /// <summary>Добавляет новую цель.</summary>
    Task AddAsync(BusinessGoal goal, CancellationToken cancellationToken = default);

    /// <summary>Возвращает цель по идентификатору или null.</summary>
    Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает цели в указанном статусе.</summary>
    Task<IReadOnlyList<BusinessGoal>> ListByStatusAsync(
        BusinessGoalStatus status,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Возвращает цели указанного типа, новые сначала.</summary>
    Task<IReadOnlyList<BusinessGoal>> ListByGoalTypeAsync(
        string goalType,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Цели поставщика, новые сначала. Ручные цели экрана сюда не входят.</summary>
    Task<IReadOnlyList<BusinessGoal>> ListSupplierAsync(
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Цели одного типа и статуса, старые сначала.</summary>
    Task<IReadOnlyList<BusinessGoal>> ListByTypeAndStatusAsync(
        string goalType,
        BusinessGoalStatus status,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Цели указанных типов и статуса, старые сначала.</summary>
    Task<IReadOnlyList<BusinessGoal>> ListByStatusAndTypesAsync(
        BusinessGoalStatus status,
        IReadOnlyCollection<string> goalTypes,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Обновляет существующую цель.</summary>
    Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default);
}
