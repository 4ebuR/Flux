using Flux.Application.Ports;

namespace Flux.WorkerHost;

/// <summary>
/// Уведомления в лог WorkerHost. SMTP — когда будет почта алмазов на контуре.
/// </summary>
public sealed class LoggingNotificationSink(ILogger<LoggingNotificationSink> logger) : INotificationSink
{
    /// <inheritdoc />
    public Task NotifyAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        logger.LogWarning(
            "Notify {Kind} {DedupeKey}: {Subject} — {Body}",
            request.Kind,
            request.DedupeKey,
            request.Subject,
            request.Body);
        return Task.CompletedTask;
    }
}
