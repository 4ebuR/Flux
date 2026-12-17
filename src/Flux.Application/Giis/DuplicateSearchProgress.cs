using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Тик только целей поиска дубликатов. Планировщик лота отсюда не вызывается.
/// </summary>
public sealed class DuplicateSearchProgress(
    IBusinessGoalRepository goals,
    DuplicateSearchPlanner planner)
{
    /// <summary>Прогоняет выполняющиеся поиски.</summary>
    public async Task<int> TickAsync(int take, CancellationToken cancellationToken = default)
    {
        var due = await goals.ListByTypeAndStatusAsync(
            GoalTypes.DuplicateSearch,
            BusinessGoalStatus.Executing,
            take,
            cancellationToken);
        foreach (var goal in due)
        {
            await planner.ProgressAsync(goal, cancellationToken);
            await goals.UpdateAsync(goal, cancellationToken);
        }

        return due.Count;
    }
}
