namespace Flux.Infrastructure.Giis;

/// <summary>
/// Настройки подключения к ProxyService.
/// </summary>
public sealed class GiisOptions
{
    /// <summary>Имя секции в appsettings.</summary>
    public const string SectionName = "Giis";

    /// <summary>URL ProxyService.svc.</summary>
    public string ProxyServiceUrl { get; set; } = string.Empty;

    /// <summary>Секрет прокси. Не коммитить.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Таймаут HTTP, секунды.</summary>
    public int HttpTimeoutSeconds { get; set; } = 60;
}
