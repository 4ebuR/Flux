using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>
/// Waiting → Planning, когда у ведомости появился ИНП. Письмо повторно не шлёт.
/// </summary>
public sealed class LotLoadParentWatch(
    IBusinessGoalRepository goals,
    IParentDirectory parents,
    IClock clock)
{
    /// <summary>Снимает Waiting у целей, чей родитель появился. Возвращает число резюмов.</summary>
    public async Task<int> ResumeReadyAsync(int take, CancellationToken cancellationToken = default)
    {
        var waiting = await goals.ListByStatusAsync(BusinessGoalStatus.Waiting, take, cancellationToken);
        var resumed = 0;
        foreach (var goal in waiting.Where(g => g.GoalType == GoalTypes.LotLoad))
        {
            var snapshot = LotLoadSnapshot.Parse(goal.TargetParamsJson);
            if (string.IsNullOrWhiteSpace(snapshot.BoxNumber) || string.IsNullOrWhiteSpace(snapshot.BoxDate))
            {
                continue;
            }

            var inp = await parents.FindParentInpAsync(snapshot.BoxNumber, snapshot.BoxDate, cancellationToken);
            if (string.IsNullOrWhiteSpace(inp))
            {
                continue;
            }

            snapshot.ParentInp = inp;
            goal.TargetParamsJson = snapshot.ToJson();
            goal.Status = BusinessGoalStatus.Planning;
            goal.UpdatedAt = clock.UtcNow;
            await goals.UpdateAsync(goal, cancellationToken);
            resumed++;
        }

        return resumed;
    }
}
