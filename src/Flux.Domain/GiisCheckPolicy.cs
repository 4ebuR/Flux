namespace Flux.Domain;

/// <summary>
/// Политика опроса Check для любой пары Send… / Check… (в том числе SendGetBatch / CheckGetBatch).
/// Счётчик и backoff относятся только к Check. Send при наличии messageId не повторяется.
/// </summary>
public static class GiisCheckPolicy
{
    /// <summary>Задержка перед первой попыткой Check после успешного Send, секунды.</summary>
    public const int FirstDelaySeconds = 5;

    /// <summary>Потолок задержки между Check, секунды (попытка 5 и далее).</summary>
    public const int MaxDelaySeconds = 300;

    /// <summary>Максимум попыток Check. После превышения запрос Failed.</summary>
    public const int MaxAttempts = 100;

    /// <summary>Нижняя доля случайного разброса задержки.</summary>
    public const double JitterMinFraction = 0.05;

    /// <summary>Верхняя доля случайного разброса задержки.</summary>
    public const double JitterMaxFraction = 0.10;

    /// <summary>Максимальное время жизни запроса с момента создания. После — Failed.</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromHours(24);

    /// <summary>
    /// Базовая задержка перед указанной попыткой Check (нумерация с 1).
    /// 1→5 с, 2→10 с, 3→20 с, 4→40 с, 5+→300 с. Без jitter.
    /// </summary>
    /// <param name="upcomingAttempt">Номер следующей попытки Check (1 после Send).</param>
    public static int BaseDelaySeconds(int upcomingAttempt)
    {
        if (upcomingAttempt < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(upcomingAttempt), upcomingAttempt, "Номер попытки Check должен быть ≥ 1.");
        }

        if (upcomingAttempt >= 5)
        {
            return MaxDelaySeconds;
        }

        return FirstDelaySeconds << (upcomingAttempt - 1);
    }

    /// <summary>
    /// Применяет разброс 5–10% к базовой задержке. <paramref name="jitterFraction"/> в [0.05; 0.10].
    /// </summary>
    public static int ApplyJitter(int baseDelaySeconds, double jitterFraction)
    {
        if (baseDelaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseDelaySeconds));
        }

        var clamped = Math.Clamp(jitterFraction, JitterMinFraction, JitterMaxFraction);
        return Math.Max(1, (int)Math.Round(baseDelaySeconds * (1 + clamped), MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Исчерпан ли лимит Check: 100 попыток или 24 часа с <paramref name="createdAt"/>.
    /// </summary>
    public static bool IsExhausted(int checkAttemptCount, DateTimeOffset createdAt, DateTimeOffset utcNow) =>
        checkAttemptCount >= MaxAttempts || utcNow - createdAt >= TimeToLive;

    /// <summary>
    /// Случайный jitter в [5%; 10%].
    /// </summary>
    public static double NextJitterFraction(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        return JitterMinFraction + (random.NextDouble() * (JitterMaxFraction - JitterMinFraction));
    }

    /// <summary>
    /// Задержка перед указанной попыткой Check с jitter.
    /// </summary>
    public static TimeSpan DelayBeforeAttempt(int upcomingAttempt, Random random) =>
        TimeSpan.FromSeconds(ApplyJitter(BaseDelaySeconds(upcomingAttempt), NextJitterFraction(random)));
}
