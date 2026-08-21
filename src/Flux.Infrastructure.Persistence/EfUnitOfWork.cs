using Flux.Application.Ports;

namespace Flux.Infrastructure.Persistence;

/// <summary>
/// EF-реализация единицы работы.
/// </summary>
public sealed class EfUnitOfWork(FluxDbContext db) : IUnitOfWork
{
    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
