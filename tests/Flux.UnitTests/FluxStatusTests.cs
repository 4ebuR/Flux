using Flux.Domain.Enums;

namespace Flux.UnitTests;

/// <summary>
/// Тесты доменных перечислений статусов.
/// </summary>
public class FluxStatusTests
{
    /// <summary>
    /// Проверяет, что числовые значения статусов цели не изменились (контракт БД).
    /// </summary>
    [Fact]
    public void BusinessGoalStatus_HasExpectedValues()
    {
        Assert.Equal(0, (int)BusinessGoalStatus.Planning);
        Assert.Equal(2, (int)BusinessGoalStatus.Completed);
    }
}
