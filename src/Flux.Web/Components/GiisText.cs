namespace Flux.Web.Components;

/// <summary>Короткие подписи экрана. GUID сжимается, ИНП показывается целиком.</summary>
public static class GiisText
{
    public static string Short(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }

        return value.Length <= 13 ? value : value[..8] + "…" + value[^4..];
    }

    public static string Key(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }

        return Guid.TryParse(value, out _) ? Short(value) : value;
    }
}
