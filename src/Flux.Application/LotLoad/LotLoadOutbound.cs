using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Write-back Completed/Failed. Overlay и статус задачи — в IResultSink.
/// </summary>
public sealed class LotLoadOutbound(IBusinessGoalRepository goals, IResultSink results, IClock clock)
{
    /// <summary>Публикует завершённые цели без повторного write-back.</summary>
    public async Task<int> PublishFinishedAsync(int take, CancellationToken cancellationToken = default)
    {
        var published = 0;
        foreach (var status in new[] { BusinessGoalStatus.Completed, BusinessGoalStatus.Failed })
        {
            var due = await goals.ListByStatusAsync(status, take, cancellationToken);
            foreach (var goal in due.Where(g => g.GoalType == GoalTypes.LotLoad))
            {
                var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
                if (snapshot.WriteBackDone)
                {
                    continue;
                }

                if (snapshot.HoldWriteBack)
                {
                    snapshot.WriteBackDone = true;
                    goal.TargetParamsJson = snapshot.ToJson();
                    goal.UpdatedAt = clock.UtcNow;
                    await goals.UpdateAsync(goal, cancellationToken);
                    published++;
                    continue;
                }

                await results.PublishAsync(
                    new GoalPublishRequest(
                        GoalTypes.LotLoad,
                        Success: status == BusinessGoalStatus.Completed,
                        Error: status == BusinessGoalStatus.Failed
                            ? (snapshot.LastError ?? "LotLoad failed")
                            : null,
                        SnapshotJson: goal.TargetParamsJson),
                    cancellationToken);
                snapshot.WriteBackDone = true;
                goal.TargetParamsJson = snapshot.ToJson();
                goal.UpdatedAt = clock.UtcNow;
                await goals.UpdateAsync(goal, cancellationToken);
                published++;
            }
        }

        return published;
    }
}
