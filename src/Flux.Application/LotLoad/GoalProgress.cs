using Flux.Application.Ports;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Тик планировщиков по целям Planning/Executing. Worker не принимает бизнес-решений.
/// </summary>
public sealed class GoalProgress(IBusinessGoalRepository goals, IEnumerable<IGoalPlanner> planners)
{
    /// <summary>Прогоняет все активные цели известных типов.</summary>
    public async Task<int> TickAsync(int take, CancellationToken cancellationToken = default)
    {
        var progressed = 0;
        foreach (var status in new[] { BusinessGoalStatus.Planning, BusinessGoalStatus.Executing })
        {
            var due = await goals.ListByStatusAsync(status, take, cancellationToken);
            foreach (var goal in due)
            {
                var planner = planners.FirstOrDefault(p =>
                    string.Equals(p.GoalType, goal.GoalType, StringComparison.Ordinal));
                if (planner is null)
                {
                    continue;
                }

                await planner.ProgressAsync(goal, cancellationToken);
                await goals.UpdateAsync(goal, cancellationToken);
                progressed++;
            }
        }

        return progressed;
    }
}
