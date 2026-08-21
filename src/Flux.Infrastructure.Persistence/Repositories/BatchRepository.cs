using Flux.Application.Ports;
using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IBatchRepository"/>.
/// </summary>
public sealed class BatchRepository(FluxDbContext db) : IBatchRepository
{
    /// <inheritdoc />
    public async Task AddAsync(Batch batch, CancellationToken cancellationToken = default)
    {
        db.Batches.Add(batch);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<Batch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Batches.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task AddVersionAsync(BatchVersion version, CancellationToken cancellationToken = default)
    {
        db.BatchVersions.Add(version);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<BatchVersion?> GetCurrentVersionAsync(Guid batchId, CancellationToken cancellationToken = default) =>
        db.BatchVersions.FirstOrDefaultAsync(x => x.BatchId == batchId && x.IsCurrent, cancellationToken);

    /// <inheritdoc />
    public Task<BatchVersion?> GetVersionByInpAsync(string inp, CancellationToken cancellationToken = default) =>
        db.BatchVersions.FirstOrDefaultAsync(x => x.Inp == inp, cancellationToken);

    /// <inheritdoc />
    public async Task AddLineageAsync(BatchLineage lineage, CancellationToken cancellationToken = default)
    {
        db.BatchLineages.Add(lineage);
        await Task.CompletedTask;
    }
}
