using System.Globalization;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Дочитывает страницы ведомости и детей партий. SOAP не вызывает, XML не читает.
/// </summary>
public sealed class DuplicateSearchPlanner(
    IPlanStepRepository steps,
    IGiisRequestRepository requests,
    IClock clock) : IGoalPlanner
{
    /// <inheritdoc />
    public string GoalType => GoalTypes.DuplicateSearch;

    /// <inheritdoc />
    public async Task ProgressAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
    {
        var snapshot = DuplicateSearchSnapshot.FromJson(goal.TargetParamsJson);
        var existing = await steps.ListByGoalIdAsync(goal.Id, cancellationToken);
        var now = clock.UtcNow;
        if (existing.Any(IsInFlight))
        {
            snapshot.Progress = "Ждём ответ ГИИС, запросов в работе: "
                + existing.Count(IsInFlight).ToString(CultureInfo.InvariantCulture) + ".";
            Save(goal, snapshot, now);
            return;
        }

        if (existing.FirstOrDefault(s => s.Status == PlanStepStatus.Failed) is not null)
        {
            snapshot.Error = "Один из запросов завершился ошибкой. Текст в карточке REQ.";
            snapshot.Ready = false;
            snapshot.Progress = null;
            goal.Status = BusinessGoalStatus.Failed;
            Save(goal, snapshot, now);
            return;
        }

        var created = 0;
        IReadOnlyList<string> partyUins;
        if (string.Equals(snapshot.Key, "setId", StringComparison.Ordinal))
        {
            var setSteps = existing.Where(s => s.MethodName == GiisMethodPair.SendGetBatch).ToList();
            if (setSteps.Count == 0)
            {
                await EnqueueSetAsync(goal, snapshot.Value, 1, now, cancellationToken);
                snapshot.Progress = "Читаю ведомость, страница 1.";
                Save(goal, snapshot, now);
                return;
            }

            var pages = MaxPages(setSteps);
            created += await EnqueueMissingSetPagesAsync(goal, snapshot.Value, setSteps, pages, now, cancellationToken);
            if (created > 0)
            {
                snapshot.Progress = "Читаю ведомость, страницы до " + pages.ToString(CultureInfo.InvariantCulture) + ".";
                Save(goal, snapshot, now);
                return;
            }

            partyUins = Uins(setSteps);
        }
        else
        {
            partyUins = [snapshot.Value];
        }

        var hierarchy = existing.Where(s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy).ToList();
        created += await EnqueueFirstHierarchyPagesAsync(goal, partyUins, hierarchy, now, cancellationToken);
        if (created > 0)
        {
            snapshot.Progress = "Читаю дочерние партии: " + partyUins.Count.ToString(CultureInfo.InvariantCulture) + ".";
            Save(goal, snapshot, now);
            return;
        }

        created += await EnqueueRemainingHierarchyPagesAsync(goal, partyUins, hierarchy, now, cancellationToken);
        if (created > 0)
        {
            snapshot.Progress = "Дочитываю страницы дочерних партий.";
            Save(goal, snapshot, now);
            return;
        }

        var children = hierarchy.SelectMany(ReadBatches);
        snapshot.Rows = DuplicateSearchRows.Collect(children);
        snapshot.Ready = true;
        snapshot.Error = null;
        snapshot.Progress = null;
        goal.Status = BusinessGoalStatus.Completed;
        Save(goal, snapshot, now);
    }

    private async Task<int> EnqueueMissingSetPagesAsync(
        BusinessGoal goal,
        string setId,
        IReadOnlyList<PlanStep> setSteps,
        int pages,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var have = setSteps.Select(PageOf).ToHashSet();
        var created = 0;
        for (var page = 1; page <= pages; page++)
        {
            if (have.Contains(page))
            {
                continue;
            }

            await EnqueueSetAsync(goal, setId, page, now, cancellationToken);
            created++;
        }

        return created;
    }

    private async Task<int> EnqueueFirstHierarchyPagesAsync(
        BusinessGoal goal,
        IReadOnlyList<string> partyUins,
        IReadOnlyList<PlanStep> hierarchy,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var started = hierarchy.Select(UinOf).ToHashSet(StringComparer.Ordinal);
        var created = 0;
        foreach (var uin in partyUins)
        {
            if (uin.Length == 0 || started.Contains(uin))
            {
                continue;
            }

            await EnqueueHierarchyAsync(goal, uin, 1, now, cancellationToken);
            created++;
        }

        return created;
    }

    private async Task<int> EnqueueRemainingHierarchyPagesAsync(
        BusinessGoal goal,
        IReadOnlyList<string> partyUins,
        IReadOnlyList<PlanStep> hierarchy,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var created = 0;
        foreach (var uin in partyUins)
        {
            var own = hierarchy.Where(s => string.Equals(UinOf(s), uin, StringComparison.Ordinal)).ToList();
            var pages = own.Count == 0 ? 1 : MaxPages(own);
            var have = own.Select(PageOf).ToHashSet();
            for (var page = 1; page <= pages; page++)
            {
                if (have.Contains(page))
                {
                    continue;
                }

                await EnqueueHierarchyAsync(goal, uin, page, now, cancellationToken);
                created++;
            }
        }

        return created;
    }

    private Task EnqueueSetAsync(
        BusinessGoal goal,
        string setId,
        int page,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var planned = JsonSerializer.Serialize(new { setId, page, size = DuplicateSearchTask.PageSize });
        return EnqueueAsync(
            goal,
            GiisMethodPair.SendGetBatch,
            planned,
            "setId:" + page.ToString(CultureInfo.InvariantCulture),
            $"{GoalTypes.DuplicateSearch}|{goal.Id:N}|{GiisMethodPair.SendGetBatch}|{page}",
            setId,
            wave: 0,
            now,
            cancellationToken);
    }

    private Task EnqueueHierarchyAsync(
        BusinessGoal goal,
        string uin,
        int page,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var planned = JsonSerializer.Serialize(new
        {
            uin,
            relation = DuplicateSearchTask.Relation,
            page,
            size = DuplicateSearchTask.PageSize,
        });
        return EnqueueAsync(
            goal,
            GiisMethodPair.SendGetBatchHierarchy,
            planned,
            "child:" + page.ToString(CultureInfo.InvariantCulture),
            $"{GoalTypes.DuplicateSearch}|{goal.Id:N}|{GiisMethodPair.SendGetBatchHierarchy}|{uin}|{page}",
            uin,
            wave: 1,
            now,
            cancellationToken);
    }

    private async Task EnqueueAsync(
        BusinessGoal goal,
        string method,
        string planned,
        string requestId,
        string idempotencyKey,
        string sourceDocument,
        int wave,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var requestGuid = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        await steps.AddAsync(
            new PlanStep
            {
                Id = stepId,
                BusinessGoalId = goal.Id,
                WaveNumber = wave,
                MethodName = method,
                PlannedParamsJson = planned,
                GiisRequestId = requestGuid,
                Status = PlanStepStatus.Dispatched,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await requests.AddAsync(
            new GiisRequest
            {
                Id = requestGuid,
                MethodName = method,
                SourceDocument = sourceDocument,
                RequestId = requestId,
                IdempotencyKey = idempotencyKey,
                Status = GiisRequestStatus.New,
                IsMutating = false,
                PlanStepId = stepId,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
    }

    private static bool IsInFlight(PlanStep step) =>
        step.Status is PlanStepStatus.Planned or PlanStepStatus.Dispatched;

    private static int MaxPages(IReadOnlyList<PlanStep> done)
    {
        var pages = 1;
        foreach (var step in done)
        {
            pages = Math.Max(pages, ReadObserved(step).Pages);
        }

        return pages;
    }

    private static int PageOf(PlanStep step) => ReadPlan(step).Page;

    private static string UinOf(PlanStep step) => ReadPlan(step).Uin;

    private static List<string> Uins(IReadOnlyList<PlanStep> setSteps) =>
        setSteps
            .SelectMany(ReadBatches)
            .Select(x => x.Uin.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<DuplicateCandidate> ReadBatches(PlanStep step) =>
        ReadObserved(step).Batches;

    private static (int Page, string Uin) ReadPlan(PlanStep step)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(step.PlannedParamsJson) ? "{}" : step.PlannedParamsJson);
        var root = doc.RootElement;
        var page = root.TryGetProperty("page", out var pageEl) && pageEl.TryGetInt32(out var number) && number > 0
            ? number
            : 1;
        var uin = root.TryGetProperty("uin", out var uinEl) ? uinEl.GetString() ?? string.Empty : string.Empty;
        return (page, uin);
    }

    private static Observed ReadObserved(PlanStep step)
    {
        if (string.IsNullOrWhiteSpace(step.ObservedResultJson))
        {
            return new Observed(1, []);
        }

        try
        {
            using var doc = JsonDocument.Parse(step.ObservedResultJson);
            var root = doc.RootElement;
            var pages = root.TryGetProperty("pages", out var pagesEl) && pagesEl.TryGetInt32(out var count) && count > 0
                ? count
                : 1;
            var batches = new List<DuplicateCandidate>();
            if (root.TryGetProperty("batches", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var uin = item.TryGetProperty("uin", out var uinEl) ? uinEl.GetString() ?? string.Empty : string.Empty;
                    var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                    var description = item.TryGetProperty("description", out var descriptionEl)
                        ? descriptionEl.GetString() ?? string.Empty
                        : string.Empty;
                    long? weight = item.TryGetProperty("weight", out var weightEl) && weightEl.TryGetInt64(out var stone)
                        ? stone
                        : null;
                    batches.Add(new DuplicateCandidate(description, uin, name, weight));
                }
            }

            return new Observed(pages, batches);
        }
        catch (JsonException)
        {
            return new Observed(1, []);
        }
    }

    private static void Save(BusinessGoal goal, DuplicateSearchSnapshot snapshot, DateTimeOffset now)
    {
        goal.TargetParamsJson = snapshot.ToJson();
        goal.UpdatedAt = now;
    }

    private sealed record Observed(int Pages, IReadOnlyList<DuplicateCandidate> Batches);
}
