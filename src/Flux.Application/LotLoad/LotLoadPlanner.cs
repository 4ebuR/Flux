using System.Text.Encodings.Web;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Планировщик LotLoad: Get → scale used-weight в снимке → SendBatch пачками. Без SOAP.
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

    private static readonly JsonSerializerOptions PlannedJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
        var existing = await steps.ListByGoalIdAsync(goal.Id, cancellationToken);
        if (existing.Any(s => s.Status is PlanStepStatus.Planned or PlanStepStatus.Dispatched))
        {
            return;
        }

        if (!snapshot.OverlayLotDone)
        {
            await overlay.WriteParentLotAsync(snapshot.ToJson(), cancellationToken);
            snapshot.OverlayLotDone = true;
            SaveSnapshot(goal, snapshot, now);
        }

        var getStep = existing.FirstOrDefault(s => s.MethodName == GiisMethodPair.SendGetBatch);
        if (getStep is null)
        {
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
            await overlay.WritePacketsAsync(snapshot.ToJson(), cancellationToken);
            snapshot.OverlayPacketsDone = true;
            SaveSnapshot(goal, snapshot, now);
        }

        var applied = ApplySendOutcomes(snapshot, existing);
        if (applied.Count > 0)
        {
            await overlay.WritePacketsAsync(snapshot.ToJson(), cancellationToken);
            await RecordPacketLineageAsync(goal, snapshot, applied, now, cancellationToken);
            SaveSnapshot(goal, snapshot, now);
        }

        var pending = snapshot.Packets.Where(p => string.IsNullOrWhiteSpace(p.Inp)).ToList();
        if (pending.Count == 0)
        {
            goal.Status = BusinessGoalStatus.Completed;
            SaveSnapshot(goal, snapshot, now);
            return;
        }

        if (existing.Any(s =>
                s.MethodName == GiisMethodPair.SendBatch
                && s.Status is PlanStepStatus.Failed
                && !HasPartialSuccess(s)))
        {
            var detail = pending.Select(p => p.LastError).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));
            Fail(goal, snapshot, now, detail ?? "SendBatch failed");
            return;
        }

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
            return;
        }

        goal.Status = BusinessGoalStatus.Executing;
        SaveSnapshot(goal, snapshot, now);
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
        }, PlannedJson);
        var step = NewStep(stepId, goal.Id, wave, GiisMethodPair.SendBatch, planned, requestId, now);
        var request = NewRequest(
            requestId,
            stepId,
            GiisMethodPair.SendBatch,
            snapshot.TaskGuid,
            LotLoadIdempotency.RequestIdOf(key),
            key,
            isMutating,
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

    private static bool HasPartialSuccess(PlanStep step) =>
        step.Status == PlanStepStatus.PartialSuccess
        || (!string.IsNullOrWhiteSpace(step.ObservedResultJson)
            && step.ObservedResultJson.Contains("\"inp\"", StringComparison.Ordinal));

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

    private static void Fail(BusinessGoal goal, LotLoadSnapshot snapshot, DateTimeOffset now, string error)
    {
        snapshot.LastError = error;
        goal.Status = BusinessGoalStatus.Failed;
        SaveSnapshot(goal, snapshot, now);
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
            PlanStepId = stepId,
            CreatedAt = now,
            UpdatedAt = now,
        };

    private static string JsonUin(string uin) =>
        JsonSerializer.Serialize(new { uin });

    private static IEnumerable<List<T>> Chunk<T>(IReadOnlyList<T> items, int size)
    {
        for (var i = 0; i < items.Count; i += size)
        {
            yield return items.Skip(i).Take(size).ToList();
        }
    }

    private sealed record PacketOutcome(Guid PacketGuid, Guid StepId, string? Inp, string? Error);
}
