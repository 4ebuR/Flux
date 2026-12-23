using System.Text.Json;
using Flux.Application;
using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Планировщик LotLoad: Get → scale used-weight в снимке → SendBatch пачками.
/// Перед повтором SendBatch читает детей ведомости. Без SOAP.
/// </summary>
public sealed class LotLoadPlanner(
    IPlanStepRepository steps,
    IGiisRequestRepository requests,
    IGiisMethodRepository methods,
    IBatchRepository batches,
    ILotOverlay overlay,
    IClock clock,
    LotLoadOptions options) : IGoalPlanner
{
    /// <inheritdoc />
    public string GoalType => GoalTypes.LotLoad;

    /// <inheritdoc />
    public async Task ProgressAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
    {
        if (goal.Status is BusinessGoalStatus.Completed or BusinessGoalStatus.Failed or BusinessGoalStatus.Stopped
            or BusinessGoalStatus.Waiting)
        {
            return;
        }

        var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        if (!snapshot.HasParent)
        {
            return;
        }

        var now = clock.UtcNow;
        var stage = snapshot.OverlayLotDone ? LotLoadStageNames.GetBatch : LotLoadStageNames.LotOverlay;
        try
        {
            var existing = await steps.ListByGoalIdAsync(goal.Id, cancellationToken);
            if (existing.Any(s => s.Status is PlanStepStatus.Planned or PlanStepStatus.Dispatched))
            {
                return;
            }

            ClearTickFailure(goal, snapshot, now);

            if (LotLoadPacketFacts.MissingPacketsError(snapshot) is { } missing)
            {
                Fail(goal, snapshot, now, missing, holdWriteBack: true);
                return;
            }

            if (!snapshot.OverlayLotDone)
            {
                stage = LotLoadStageNames.LotOverlay;
                await overlay.WriteParentLotAsync(snapshot.ToJson(), cancellationToken);
                snapshot.OverlayLotDone = true;
                SaveSnapshot(goal, snapshot, now);
            }

            var getStep = existing.FirstOrDefault(s => s.MethodName == GiisMethodPair.SendGetBatch);
            if (getStep is null)
            {
                stage = LotLoadStageNames.GetBatch;
                await DispatchGetAsync(goal, snapshot, now, cancellationToken);
                return;
            }

            if (getStep.Status == PlanStepStatus.Failed)
            {
                Fail(goal, snapshot, now, "SendGetBatch failed");
                return;
            }

            if (getStep.Status != PlanStepStatus.Completed)
            {
                return;
            }

            if (!snapshot.ObservedWeightApplied)
            {
                stage = LotLoadStageNames.Mass;
                if (!TryApplyGetWeight(snapshot, getStep.ObservedResultJson))
                {
                    Fail(goal, snapshot, now, "Массы в ГИИС недостаточно для создания ИНП");
                    return;
                }

                snapshot.ObservedWeightApplied = true;
                SaveSnapshot(goal, snapshot, now);
                await EnsureParentBatchAsync(goal, snapshot, TryReadWeight(getStep.ObservedResultJson), now, cancellationToken);
            }

            if (!snapshot.OverlayPacketsDone)
            {
                stage = LotLoadStageNames.Packets;
                await overlay.WritePacketsAsync(snapshot.ToJson(), cancellationToken);
                snapshot.OverlayPacketsDone = true;
                SaveSnapshot(goal, snapshot, now);
            }

            stage = LotLoadStageNames.CheckSend;
            var applied = ApplySendOutcomes(snapshot, existing);
            if (applied.Count > 0)
            {
                stage = LotLoadStageNames.Packets;
                await overlay.WritePacketsAsync(snapshot.ToJson(), cancellationToken);
                await RecordPacketLineageAsync(goal, snapshot, applied, now, cancellationToken);
                SaveSnapshot(goal, snapshot, now);
            }

            var pending = OpenPackets(snapshot);
            if (pending.Count == 0)
            {
                if (snapshot.Packets.Count == 0)
                {
                    Fail(goal, snapshot, now, LotLoadPacketFacts.MissingPacketsError(snapshot) ?? "Пакеты не найдены.", holdWriteBack: true);
                    return;
                }

                goal.Status = BusinessGoalStatus.Completed;
                SaveSnapshot(goal, snapshot, now);
                return;
            }

            if (!existing.Any(s => s.MethodName == GiisMethodPair.SendBatch))
            {
                stage = LotLoadStageNames.Send;
                await DispatchSendWaveAsync(goal, snapshot, pending, existing, now, cancellationToken);
                return;
            }

            if (!snapshot.ChildLookupDone)
            {
                stage = LotLoadStageNames.Lookup;
                var lookup = await EnsureChildLookupAsync(goal, snapshot, existing, now, cancellationToken);
                if (lookup == ChildLookup.Failed)
                {
                    Fail(goal, snapshot, now, "Не удалось прочитать детей ведомости");
                    return;
                }

                if (lookup == ChildLookup.Waiting)
                {
                    goal.Status = BusinessGoalStatus.Executing;
                    SaveSnapshot(goal, snapshot, now);
                    return;
                }

                var found = ApplyChildMatches(snapshot, existing);
                snapshot.ChildLookupDone = true;
                if (found.Count > 0 || snapshot.Packets.Any(packet => packet.RegistrationBlocked))
                {
                    await overlay.WritePacketsAsync(snapshot.ToJson(), cancellationToken);
                }

                if (found.Count > 0)
                {
                    await RecordPacketLineageAsync(goal, snapshot, found, now, cancellationToken);
                }

                SaveSnapshot(goal, snapshot, now);
                pending = OpenPackets(snapshot);
                if (pending.Count == 0)
                {
                    if (snapshot.Packets.Count == 0)
                    {
                        Fail(goal, snapshot, now, LotLoadPacketFacts.MissingPacketsError(snapshot) ?? "Пакеты не найдены.", holdWriteBack: true);
                        return;
                    }

                    goal.Status = BusinessGoalStatus.Completed;
                    SaveSnapshot(goal, snapshot, now);
                    return;
                }
            }

            var sendable = pending.Where(p => !p.RegistrationBlocked).ToList();
            if (sendable.Count == 0)
            {
                var detail = pending.Select(p => p.LastError).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));
                Fail(goal, snapshot, now, detail ?? "Номер пакета найден в ГИИС больше одного раза");
                return;
            }

            if (snapshot.ChildRetryDispatched)
            {
                var detail = sendable.Select(p => p.LastError).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));
                Fail(goal, snapshot, now, detail ?? "SendBatch failed");
                return;
            }

            stage = LotLoadStageNames.Send;
            snapshot.ChildRetryDispatched = true;
            await DispatchSendWaveAsync(goal, snapshot, sendable, existing, now, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RecordTickFailure(goal, snapshot, stage, ex, now);
        }
    }

    private async Task<bool> DispatchSendWaveAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<LotLoadPacketSnapshot> pending,
        IReadOnlyList<PlanStep> existing,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var method = await methods.GetByNameAsync(GiisMethodPair.SendBatch, cancellationToken);
        var maxObjects = Math.Max(1, method?.MaxObjects ?? 50);
        var mutating = method?.IsMutating ?? true;
        var nextWave = existing.Count == 0 ? 1 : existing.Max(s => s.WaveNumber) + 1;
        var dispatched = 0;
        foreach (var chunk in Chunk(pending, maxObjects))
        {
            if (await DispatchSendAsync(goal, snapshot, chunk, nextWave, mutating, now, cancellationToken))
            {
                dispatched++;
                nextWave++;
            }
        }

        if (dispatched == 0)
        {
            Fail(goal, snapshot, now, "SendBatch not dispatched");
            return false;
        }

        goal.Status = BusinessGoalStatus.Executing;
        SaveSnapshot(goal, snapshot, now);
        return true;
    }

    private async Task DispatchGetAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var key = LotLoadIdempotency.GetBatch(snapshot.TaskGuid, snapshot.ParentInp!);
        if (await requests.GetByIdempotencyKeyAsync(key, cancellationToken) is not null)
        {
            goal.Status = BusinessGoalStatus.Executing;
            SaveSnapshot(goal, snapshot, now);
            return;
        }

        var stepId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var step = NewStep(
            stepId,
            goal.Id,
            0,
            GiisMethodPair.SendGetBatch,
            JsonUin(snapshot.ParentInp!),
            requestId,
            now);
        var request = NewRequest(
            requestId,
            stepId,
            GiisMethodPair.SendGetBatch,
            snapshot.TaskGuid,
            LotLoadIdempotency.RequestIdOf(key),
            key,
            isMutating: false,
            goal.IsManual,
            now);
        await steps.AddAsync(step, cancellationToken);
        await requests.AddAsync(request, cancellationToken);
        goal.Status = BusinessGoalStatus.Executing;
        SaveSnapshot(goal, snapshot, now);
    }

    private async Task<bool> DispatchSendAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<LotLoadPacketSnapshot> chunk,
        int wave,
        bool isMutating,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var ids = chunk.Select(p => p.PacketGuid).ToList();
        var key = LotLoadIdempotency.SendBatch(snapshot.TaskGuid, ids);
        if (await requests.GetByIdempotencyKeyAsync(key, cancellationToken) is not null)
        {
            return false;
        }

        var stepId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var planned = JsonSerializer.Serialize(new
        {
            parentInp = snapshot.ParentInp,
            items = chunk.Select(p => new
            {
                index = p.PacketGuid.ToString("D"),
                remains = options.Remains ? "true" : "false",
                name = p.Name ?? p.PacketGuid.ToString("D"),
                description = p.Number,
                type = options.Type,
                subType = string.IsNullOrWhiteSpace(p.SubType) ? options.SubType : p.SubType,
                phase = options.Phase,
                process = options.Process,
                okpd2 = options.Okpd2,
                tnved = options.Tnved,
                uom = options.Uom,
                gemType = options.GemType,
                classCode = p.ClassCode,
                owner = new
                {
                    idTop = options.Owner.IdTop,
                    ogrn = options.Owner.Ogrn,
                    inn = options.Owner.Inn,
                    kpp = options.Owner.Kpp,
                },
                quantity = p.Quantity,
                weightCt = p.WeightCt,
                usedWeightCt = p.UsedWeightCt,
                cost = p.Cost,
                costType = options.CostType,
                currency = options.Currency,
                rateVat = options.RateVat,
            }).ToArray(),
        }, FluxJson.Options);
        var step = NewStep(stepId, goal.Id, wave, GiisMethodPair.SendBatch, planned, requestId, now);
        var request = NewRequest(
            requestId,
            stepId,
            GiisMethodPair.SendBatch,
            snapshot.TaskGuid,
            LotLoadIdempotency.RequestIdOf(key),
            key,
            isMutating,
            goal.IsManual,
            now);
        await steps.AddAsync(step, cancellationToken);
        await requests.AddAsync(request, cancellationToken);
        return true;
    }

    private async Task EnsureParentBatchAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        decimal? weightCt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var inp = snapshot.ParentInp!;
        if (await batches.GetVersionByInpAsync(inp, cancellationToken) is not null)
        {
            return;
        }

        var batch = new Batch
        {
            Id = Guid.NewGuid(),
            SourceDocument = snapshot.LotGuid,
            CreatedAt = now,
        };
        await batches.AddAsync(batch, cancellationToken);
        await batches.AddVersionAsync(
            new BatchVersion
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                Inp = inp,
                Weight = weightCt ?? 0m,
                IsCurrent = true,
                ProducedByStepId = null,
                FetchedAt = now,
            },
            cancellationToken);
        goal.BatchId = batch.Id;
    }

    private async Task RecordPacketLineageAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PacketOutcome> applied,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await EnsureParentBatchAsync(goal, snapshot, weightCt: null, now, cancellationToken);
        var parent = await batches.GetVersionByInpAsync(snapshot.ParentInp!, cancellationToken);
        if (parent is null)
        {
            return;
        }

        foreach (var outcome in applied.Where(x => !string.IsNullOrWhiteSpace(x.Inp)))
        {
            if (await batches.GetVersionByInpAsync(outcome.Inp!, cancellationToken) is not null)
            {
                continue;
            }

            var packet = snapshot.Packets.FirstOrDefault(p => p.PacketGuid == outcome.PacketGuid);
            var batch = new Batch
            {
                Id = Guid.NewGuid(),
                SourceDocument = outcome.PacketGuid.ToString("D"),
                CreatedAt = now,
            };
            await batches.AddAsync(batch, cancellationToken);
            var version = new BatchVersion
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                Inp = outcome.Inp!,
                Weight = packet?.WeightCt ?? 0m,
                IsCurrent = true,
                ProducedByStepId = outcome.StepId,
                FetchedAt = now,
            };
            await batches.AddVersionAsync(version, cancellationToken);
            await batches.AddLineageAsync(
                new BatchLineage
                {
                    ParentVersionId = parent.Id,
                    ChildVersionId = version.Id,
                },
                cancellationToken);
        }
    }

    private async Task<ChildLookup> EnsureChildLookupAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PlanStep> existing,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var pages = existing.Where(s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy).ToList();
        if (pages.Count == 0)
        {
            await DispatchChildPageAsync(goal, snapshot, page: 1, NextWave(existing), now, cancellationToken);
            return ChildLookup.Waiting;
        }

        if (pages.Any(s => s.Status == PlanStepStatus.Failed))
        {
            return ChildLookup.Failed;
        }

        if (pages.Any(s => s.Status is not PlanStepStatus.Completed and not PlanStepStatus.PartialSuccess))
        {
            return ChildLookup.Waiting;
        }

        var total = 1;
        var have = new HashSet<int>();
        foreach (var step in pages)
        {
            var read = DuplicateSearchObserved.Read(step.ObservedResultJson);
            if (read.Pages > total)
            {
                total = read.Pages;
            }

            var page = ReadPage(step.PlannedParamsJson);
            if (page >= 1)
            {
                have.Add(page);
            }
        }

        var missing = Enumerable.Range(1, total).Where(page => !have.Contains(page)).ToList();
        if (missing.Count == 0)
        {
            return ChildLookup.Ready;
        }

        var wave = NextWave(existing);
        foreach (var page in missing)
        {
            await DispatchChildPageAsync(goal, snapshot, page, wave, now, cancellationToken);
        }

        return ChildLookup.Waiting;
    }

    private async Task DispatchChildPageAsync(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        int page,
        int wave,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var parent = snapshot.ParentInp!;
        var key = LotLoadIdempotency.ChildPage(snapshot.TaskGuid, parent, page);
        if (await requests.GetByIdempotencyKeyAsync(key, cancellationToken) is not null)
        {
            return;
        }

        var stepId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var planned = JsonSerializer.Serialize(
            new
            {
                uin = parent,
                relation = DuplicateSearchTask.Relation,
                page,
                size = DuplicateSearchTask.PageSize,
            },
            FluxJson.Options);
        var step = NewStep(
            stepId,
            goal.Id,
            wave,
            GiisMethodPair.SendGetBatchHierarchy,
            planned,
            requestId,
            now);
        var request = NewRequest(
            requestId,
            stepId,
            GiisMethodPair.SendGetBatchHierarchy,
            snapshot.TaskGuid,
            LotLoadIdempotency.RequestIdOf(key),
            key,
            isMutating: false,
            goal.IsManual,
            now);
        await steps.AddAsync(step, cancellationToken);
        await requests.AddAsync(request, cancellationToken);
    }

    private static List<PacketOutcome> ApplyChildMatches(LotLoadSnapshot snapshot, IReadOnlyList<PlanStep> existing)
    {
        var hits = new List<ChildHit>();
        foreach (var step in existing.Where(s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy))
        {
            foreach (var batch in DuplicateSearchObserved.Read(step.ObservedResultJson).Batches)
            {
                var description = batch.Description.Trim();
                var uin = batch.Uin.Trim();
                if (description.Length == 0 || uin.Length == 0)
                {
                    continue;
                }

                hits.Add(new ChildHit(description, uin, step.Id));
            }
        }

        var byNumber = hits
            .GroupBy(hit => hit.Description, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var applied = new List<PacketOutcome>();
        foreach (var packet in OpenPackets(snapshot))
        {
            if (string.IsNullOrWhiteSpace(packet.Number)
                || !byNumber.TryGetValue(packet.Number.Trim(), out var group))
            {
                continue;
            }

            var uins = group.Select(hit => hit.Uin).Distinct(StringComparer.Ordinal).ToList();
            if (uins.Count > 1)
            {
                packet.RegistrationBlocked = true;
                packet.LastError = "Номер пакета найден в ГИИС больше одного раза";
                continue;
            }

            packet.Inp = uins[0];
            packet.LastError = null;
            packet.RegistrationBlocked = false;
            applied.Add(new PacketOutcome(packet.PacketGuid, group[0].StepId, uins[0], Error: null));
        }

        return applied;
    }

    private static List<LotLoadPacketSnapshot> OpenPackets(LotLoadSnapshot snapshot) =>
        snapshot.Packets.Where(packet => string.IsNullOrWhiteSpace(packet.Inp)).ToList();

    private static int NextWave(IReadOnlyList<PlanStep> existing) =>
        existing.Count == 0 ? 1 : existing.Max(step => step.WaveNumber) + 1;

    private static int ReadPage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return 0;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("page", out var page) && page.TryGetInt32(out var number)
                ? number
                : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    private static List<PacketOutcome> ApplySendOutcomes(LotLoadSnapshot snapshot, IReadOnlyList<PlanStep> existing)
    {
        var applied = new List<PacketOutcome>();
        foreach (var step in existing.Where(s => s.MethodName == GiisMethodPair.SendBatch))
        {
            if (string.IsNullOrWhiteSpace(step.ObservedResultJson))
            {
                continue;
            }

            using var doc = JsonDocument.Parse(step.ObservedResultJson);
            if (doc.RootElement.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in success.EnumerateArray())
                {
                    var index = item.TryGetProperty("index", out var i) ? i.GetString() : null;
                    var inp = item.TryGetProperty("inp", out var p) ? p.GetString() : null;
                    if (string.IsNullOrWhiteSpace(index)
                        || string.IsNullOrWhiteSpace(inp)
                        || !Guid.TryParse(index, out var id))
                    {
                        continue;
                    }

                    var packet = snapshot.Packets.FirstOrDefault(x => x.PacketGuid == id);
                    if (packet is null || string.Equals(packet.Inp, inp, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    packet.Inp = inp;
                    packet.LastError = null;
                    applied.Add(new PacketOutcome(id, step.Id, inp, Error: null));
                }
            }

            if (doc.RootElement.TryGetProperty("failure", out var failure) && failure.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in failure.EnumerateArray())
                {
                    var index = item.TryGetProperty("index", out var i) ? i.GetString() : null;
                    var message = item.TryGetProperty("message", out var m) ? m.GetString() : null;
                    if (string.IsNullOrWhiteSpace(index)
                        || string.IsNullOrWhiteSpace(message)
                        || !Guid.TryParse(index, out var id))
                    {
                        continue;
                    }

                    var packet = snapshot.Packets.FirstOrDefault(x => x.PacketGuid == id);
                    if (packet is null || !string.IsNullOrWhiteSpace(packet.Inp))
                    {
                        continue;
                    }

                    if (string.Equals(packet.LastError, message, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    packet.LastError = message;
                    applied.Add(new PacketOutcome(id, step.Id, Inp: null, message));
                }
            }
        }

        return applied;
    }

    private static bool TryApplyGetWeight(LotLoadSnapshot snapshot, string? observedJson)
    {
        var weightCt = TryReadWeight(observedJson);
        return weightCt is not null && LotLoadUsedWeight.TryFit(snapshot.Packets, weightCt.Value);
    }

    private static decimal? TryReadWeight(string? observedJson)
    {
        if (string.IsNullOrWhiteSpace(observedJson))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(observedJson);
        if (!doc.RootElement.TryGetProperty("weightCt", out var weightEl)
            || !weightEl.TryGetDecimal(out var weightCt))
        {
            return null;
        }

        return weightCt;
    }

    private static void Fail(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        DateTimeOffset now,
        string error,
        bool holdWriteBack = false)
    {
        snapshot.LastError = error;
        snapshot.FailedStage = null;
        snapshot.HoldWriteBack = holdWriteBack;
        goal.Status = BusinessGoalStatus.Failed;
        SaveSnapshot(goal, snapshot, now);
    }

    private static void ClearTickFailure(BusinessGoal goal, LotLoadSnapshot snapshot, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(snapshot.FailedStage))
        {
            return;
        }

        snapshot.LastError = null;
        snapshot.FailedStage = null;
        SaveSnapshot(goal, snapshot, now);
    }

    private static void RecordTickFailure(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        string stage,
        Exception ex,
        DateTimeOffset now)
    {
        snapshot.LastError = TickErrorText(ex);
        snapshot.FailedStage = stage;
        SaveSnapshot(goal, snapshot, now);
    }

    private static string TickErrorText(Exception ex)
    {
        var text = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message.Trim();
        if (ex.InnerException is { } inner
            && !string.IsNullOrWhiteSpace(inner.Message)
            && !text.Contains(inner.Message.Trim(), StringComparison.Ordinal))
        {
            text = text + " " + inner.Message.Trim();
        }

        return text;
    }

    private static void SaveSnapshot(BusinessGoal goal, LotLoadSnapshot snapshot, DateTimeOffset now)
    {
        goal.TargetParamsJson = snapshot.ToJson();
        goal.UpdatedAt = now;
    }

    private static PlanStep NewStep(
        Guid id,
        Guid goalId,
        int wave,
        string method,
        string planned,
        Guid requestId,
        DateTimeOffset now) =>
        new()
        {
            Id = id,
            BusinessGoalId = goalId,
            WaveNumber = wave,
            MethodName = method,
            PlannedParamsJson = planned,
            GiisRequestId = requestId,
            Status = PlanStepStatus.Dispatched,
            CreatedAt = now,
            UpdatedAt = now,
        };

    private static GiisRequest NewRequest(
        Guid id,
        Guid stepId,
        string method,
        string taskGuid,
        string requestId,
        string idempotencyKey,
        bool isMutating,
        bool isManual,
        DateTimeOffset now) =>
        new()
        {
            Id = id,
            MethodName = method,
            SourceDocument = taskGuid,
            RequestId = requestId,
            IdempotencyKey = idempotencyKey,
            Status = GiisRequestStatus.New,
            IsMutating = isMutating,
            IsManual = isManual,
            PlanStepId = stepId,
            CreatedAt = now,
            UpdatedAt = now,
        };

    private static string JsonUin(string uin) =>
        JsonSerializer.Serialize(new { uin }, FluxJson.Options);

    private static IEnumerable<List<T>> Chunk<T>(IReadOnlyList<T> items, int size)
    {
        for (var i = 0; i < items.Count; i += size)
        {
            yield return items.Skip(i).Take(size).ToList();
        }
    }

    private sealed record PacketOutcome(Guid PacketGuid, Guid StepId, string? Inp, string? Error);

    private sealed record ChildHit(string Description, string Uin, Guid StepId);

    private enum ChildLookup
    {
        Waiting,
        Ready,
        Failed,
    }
}
