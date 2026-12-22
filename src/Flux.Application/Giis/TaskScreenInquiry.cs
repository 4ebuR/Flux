using System.Text.Json;
using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Экран задач поставщика. Читает только FluxDb.
/// </summary>
public sealed class TaskScreenInquiry(
    IBusinessGoalRepository goals,
    IPlanStepRepository steps,
    IGiisRequestRepository requests,
    IUnitOfWork uow,
    IClock clock)
{
    private const int PageSize = 50;

    /// <summary>Последние задачи поставщика, новые сверху.</summary>
    public async Task<IReadOnlyList<TaskScreenRow>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await goals.ListSupplierAsync(PageSize, cancellationToken);
        var ids = items.Select(x => x.Id).ToList();
        var plan = await steps.ListByGoalIdsAsync(ids, cancellationToken);
        var stepIds = plan.Select(x => x.Id).ToList();
        var transport = await requests.ListByPlanStepIdsAsync(stepIds, cancellationToken);
        var byStep = transport
            .GroupBy(x => x.PlanStepId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(r => r.UpdatedAt).First());
        var byGoal = plan.GroupBy(x => x.BusinessGoalId).ToDictionary(x => x.Key, x => (IReadOnlyList<PlanStep>)x.ToList());

        return items.Select(goal => ToRow(goal, byGoal.GetValueOrDefault(goal.Id) ?? [], byStep)).ToList();
    }

    /// <summary>Останавливает цель поставщика и её незакрытые запросы.</summary>
    public async Task StopAsync(Guid goalId, CancellationToken cancellationToken = default)
    {
        var goal = await goals.GetByIdAsync(goalId, cancellationToken)
            ?? throw new InvalidOperationException("Задача не найдена.");
        if (goal.Status is BusinessGoalStatus.Completed or BusinessGoalStatus.Failed or BusinessGoalStatus.Stopped)
        {
            throw new InvalidOperationException("Задача уже завершена.");
        }

        var now = clock.UtcNow;
        var plan = await steps.ListByGoalIdAsync(goal.Id, cancellationToken);
        var transport = await requests.ListByPlanStepIdsAsync(plan.Select(x => x.Id).ToList(), cancellationToken);
        foreach (var item in transport.Where(x => x.Status is GiisRequestStatus.New
                     or GiisRequestStatus.SentToProxy
                     or GiisRequestStatus.Processing))
        {
            var request = await requests.GetByIdAsync(item.Id, cancellationToken);
            if (request is null)
            {
                continue;
            }

            request.Status = GiisRequestStatus.Stopped;
            request.NextCheckAt = null;
            request.ErrorCode = "stopped";
            request.ErrorInfoJson = JsonSerializer.Serialize(new { message = "Остановлено оператором." }, FluxJson.Options);
            request.UpdatedAt = now;
            await requests.UpdateAsync(request, cancellationToken);
            await requests.AddErrorAsync(
                GiisErrorLog.Create(request, GiisRequestErrorKind.Stop, now, "Остановлено оператором."),
                cancellationToken);

            var step = plan.FirstOrDefault(x => x.Id == item.PlanStepId);
            if (step is not null && PlanStepFailure.TryMark(step, now))
            {
                await steps.UpdateAsync(step, cancellationToken);
            }
        }

        goal.Status = BusinessGoalStatus.Stopped;
        goal.UpdatedAt = now;
        await goals.UpdateAsync(goal, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    private static TaskScreenRow ToRow(
        BusinessGoal goal,
        IReadOnlyList<PlanStep> plan,
        IReadOnlyDictionary<Guid, GiisStepRequest> requests)
    {
        var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        var stages = string.Equals(goal.GoalType, GoalTypes.LotLoad, StringComparison.Ordinal)
            ? LotLoadTaskStages.Build(goal, snapshot, plan, requests)
            : [];
        var taskKey = string.IsNullOrWhiteSpace(snapshot.TaskGuid) ? "" : snapshot.TaskGuid;
        var documentKey = string.IsNullOrWhiteSpace(snapshot.LotGuid) ? goal.SourceDocument : snapshot.LotGuid;
        return new TaskScreenRow(
            goal.Id,
            goal.SeqId,
            goal.GoalType,
            taskKey,
            documentKey,
            goal.Status,
            goal.CreatedAt,
            goal.UpdatedAt,
            snapshot.LastError,
            stages);
    }
}

/// <summary>Строка экрана задач.</summary>
public sealed record TaskScreenRow(
    Guid Id,
    long SeqId,
    string GoalType,
    string TaskKey,
    string DocumentKey,
    BusinessGoalStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Error,
    IReadOnlyList<TaskStageRow> Stages);
