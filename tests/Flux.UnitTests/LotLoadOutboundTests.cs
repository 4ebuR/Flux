using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class LotLoadOutboundTests
{
    [Fact]
    public async Task Publish_Failed_PassesSnapshotLastError()
    {
        var goal = new BusinessGoal
        {
            Id = Guid.NewGuid(),
            GoalType = GoalTypes.LotLoad,
            Status = BusinessGoalStatus.Failed,
            TargetParamsJson = new LotLoadSnapshot
            {
                TaskGuid = Guid.NewGuid().ToString("D"),
                LotGuid = Guid.NewGuid().ToString("D"),
                LastError = "Массы в ГИИС недостаточно для создания ИНП",
            }.ToJson(),
        };
        var results = new FakeResults();
        var outbound = new LotLoadOutbound(new FakeGoals([goal]), results, new FakeClock());
        var n = await outbound.PublishFinishedAsync(10);
        Assert.Equal(1, n);
        Assert.False(results.Last!.Success);
        Assert.Equal("Массы в ГИИС недостаточно для создания ИНП", results.Last.Error);
        Assert.True(LotLoadSnapshot.Parse(goal.TargetParamsJson).WriteBackDone);
    }

    [Fact]
    public async Task Publish_HoldWriteBack_DoesNotCallCadas()
    {
        var goal = new BusinessGoal
        {
            Id = Guid.NewGuid(),
            GoalType = GoalTypes.LotLoad,
            Status = BusinessGoalStatus.Failed,
            TargetParamsJson = new LotLoadSnapshot
            {
                TaskGuid = Guid.NewGuid().ToString("D"),
                LotGuid = Guid.NewGuid().ToString("D"),
                LastError = "Пакеты не найдены.",
                HoldWriteBack = true,
            }.ToJson(),
        };
        var results = new FakeResults();
        var outbound = new LotLoadOutbound(new FakeGoals([goal]), results, new FakeClock());
        var n = await outbound.PublishFinishedAsync(10);
        Assert.Equal(1, n);
        Assert.Null(results.Last);
        Assert.True(LotLoadSnapshot.Parse(goal.TargetParamsJson).WriteBackDone);
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeResults : IResultSink
    {
        public GoalPublishRequest? Last { get; private set; }

        public Task PublishAsync(GoalPublishRequest request, CancellationToken cancellationToken = default)
        {
            Last = request;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeGoals(List<BusinessGoal> items) : IBusinessGoalRepository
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
