using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class LotLoadUsedWeightTests
{
    [Fact]
    public void TryFit_ScalesWhenGiisIsShort()
    {
        var packets = new List<LotLoadPacketSnapshot>
        {
            new() { PacketGuid = Guid.NewGuid(), UsedWeightCt = 6m, WeightCt = 2m },
            new() { PacketGuid = Guid.NewGuid(), UsedWeightCt = 6m, WeightCt = 2m },
        };
        Assert.True(LotLoadUsedWeight.TryFit(packets, 10m));
        Assert.Equal(10m, packets.Sum(p => p.UsedWeightCt));
    }

    [Fact]
    public void TryFit_FailsWhenGiisZero()
    {
        var packets = new List<LotLoadPacketSnapshot>
        {
            new() { PacketGuid = Guid.NewGuid(), UsedWeightCt = 1m, WeightCt = 1m },
        };
        Assert.False(LotLoadUsedWeight.TryFit(packets, 0m));
    }
}

public class LotLoadPlannerTests
{
    [Fact]
    public async Task Progress_WithoutParent_DoesNothing()
    {
        var goal = Goal(new LotLoadSnapshot { TaskGuid = "t1", LotGuid = "l1" });
        var fx = new PlannerFakes();
        await fx.Planner.ProgressAsync(goal);
        Assert.Empty(fx.Steps.Items);
        Assert.Equal(BusinessGoalStatus.Planning, goal.Status);
    }

    [Fact]
    public async Task Progress_NoPackets_FailsGoal()
    {
        var goal = Goal(new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
        });
        var fx = new PlannerFakes();
        await fx.Planner.ProgressAsync(goal);
        var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.Equal("Пакеты не найдены.", snapshot.LastError);
        Assert.True(snapshot.HoldWriteBack);
        Assert.Empty(fx.Steps.Items);
        Assert.Equal(0, fx.Overlay.LotWrites);
    }

    [Fact]
    public async Task Progress_AllState100_FailsWithCount()
    {
        var goal = Goal(new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            DiamondFoundCount = 4,
            DiamondSkippedStateCount = 4,
        });
        var fx = new PlannerFakes();
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.Equal(
            "Пакеты не найдены: все камни в статусе 100. Пропущено: 4.",
            LotLoadSnapshot.Parse(goal.TargetParamsJson).LastError);
    }

    [Fact]
    public async Task Progress_AllPacketsHaveInp_CompletesWithoutSend()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 1m);
        packet.Inp = "UIN_P1";
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            ObservedWeightApplied = true,
            Packets = [packet],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            ObservedResultJson = """{"weightCt":10.0}""",
        });
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Completed, goal.Status);
        Assert.DoesNotContain(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch);
    }

    [Fact]
    public async Task Progress_WithParent_CreatesGetBatch()
    {
        var goal = Goal(new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            Packets = [Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 1m)],
        });
        var fx = new PlannerFakes();
        await fx.Planner.ProgressAsync(goal);
        Assert.Single(fx.Steps.Items);
        Assert.Equal(GiisMethodPair.SendGetBatch, fx.Steps.Items[0].MethodName);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
        Assert.Contains("uin:UIN_PARENT", fx.Requests.Items[0].IdempotencyKey, StringComparison.Ordinal);
        Assert.Equal(1, fx.Overlay.LotWrites);
    }

    [Fact]
    public async Task Progress_GetCompleted_CreatesSendBatch()
    {
        var p1 = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            Packets = [p1],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        var get = new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            ObservedResultJson = """{"weightCt":10.0}""",
            WaveNumber = 0,
        };
        fx.Steps.Items.Add(get);
        await fx.Planner.ProgressAsync(goal);
        Assert.Contains(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch);
        Assert.True(LotLoadSnapshot.Parse(goal.TargetParamsJson).OverlayPacketsDone);
        Assert.Equal(1, fx.Overlay.PacketWrites);
        Assert.Contains(fx.Batches.Versions, v => v.Inp == "UIN_PARENT" && v.ProducedByStepId == null);
        Assert.Equal(snapshot.LotGuid, fx.Batches.Items[0].SourceDocument);
    }

    [Fact]
    public async Task Progress_GetWeightTooSmall_FailsGoal()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            Packets = [Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 5m)],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            ObservedResultJson = """{"weightCt":0}""",
        });
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.DoesNotContain(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch);
        Assert.Equal("Массы в ГИИС недостаточно для создания ИНП", LotLoadSnapshot.Parse(goal.TargetParamsJson).LastError);
    }

    [Fact]
    public async Task Progress_WithParent_SecondTickDoesNotDuplicateGet()
    {
        var goal = Goal(new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            Packets = [Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 1m)],
        });
        var fx = new PlannerFakes();
        await fx.Planner.ProgressAsync(goal);
        await fx.Planner.ProgressAsync(goal);
        Assert.Single(fx.Steps.Items);
        Assert.Single(fx.Requests.Items);
    }

    [Fact]
    public async Task Progress_MaxObjectsOne_SplitsSendBatch()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            Packets =
            [
                Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m),
                Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2", 0.3m),
            ],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes(maxObjects: 1);
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            ObservedResultJson = """{"weightCt":10.0}""",
            WaveNumber = 0,
        });
        await fx.Planner.ProgressAsync(goal);
        var sends = fx.Steps.Items.Where(s => s.MethodName == GiisMethodPair.SendBatch).ToList();
        Assert.Equal(2, sends.Count);
        Assert.Contains("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", sends[0].PlannedParamsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2", sends[0].PlannedParamsJson, StringComparison.Ordinal);
        Assert.Contains("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2", sends[1].PlannedParamsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", sends[1].PlannedParamsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Progress_SendBatchFailed_ReadsChildrenBeforeRetry()
    {
        var p1 = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            OverlayPacketsDone = true,
            ObservedWeightApplied = true,
            Packets = [p1],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
        Assert.Contains(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy);
        Assert.Equal(1, fx.Steps.Items.Count(s => s.MethodName == GiisMethodPair.SendBatch));
        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Equal("reject", after.Packets[0].LastError);
        Assert.False(after.ChildLookupDone);
        Assert.Equal(1, fx.Overlay.PacketWrites);
    }

    [Fact]
    public async Task Progress_PartialSuccess_PlansOnlyFailedPackets()
    {
        var p1 = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        var p2 = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2", 0.3m);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            OverlayPacketsDone = true,
            ObservedWeightApplied = true,
            Packets = [p1, p2],
        };
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendBatch,
            Status = PlanStepStatus.PartialSuccess,
            WaveNumber = 1,
            ObservedResultJson =
                """{"success":[{"index":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1","inp":"UIN_P1"}],"failure":[{"index":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2","message":"x"}]}""",
        });
        await fx.Planner.ProgressAsync(goal);
        Assert.Contains(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy);
        Assert.DoesNotContain(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch && s.WaveNumber == 2);
        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Equal("UIN_P1", after.Packets[0].Inp);
        Assert.Equal("x", after.Packets[1].LastError);
        Assert.Equal(1, fx.Overlay.PacketWrites);
        Assert.Single(fx.Batches.Lineages);
        Assert.Contains(fx.Batches.Versions, v => v.Inp == "UIN_P1" && v.ProducedByStepId != null);
        Assert.Contains(fx.Batches.Versions, v => v.Inp == "UIN_PARENT" && v.ProducedByStepId == null);
    }

    [Fact]
    public async Task Progress_KnownNumber_TakesInpWithoutSend()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        packet.Number = "12";
        var goal = Goal(Ready(packet));
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        fx.Steps.Items.Add(Hierarchy(goal.Id, """
            {"page":1,"pages":1,"batches":[{"UIN_INP":"UIN_FOUND","description":"12","name":"stone","weight":40000}]}
            """));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Completed, goal.Status);
        Assert.Equal(1, fx.Steps.Items.Count(s => s.MethodName == GiisMethodPair.SendBatch));
        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Equal("UIN_FOUND", after.Packets[0].Inp);
        Assert.True(after.ChildLookupDone);
        Assert.Contains(fx.Batches.Versions, v => v.Inp == "UIN_FOUND");
    }

    [Fact]
    public async Task Progress_DuplicateNumber_DoesNotRegisterAgain()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        packet.Number = "12";
        var goal = Goal(Ready(packet));
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        fx.Steps.Items.Add(Hierarchy(goal.Id, """
            {"page":1,"pages":1,"batches":[{"UIN_INP":"UIN_A","description":"12"},{"UIN_INP":"UIN_B","description":"12"}]}
            """));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.Equal(1, fx.Steps.Items.Count(s => s.MethodName == GiisMethodPair.SendBatch));
        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Null(after.Packets[0].Inp);
        Assert.True(after.Packets[0].RegistrationBlocked);
        Assert.Equal("Номер пакета найден в ГИИС больше одного раза", after.LastError);
    }

    [Fact]
    public async Task Progress_UnknownNumber_RetriesOnlyThatPacket()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        packet.Number = "12";
        var goal = Goal(Ready(packet));
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        fx.Steps.Items.Add(Hierarchy(goal.Id, """
            {"page":1,"pages":1,"batches":[{"UIN_INP":"UIN_OTHER","description":"99"}]}
            """));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
        var send = fx.Steps.Items.Last(s => s.MethodName == GiisMethodPair.SendBatch);
        Assert.Contains("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", send.PlannedParamsJson, StringComparison.Ordinal);
        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.True(after.ChildLookupDone);
        Assert.True(after.ChildRetryDispatched);
        Assert.Null(after.Packets[0].Inp);
    }

    [Fact]
    public async Task Progress_RetryAlreadySent_FailsGoal()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        var snapshot = Ready(packet);
        snapshot.ChildLookupDone = true;
        snapshot.ChildRetryDispatched = true;
        var goal = Goal(snapshot);
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.Equal(1, fx.Steps.Items.Count(s => s.MethodName == GiisMethodPair.SendBatch));
        Assert.Equal("reject", LotLoadSnapshot.Parse(goal.TargetParamsJson).LastError);
    }

    [Fact]
    public async Task Progress_NextChildPage_WaitsBeforeMatch()
    {
        var packet = Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m);
        packet.Number = "12";
        var goal = Goal(Ready(packet));
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));
        fx.Steps.Items.Add(FailedSend(goal.Id));
        fx.Steps.Items.Add(Hierarchy(goal.Id, """
            {"page":1,"pages":2,"batches":[{"UIN_INP":"UIN_FOUND","description":"12"}]}
            """));
        await fx.Planner.ProgressAsync(goal);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
        Assert.Contains(
            fx.Steps.Items,
            s => s.MethodName == GiisMethodPair.SendGetBatchHierarchy && s.PlannedParamsJson.Contains("\"page\":2", StringComparison.Ordinal));
        Assert.False(LotLoadSnapshot.Parse(goal.TargetParamsJson).ChildLookupDone);
        Assert.Equal(1, fx.Steps.Items.Count(s => s.MethodName == GiisMethodPair.SendBatch));
    }

    [Fact]
    public async Task Progress_PacketWriteThrows_KeepsExecutingAndStoresStageError()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            Packets = [Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m)],
        };
        var goal = Goal(snapshot);
        goal.Status = BusinessGoalStatus.Executing;
        var fx = new PlannerFakes();
        fx.Overlay.PacketError = new InvalidOperationException("SqlException: неверный тип параметра Weight");
        fx.Steps.Items.Add(GetStep(goal.Id));

        await fx.Planner.ProgressAsync(goal);

        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
        Assert.Equal(LotLoadStageNames.Packets, after.FailedStage);
        Assert.Contains("неверный тип параметра Weight", after.LastError, StringComparison.Ordinal);
        Assert.False(after.OverlayPacketsDone);
        Assert.True(after.ObservedWeightApplied);
        Assert.DoesNotContain(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch);
    }

    [Fact]
    public async Task Progress_AfterTickFailure_ClearsErrorWhenWriteSucceeds()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            ObservedWeightApplied = true,
            LastError = "SqlException: неверный тип параметра Weight",
            FailedStage = LotLoadStageNames.Packets,
            Packets = [Packet("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1", 0.5m)],
        };
        var goal = Goal(snapshot);
        goal.Status = BusinessGoalStatus.Executing;
        var fx = new PlannerFakes();
        fx.Steps.Items.Add(GetStep(goal.Id));

        await fx.Planner.ProgressAsync(goal);

        var after = LotLoadSnapshot.Parse(goal.TargetParamsJson);
        Assert.Null(after.LastError);
        Assert.Null(after.FailedStage);
        Assert.True(after.OverlayPacketsDone);
        Assert.Contains(fx.Steps.Items, s => s.MethodName == GiisMethodPair.SendBatch);
    }

    private static BusinessGoal Goal(LotLoadSnapshot snapshot) =>
        new()
        {
            Id = Guid.NewGuid(),
            GoalType = GoalTypes.LotLoad,
            Status = BusinessGoalStatus.Planning,
            TargetParamsJson = snapshot.ToJson(),
            SourceDocument = snapshot.LotGuid,
        };

    private static LotLoadPacketSnapshot Packet(string guid, decimal used) =>
        new()
        {
            PacketGuid = Guid.Parse(guid),
            WeightCt = used,
            UsedWeightCt = used,
        };

    private static LotLoadSnapshot Ready(LotLoadPacketSnapshot packet) =>
        new()
        {
            TaskGuid = "t1",
            LotGuid = Guid.NewGuid().ToString("D"),
            ParentInp = "UIN_PARENT",
            OverlayLotDone = true,
            OverlayPacketsDone = true,
            ObservedWeightApplied = true,
            Packets = [packet],
        };

    private static PlanStep GetStep(Guid goalId) =>
        new()
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goalId,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            ObservedResultJson = """{"weightCt":10.0}""",
            WaveNumber = 0,
        };

    private static PlanStep FailedSend(Guid goalId) =>
        new()
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goalId,
            MethodName = GiisMethodPair.SendBatch,
            Status = PlanStepStatus.Failed,
            WaveNumber = 1,
            ObservedResultJson =
                """{"success":[],"failure":[{"index":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1","message":"reject"}]}""",
        };

    private static PlanStep Hierarchy(Guid goalId, string observed) =>
        new()
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goalId,
            MethodName = GiisMethodPair.SendGetBatchHierarchy,
            Status = PlanStepStatus.Completed,
            WaveNumber = 2,
            PlannedParamsJson = """{"uin":"UIN_PARENT","relation":"child","page":1,"size":500}""",
            ObservedResultJson = observed,
        };

    private sealed class PlannerFakes
    {
        public FakeSteps Steps { get; } = new();
        public FakeRequests Requests { get; } = new();
        public FakeOverlay Overlay { get; } = new();
        public FakeBatches Batches { get; } = new();
        public LotLoadPlanner Planner { get; }

        public PlannerFakes(int maxObjects = 50)
        {
            Planner = new LotLoadPlanner(
                Steps,
                Requests,
                new FakeMethods(maxObjects),
                Batches,
                Overlay,
                new FakeClock(),
                new LotLoadOptions());
        }
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 9, 16, 10, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeOverlay : ILotOverlay
    {
        public int LotWrites { get; private set; }
        public int PacketWrites { get; private set; }
        public Exception? PacketError { get; set; }

        public Task WriteParentLotAsync(string snapshotJson, CancellationToken cancellationToken = default)
        {
            LotWrites++;
            return Task.CompletedTask;
        }

        public Task WritePacketsAsync(string snapshotJson, CancellationToken cancellationToken = default)
        {
            PacketWrites++;
            if (PacketError is not null)
            {
                throw PacketError;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeMethods(int maxObjects) : IGiisMethodRepository
    {
        public Task<GiisMethod?> GetByNameAsync(string methodName, CancellationToken cancellationToken = default) =>
            Task.FromResult<GiisMethod?>(new GiisMethod
            {
                MethodName = methodName,
                MaxObjects = maxObjects,
                IsMutating = methodName == GiisMethodPair.SendBatch,
            });

        public Task<IReadOnlyList<GiisMethod>> ListAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisMethod>>([]);
    }

    private sealed class FakeBatches : IBatchRepository
    {
        public List<Batch> Items { get; } = [];
        public List<BatchVersion> Versions { get; } = [];
        public List<BatchLineage> Lineages { get; } = [];

        public Task AddAsync(Batch batch, CancellationToken cancellationToken = default)
        {
            Items.Add(batch);
            return Task.CompletedTask;
        }

        public Task<Batch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

        public Task AddVersionAsync(BatchVersion version, CancellationToken cancellationToken = default)
        {
            Versions.Add(version);
            return Task.CompletedTask;
        }

        public Task<BatchVersion?> GetCurrentVersionAsync(Guid batchId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Versions.FirstOrDefault(x => x.BatchId == batchId && x.IsCurrent));

        public Task<BatchVersion?> GetVersionByInpAsync(string inp, CancellationToken cancellationToken = default) =>
            Task.FromResult(Versions.FirstOrDefault(x => x.Inp == inp));

        public Task AddLineageAsync(BatchLineage lineage, CancellationToken cancellationToken = default)
        {
            Lineages.Add(lineage);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSteps : IPlanStepRepository
    {
        public List<PlanStep> Items { get; } = [];

        public Task AddAsync(PlanStep step, CancellationToken cancellationToken = default)
        {
            Items.Add(step);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<PlanStep> steps, CancellationToken cancellationToken = default)
        {
            Items.AddRange(steps);
            return Task.CompletedTask;
        }

        public Task<PlanStep?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdsAsync(
            IReadOnlyCollection<Guid> businessGoalIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>([]);

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdAsync(
            Guid businessGoalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>(Items.Where(x => x.BusinessGoalId == businessGoalId).ToList());

        public Task UpdateAsync(PlanStep step, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeRequests : IGiisRequestRepository
    {
        public List<GiisRequest> Items { get; } = [];

        public Task AddAsync(GiisRequest request, CancellationToken cancellationToken = default)
        {
            Items.Add(request);
            return Task.CompletedTask;
        }

        public Task<GiisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

        public Task<GiisRequest?> GetBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.SeqId == seqId));

        public Task<GiisRequestArchive?> GetArchiveBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            Task.FromResult<GiisRequestArchive?>(null);

        public Task<GiisRequest?> GetByIdempotencyKeyAsync(
            string idempotencyKey,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.IdempotencyKey == idempotencyKey));

        public Task<IReadOnlyList<GiisRequest>> ListReadyToSendAsync(
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequest>>([]);

        public Task<IReadOnlyList<GiisRequest>> ListDueForCheckAsync(
            DateTimeOffset utcNow,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequest>>([]);

        public Task UpdateAsync(GiisRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<int> ArchiveTerminalAsync(
            int take,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<GiisRequest>> ListForScreenAsync(
            GiisQueueFilter filter,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequest>>([]);

        public Task<IReadOnlyList<GiisRequestArchive>> ListArchiveForScreenAsync(
            GiisQueueFilter filter,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequestArchive>>([]);

        public Task<IReadOnlyList<string>> ListSourceDocumentsAsync(
            string fragment,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(
            string? methodName,
            bool? isManual = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<GiisRequestStatus, int>>(new Dictionary<GiisRequestStatus, int>());

        public Task AddErrorAsync(GiisRequestError error, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<GiisStepRequest>> ListByPlanStepIdsAsync(
            IReadOnlyCollection<Guid> planStepIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisStepRequest>>([]);

        public Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(
            Guid gisRequestId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequestError>>([]);
    }
}
