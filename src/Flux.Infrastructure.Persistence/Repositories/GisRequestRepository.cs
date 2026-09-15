using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IGisRequestRepository"/>.
/// </summary>
public sealed class GisRequestRepository(FluxDbContext db) : IGisRequestRepository
{
    /// <inheritdoc />
    public async Task AddAsync(GisRequest request, CancellationToken cancellationToken = default)
    {
        db.GisRequests.Add(request);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<GisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.GisRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequest>> ListReadyToSendAsync(
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GisRequests
            .Where(x => x.Status == GisRequestStatus.New && x.MessageId == null)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequest>> ListDueForCheckAsync(
        DateTimeOffset utcNow,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GisRequests
            .Where(x =>
                (x.Status == GisRequestStatus.SentToProxy || x.Status == GisRequestStatus.Processing)
                && x.NextCheckAt != null
                && x.NextCheckAt <= utcNow)
            .OrderBy(x => x.NextCheckAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task UpdateAsync(GisRequest request, CancellationToken cancellationToken = default)
    {
        db.GisRequests.Update(request);
        await Task.CompletedTask;
    }
}
