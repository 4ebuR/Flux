using Flux.Application.Ports;
using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IInboundRegistryRepository"/>.
/// </summary>
public sealed class InboundRegistryRepository(FluxDbContext db) : IInboundRegistryRepository
{
    /// <inheritdoc />
    public async Task<bool> TryRegisterAsync(
        string sourceSystem,
        string externalId,
        Guid businessGoalId,
        DateTimeOffset claimedAt,
        CancellationToken cancellationToken = default)
    {
        var exists = await db.InboundRegistries
            .AnyAsync(x => x.SourceSystem == sourceSystem && x.ExternalId == externalId, cancellationToken);

        if (exists)
        {
            return false;
        }

        db.InboundRegistries.Add(new InboundRegistry
        {
            SourceSystem = sourceSystem,
            ExternalId = externalId,
            BusinessGoalId = businessGoalId,
            ClaimedAt = claimedAt,
        });

        return true;
    }

    /// <inheritdoc />
    public Task<InboundRegistry?> GetAsync(
        string sourceSystem,
        string externalId,
        CancellationToken cancellationToken = default) =>
        db.InboundRegistries.FirstOrDefaultAsync(
            x => x.SourceSystem == sourceSystem && x.ExternalId == externalId,
            cancellationToken);
}
