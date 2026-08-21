using Flux.Domain.Entities;

namespace Flux.Application.Ports;

/// <summary>
/// Реестр входящих заданий (идемпотентность inbound poll).
/// </summary>
public interface IInboundRegistryRepository
{
    /// <summary>
    /// Пытается зарегистрировать входящее задание.
    /// Возвращает false, если задание уже зарегистрировано.
    /// </summary>
    Task<bool> TryRegisterAsync(
        string sourceSystem,
        string externalId,
        Guid businessGoalId,
        DateTimeOffset claimedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Возвращает запись реестра или null.</summary>
    Task<InboundRegistry?> GetAsync(
        string sourceSystem,
        string externalId,
        CancellationToken cancellationToken = default);
}
