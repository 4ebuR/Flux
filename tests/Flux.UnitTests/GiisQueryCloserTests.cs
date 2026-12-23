using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class GiisQueryCloserTests
{
    [Fact]
    public async Task Close_Success_CompletesGoal()
    {
        var fx = Fixture(GiisRequestStatus.Success);
        await fx.Closer.CloseForRequestAsync(fx.Request, fx.Now);
        Assert.Equal(BusinessGoalStatus.Completed, fx.Goal.Status);
    }

    [Fact]
    public async Task Close_PartialSuccess_FailsGoal()
    {
        var fx = Fixture(GiisRequestStatus.PartialSuccess);
        await fx.Closer.CloseForRequestAsync(fx.Request, fx.Now);
        Assert.Equal(BusinessGoalStatus.Failed, fx.Goal.Status);
    }

    [Fact]
    public async Task Sweep_ClosesHangingExecutingQuery()
    {
        var fx = Fixture(GiisRequestStatus.Error);
        var closed = await fx.Closer.SweepAsync(10, fx.Now);
        Assert.Equal(1, closed);
        Assert.Equal(BusinessGoalStatus.Failed, fx.Goal.Status);
    }

    [Fact]
    public async Task Close_LotLoadGoal_DoesNothing()
    {
        var fx = Fixture(GiisRequestStatus.Success, GoalTypes.LotLoad);
        await fx.Closer.CloseForRequestAsync(fx.Request, fx.Now);
        Assert.Equal(BusinessGoalStatus.Executing, fx.Goal.Status);
    }

    private static Harness Fixture(GiisRequestStatus status, string goalType = GoalTypes.GiisQuery)
    {
        var goal = new BusinessGoal
        {
            Id = Guid.NewGuid(),
            GoalType = goalType,
            Status = BusinessGoalStatus.Executing,
        };
        var step = new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
        };
        var request = new GiisRequest
        {
            Id = Guid.NewGuid(),
            PlanStepId = step.Id,
            Status = status,
            MethodName = GiisMethodPair.SendGetBatch,
        };
        var goals = new GoalStore([goal]);
        var steps = new StepStore([step]);
        var requests = new RequestStore([request]);
        return new Harness(
            new GiisQueryCloser(goals, steps, requests),
            goal,
            request,
            new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
    }

    private sealed record Harness(GiisQueryCloser Closer, BusinessGoal Goal, GiisRequest Request, DateTimeOffset Now);

    private sealed class GoalStore(List<BusinessGoal> items) : IBusinessGoalRepository
    {
        public Task AddAsync(BusinessGoal goal, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<BusinessGoal>> ListByStatusAsync(
            BusinessGoalStatus status,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(items.Where(x => x.Status == status).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListByGoalTypeAsync(
            string goalType,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>(items.Where(x => x.GoalType == goalType).Take(take).ToList());

        public Task<IReadOnlyList<BusinessGoal>> ListSupplierAsync(int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BusinessGoal>>([]);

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

        public Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StepStore(List<PlanStep> items) : IPlanStepRepository
    {
        public Task AddAsync(PlanStep step, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task AddRangeAsync(IEnumerable<PlanStep> steps, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<PlanStep?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdAsync(
            Guid businessGoalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>(items.Where(x => x.BusinessGoalId == businessGoalId).ToList());

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdsAsync(
            IReadOnlyCollection<Guid> businessGoalIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>(items.Where(x => businessGoalIds.Contains(x.BusinessGoalId)).ToList());

        public Task UpdateAsync(PlanStep step, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class RequestStore(List<GiisRequest> items) : IGiisRequestRepository
    {
        public Task AddAsync(GiisRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<GiisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(x => x.Id == id));

        public Task<GiisRequest?> GetBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(x => x.SeqId == seqId));

        public Task<GiisRequestArchive?> GetArchiveBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            Task.FromResult<GiisRequestArchive?>(null);

        public Task<IReadOnlyList<GiisRequest>> ListReadyToSendAsync(int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequest>>([]);

        public Task<IReadOnlyList<GiisRequest>> ListDueForCheckAsync(
            DateTimeOffset utcNow,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequest>>([]);

        public Task<GiisRequest?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<GiisRequest?>(null);

        public Task UpdateAsync(GiisRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default) =>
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

        public Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(
            Guid gisRequestId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisRequestError>>([]);

        public Task<IReadOnlyList<GiisStepRequest>> ListByPlanStepIdsAsync(
            IReadOnlyCollection<Guid> planStepIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisStepRequest>>(
                items.Where(x => x.PlanStepId is { } id && planStepIds.Contains(id))
                    .Select(x => new GiisStepRequest(
                        x.Id,
                        x.SeqId,
                        x.PlanStepId!.Value,
                        x.Status,
                        x.MessageId,
                        x.ErrorCode,
                        x.ErrorInfoJson,
                        x.CreatedAt,
                        x.UpdatedAt))
                    .ToList());
    }
}
