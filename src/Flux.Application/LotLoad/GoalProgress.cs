using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Flux.Application.LotLoad;

/// <summary>
/// Тик планировщиков по целям Planning/Executing. Worker не принимает бизнес-решений.
/// </summary>
public sealed class GoalProgress(
    IBusinessGoalRepository goals,
    IEnumerable<IGoalPlanner> planners,
    ILogger<GoalProgress> logger)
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

                var before = TickFailureOf(goal);
                await planner.ProgressAsync(goal, cancellationToken);
                await goals.UpdateAsync(goal, cancellationToken);
                LogNewTickFailure(goal, before);
                progressed++;
            }
        }

        return progressed;
    }

    private void LogNewTickFailure(BusinessGoal goal, (string? Stage, string? Error) before)
    {
        var after = TickFailureOf(goal);
        if (string.IsNullOrWhiteSpace(after.Stage) || string.IsNullOrWhiteSpace(after.Error))
        {
            return;
        }

        if (string.Equals(before.Stage, after.Stage, StringComparison.Ordinal)
            && string.Equals(before.Error, after.Error, StringComparison.Ordinal))
        {
            return;
        }

        logger.LogError(
            "LotLoad TASK-{SeqId}: этап {Stage}. {Error}",
            goal.SeqId,
            after.Stage,
            after.Error);
    }

    private static (string? Stage, string? Error) TickFailureOf(BusinessGoal goal)
    {
        if (!string.Equals(goal.GoalType, GoalTypes.LotLoad, StringComparison.Ordinal))
        {
            return (null, null);
        }

        var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        return (snapshot.FailedStage, snapshot.LastError);
    }
}
