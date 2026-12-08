using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Закрывает шаг, если транспорт завершился ошибкой. Иначе планировщик вечно видит Dispatched.
/// </summary>
public static class PlanStepFailure
{
    /// <summary>Ставит Failed, если шаг ещё не в терминальном статусе.</summary>
    public static bool TryMark(PlanStep step, DateTimeOffset now)
    {
        if (step.Status is PlanStepStatus.Completed
            or PlanStepStatus.PartialSuccess
            or PlanStepStatus.Failed
            or PlanStepStatus.Skipped)
        {
            return false;
        }

        step.Status = PlanStepStatus.Failed;
        step.UpdatedAt = now;
        return true;
    }
}
