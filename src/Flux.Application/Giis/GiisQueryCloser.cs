using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Закрывает цель GiisQuery, когда её запрос уже терминальный.
/// GoalProgress эти цели не ведёт: у GiisQuery нет планировщика.
/// </summary>
public sealed class GiisQueryCloser(
    IBusinessGoalRepository goals,
    IPlanStepRepository steps,
    IGiisRequestRepository requests)
{
    /// <summary>Закрывает цель этого запроса, если запрос уже закончен.</summary>
    public async Task CloseForRequestAsync(
        Flux.Domain.Entities.GiisRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (!IsTerminal(request.Status) || request.PlanStepId is not { } stepId)
        {
            return;
        }

        var step = await steps.GetByIdAsync(stepId, cancellationToken);
        if (step is null)
        {
            return;
        }

        await CloseGoalAsync(step.BusinessGoalId, request.Status, now, cancellationToken);
    }

    /// <summary>Закрывает уже законченные GiisQuery, которые остались Executing.</summary>
    public async Task<int> SweepAsync(
        int take,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var hanging = await goals.ListByTypeAndStatusAsync(
            GoalTypes.GiisQuery,
            BusinessGoalStatus.Executing,
            take,
            cancellationToken);
        var closed = 0;
        foreach (var goal in hanging)
        {
            var plan = await steps.ListByGoalIdAsync(goal.Id, cancellationToken);
            var transport = await requests.ListByPlanStepIdsAsync(
                plan.Select(x => x.Id).ToList(),
                cancellationToken);
            if (transport.Count == 0 || transport.Any(x => !IsTerminal(x.Status)))
            {
                continue;
            }

            var status = Worst(transport.Select(x => x.Status));
            if (await CloseGoalAsync(goal.Id, status, now, cancellationToken))
            {
                closed++;
            }
        }

        return closed;
    }

    private async Task<bool> CloseGoalAsync(
        Guid goalId,
        GiisRequestStatus requestStatus,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var goal = await goals.GetByIdAsync(goalId, cancellationToken);
        if (goal is null
            || !string.Equals(goal.GoalType, GoalTypes.GiisQuery, StringComparison.Ordinal)
            || goal.Status is BusinessGoalStatus.Completed
                or BusinessGoalStatus.Failed
                or BusinessGoalStatus.Stopped)
        {
            return false;
        }

        goal.Status = Map(requestStatus);
        goal.UpdatedAt = now;
        await goals.UpdateAsync(goal, cancellationToken);
        return true;
    }

    private static bool IsTerminal(GiisRequestStatus status) =>
        status is GiisRequestStatus.Success
            or GiisRequestStatus.PartialSuccess
            or GiisRequestStatus.Error
            or GiisRequestStatus.Stopped;

    private static BusinessGoalStatus Map(GiisRequestStatus status) => status switch
    {
        GiisRequestStatus.Success => BusinessGoalStatus.Completed,
        GiisRequestStatus.Stopped => BusinessGoalStatus.Stopped,
        _ => BusinessGoalStatus.Failed,
    };

    private static GiisRequestStatus Worst(IEnumerable<GiisRequestStatus> statuses)
    {
        var list = statuses.ToList();
        if (list.Any(x => x == GiisRequestStatus.Error))
        {
            return GiisRequestStatus.Error;
        }

        if (list.Any(x => x == GiisRequestStatus.PartialSuccess))
        {
            return GiisRequestStatus.PartialSuccess;
        }

        if (list.Any(x => x == GiisRequestStatus.Stopped))
        {
            return GiisRequestStatus.Stopped;
        }

        return GiisRequestStatus.Success;
    }
}
