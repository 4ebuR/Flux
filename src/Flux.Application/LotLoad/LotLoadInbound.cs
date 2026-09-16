using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Захват LotLoad: реестр, снимок, Waiting если нет родителя. Без SOAP и без решений по массе.
/// </summary>
public sealed class LotLoadInbound(
    ITaskSource tasks,
    IInboundRegistryRepository registry,
    IBusinessGoalRepository goals,
    INotificationSink notifications,
    IClock clock,
    IUnitOfWork uow)
{
    /// <summary>Захватывает готовые задачи, пишет FluxDb, затем помечает задачи у поставщика.</summary>
    public async Task<int> ClaimReadyAsync(int take, CancellationToken cancellationToken = default)
    {
        var ready = await tasks.GetReadyTasksAsync(GoalTypes.LotLoad, cancellationToken);
        var toClaim = new List<string>();
        foreach (var task in ready.Take(Math.Max(1, take)))
        {
            if (await registry.GetAsync(task.SourceSystem, task.ExternalId, cancellationToken) is not null)
            {
                continue;
            }

            var snapshot = LotLoadSnapshot.Parse(task.SnapshotJson);
            snapshot.TaskGuid = string.IsNullOrWhiteSpace(snapshot.TaskGuid) ? task.ExternalId : snapshot.TaskGuid;
            snapshot.LotGuid = string.IsNullOrWhiteSpace(snapshot.LotGuid) ? task.SourceDocument : snapshot.LotGuid;

            var now = clock.UtcNow;
            var goal = new BusinessGoal
            {
                Id = Guid.NewGuid(),
                GoalType = GoalTypes.LotLoad,
                SourceDocument = task.SourceDocument,
                Status = snapshot.HasParent ? BusinessGoalStatus.Planning : BusinessGoalStatus.Waiting,
                CreatedAt = now,
                UpdatedAt = now,
            };

            if (!snapshot.HasParent)
            {
                await NotifyParentMissingIfNeededAsync(snapshot, cancellationToken);
            }

            goal.TargetParamsJson = snapshot.ToJson();

            var registered = await registry.TryRegisterAsync(
                task.SourceSystem,
                task.ExternalId,
                goal.Id,
                now,
                cancellationToken);
            if (!registered)
            {
                continue;
            }

            await goals.AddAsync(goal, cancellationToken);
            toClaim.Add(task.ExternalId);
        }

        if (toClaim.Count == 0)
        {
            return 0;
        }

        await uow.SaveChangesAsync(cancellationToken);
        foreach (var externalId in toClaim)
        {
            await tasks.ClaimAsync(externalId, cancellationToken);
        }

        return toClaim.Count;
    }

    private async Task NotifyParentMissingIfNeededAsync(
        LotLoadSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(snapshot.BoxNumber) || string.IsNullOrWhiteSpace(snapshot.BoxDate))
        {
            return;
        }

        var key = snapshot.ParentMissingDedupeKey;
        var existing = await goals.ListByGoalTypeAsync(GoalTypes.LotLoad, 500, cancellationToken);
        foreach (var goal in existing)
        {
            var other = LotLoadSnapshot.Parse(goal.TargetParamsJson);
            if (other.ParentMissingNotified && other.ParentMissingDedupeKey == key)
            {
                snapshot.ParentMissingNotified = true;
                return;
            }
        }

        await notifications.NotifyAsync(
            new NotificationRequest(
                Kind: "parent-missing",
                DedupeKey: key,
                Subject: $"Не загружена ведомость {snapshot.BoxNumber} {snapshot.BoxDate}",
                Body: $"Нет родительской ведомости BoxNumber={snapshot.BoxNumber} BoxDate={snapshot.BoxDate}."),
            cancellationToken);
        snapshot.ParentMissingNotified = true;
    }
}
