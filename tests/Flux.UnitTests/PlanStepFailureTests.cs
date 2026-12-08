using Flux.Application.Giis;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class PlanStepFailureTests
{
    [Fact]
    public void TryMark_Dispatched_BecomesFailed()
    {
        var step = new PlanStep { Status = PlanStepStatus.Dispatched };
        var now = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        Assert.True(PlanStepFailure.TryMark(step, now));
        Assert.Equal(PlanStepStatus.Failed, step.Status);
        Assert.Equal(now, step.UpdatedAt);
    }

    [Fact]
    public void TryMark_Completed_StaysCompleted()
    {
        var step = new PlanStep { Status = PlanStepStatus.Completed };
        Assert.False(PlanStepFailure.TryMark(step, DateTimeOffset.UtcNow));
        Assert.Equal(PlanStepStatus.Completed, step.Status);
    }
}
