using Flux.Application.Ports;

namespace Flux.Infrastructure.Persistence;

/// <summary>
/// Реализация системных часов UTC.
/// </summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
