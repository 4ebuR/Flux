using Flux.Domain;

namespace Flux.UnitTests;

/// <summary>
/// Контракт backoff Check: только Check, без интервала 120 с.
/// </summary>
public class GiisCheckPolicyTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 300)]
    [InlineData(6, 300)]
    [InlineData(100, 300)]
    public void BaseDelaySeconds_FollowsExponentialCap(int upcomingAttempt, int expectedSeconds)
    {
        Assert.Equal(expectedSeconds, GiisCheckPolicy.BaseDelaySeconds(upcomingAttempt));
    }

    [Fact]
    public void BaseDelaySeconds_DoesNotUseOneHundredTwenty()
    {
        for (var attempt = 1; attempt <= 20; attempt++)
        {
            Assert.NotEqual(120, GiisCheckPolicy.BaseDelaySeconds(attempt));
        }
    }

    [Fact]
    public void IsExhausted_ByAttemptCount()
    {
        var created = new DateTimeOffset(2026, 8, 21, 0, 0, 0, TimeSpan.Zero);
        Assert.False(GiisCheckPolicy.IsExhausted(99, created, created.AddHours(1)));
        Assert.True(GiisCheckPolicy.IsExhausted(100, created, created.AddHours(1)));
    }

    [Fact]
    public void IsExhausted_ByTimeToLive()
    {
        var created = new DateTimeOffset(2026, 8, 21, 0, 0, 0, TimeSpan.Zero);
        Assert.False(GiisCheckPolicy.IsExhausted(1, created, created.AddHours(24).AddSeconds(-1)));
        Assert.True(GiisCheckPolicy.IsExhausted(1, created, created.AddHours(24)));
    }

    [Fact]
    public void ApplyJitter_StaysWithinFiveToTenPercent()
    {
        var withMin = GiisCheckPolicy.ApplyJitter(40, 0.05);
        var withMax = GiisCheckPolicy.ApplyJitter(40, 0.10);
        Assert.Equal(42, withMin);
        Assert.Equal(44, withMax);
    }

    [Fact]
    public void NextJitterFraction_StaysInRange()
    {
        var random = new Random(1);
        for (var i = 0; i < 50; i++)
        {
            var f = GiisCheckPolicy.NextJitterFraction(random);
            Assert.InRange(f, 0.05, 0.10);
        }
    }
}
