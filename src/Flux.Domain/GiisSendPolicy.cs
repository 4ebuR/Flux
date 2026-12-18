namespace Flux.Domain;

/// <summary>
/// Повтор Send, пока нет messageId. Check сюда не входит.
/// </summary>
public static class GiisSendPolicy
{
    /// <summary>Сколько раз можно отправить одну строку без messageId.</summary>
    public const int MaxAttempts = 10;
}
