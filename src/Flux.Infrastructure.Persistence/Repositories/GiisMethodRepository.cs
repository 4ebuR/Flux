using Flux.Application.Ports;
using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IGiisMethodRepository"/>.
/// </summary>
public sealed class GiisMethodRepository(FluxDbContext db) : IGiisMethodRepository
{
    /// <inheritdoc />
    public Task<GiisMethod?> GetByNameAsync(string methodName, CancellationToken cancellationToken = default) =>
        db.GiisMethods.AsNoTracking().FirstOrDefaultAsync(x => x.MethodName == methodName, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisMethod>> ListAllAsync(CancellationToken cancellationToken = default) =>
        await db.GiisMethods.AsNoTracking().OrderBy(x => x.MethodName).ToListAsync(cancellationToken);
}
