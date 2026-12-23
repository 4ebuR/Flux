using Flux.Application;
using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class LotLoadInboundTests
{
    [Fact]
    public async Task Claim_NoParent_WaitingAndNotifyOncePerBox()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = "l1",
            BoxNumber = "4412",
            BoxDate = "2026-03-01",
        }.ToJson();
        var tasks = new FakeTasks(
        [
            new ReadyTask(GoalTypes.LotLoad, SourceSystems.Cadas, "t1", "l1", snapshot),
            new ReadyTask(GoalTypes.LotLoad, SourceSystems.Cadas, "t2", "l2", snapshot),
        ]);
        var goals = new FakeGoals();
        var registry = new FakeRegistry();
        var notify = new FakeNotify();
        var inbound = new LotLoadInbound(tasks, registry, goals, notify, new FakeClock(), new FakeUow());

        var first = await inbound.ClaimReadyAsync(10);
        Assert.Equal(2, first);
        Assert.All(goals.Items, g => Assert.Equal(BusinessGoalStatus.Waiting, g.Status));
        Assert.Equal(1, notify.Count);
        Assert.True(LotLoadSnapshot.Parse(goals.Items[0].TargetParamsJson).ParentMissingNotified);

        tasks.Ready.Add(new ReadyTask(GoalTypes.LotLoad, SourceSystems.Cadas, "t1", "l1", snapshot));
        var second = await inbound.ClaimReadyAsync(10);
        Assert.Equal(0, second);
        Assert.Equal(1, notify.Count);
    }

    [Fact]
    public async Task Claim_WithParent_PlanningNoMail()
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "t1",
            LotGuid = "l1",
            BoxNumber = "4412",
            BoxDate = "2026-03-01",
            ParentInp = "UIN_PARENT",
        }.ToJson();
        var goals = new FakeGoals();
        var notify = new FakeNotify();
        var inbound = new LotLoadInbound(
            new FakeTasks([new ReadyTask(GoalTypes.LotLoad, SourceSystems.Cadas, "t1", "l1", snapshot)]),
            new FakeRegistry(),
            goals,
            notify,
            new FakeClock(),
            new FakeUow());

        var n = await inbound.ClaimReadyAsync(1);
        Assert.Equal(1, n);
        Assert.Equal(BusinessGoalStatus.Planning, goals.Items[0].Status);
        Assert.Equal(0, notify.Count);
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 9, 16, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeUow : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeNotify : INotificationSink
    {
        public int Count { get; private set; }

        public Task NotifyAsync(NotificationRequest request, CancellationToken cancellationToken = default)
        {
            Count++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTasks(List<ReadyTask> ready) : ITaskSource
    {
        public List<ReadyTask> Ready { get; } = ready;
        public List<string> Claimed { get; } = [];

        public Task<IReadOnlyList<ReadyTask>> GetReadyTasksAsync(
            string goalType,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ReadyTask>>(Ready.ToList());

        public Task ClaimAsync(string externalId, CancellationToken cancellationToken = default)
        {
            Claimed.Add(externalId);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRegistry : IInboundRegistryRepository
    {
        private readonly Dictionary<string, InboundRegistry> _items = new(StringComparer.Ordinal);

        public Task<bool> TryRegisterAsync(
            string sourceSystem,
            string externalId,
            Guid businessGoalId,
            DateTimeOffset claimedAt,
            CancellationToken cancellationToken = default)
        {
            var key = sourceSystem + "|" + externalId;
            if (_items.ContainsKey(key))
            {
                return Task.FromResult(false);
            }

            _items[key] = new InboundRegistry
            {
                SourceSystem = sourceSystem,
                ExternalId = externalId,
                BusinessGoalId = businessGoalId,
                ClaimedAt = claimedAt,
            };
            return Task.FromResult(true);
        }

        public Task<InboundRegistry?> GetAsync(
            string sourceSystem,
            string externalId,
            CancellationToken cancellationToken = default)
        {
            _items.TryGetValue(sourceSystem + "|" + externalId, out var row);
            return Task.FromResult(row);
        }
    }

    private sealed class FakeGoals : IBusinessGoalRepository
    {
        public List<BusinessGoal> Items { get; } = [];

        public Task AddAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
        {
            Items.Add(goal);
            return Task.CompletedTask;
        }

        public Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<BusinessGoal>> ListByStatusAsync(
            BusinessGoalStatus status,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(Items.Where(x => x.Status == status).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListSupplierAsync(
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>([]);

        public Task<IReadOnlyList<BusinessGoal>> ListByGoalTypeAsync(
            string goalType,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(
                Items.Where(x => x.GoalType == goalType).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListByTypeAndStatusAsync(
            string goalType,
            BusinessGoalStatus status,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(
                Items.Where(x => x.GoalType == goalType && x.Status == status).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListByStatusAndTypesAsync(
            BusinessGoalStatus status,
            IReadOnlyCollection<string> goalTypes,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(
                Items.Where(x => x.Status == status && goalTypes.Contains(x.GoalType)).Take(take).ToList());

        public Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

public class LotLoadParentWatchTests
{
    [Fact]
    public async Task Resume_SetsPlanningWhenParentAppears()
    {
        var goal = new BusinessGoal
        {
            Id = Guid.NewGuid(),
            GoalType = GoalTypes.LotLoad,
            Status = BusinessGoalStatus.Waiting,
            TargetParamsJson = new LotLoadSnapshot
            {
                BoxNumber = "4412",
                BoxDate = "2026-03-01",
                ParentMissingNotified = true,
            }.ToJson(),
        };
        var goals = new GoalBox([goal]);
        var watch = new LotLoadParentWatch(goals, new FakeParents("UIN_PARENT"), new FixedClock());
        var n = await watch.ResumeReadyAsync(10);
        Assert.Equal(1, n);
        Assert.Equal(BusinessGoalStatus.Planning, goal.Status);
        Assert.Equal("UIN_PARENT", LotLoadSnapshot.Parse(goal.TargetParamsJson).ParentInp);
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 9, 16, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeParents(string? inp) : IParentDirectory
    {
        public Task<string?> FindParentInpAsync(
            string boxNumber,
            string boxDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(inp);
    }

    private sealed class GoalBox(List<BusinessGoal> items) : IBusinessGoalRepository
    {
        public Task AddAsync(BusinessGoal goal, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<BusinessGoal>> ListByStatusAsync(
            BusinessGoalStatus status,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(items.Where(x => x.Status == status).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListSupplierAsync(
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>([]);

        public Task<IReadOnlyList<BusinessGoal>> ListByGoalTypeAsync(
            string goalType,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(items.Where(x => x.GoalType == goalType).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListByTypeAndStatusAsync(
            string goalType,
            BusinessGoalStatus status,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(
                items.Where(x => x.GoalType == goalType && x.Status == status).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListByStatusAndTypesAsync(
            BusinessGoalStatus status,
            IReadOnlyCollection<string> goalTypes,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(
                items.Where(x => x.Status == status && goalTypes.Contains(x.GoalType)).Take(take).ToList());

        public Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
