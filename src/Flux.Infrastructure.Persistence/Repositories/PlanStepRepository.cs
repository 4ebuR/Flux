using Flux.Application.Ports;
using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IPlanStepRepository"/>.
/// </summary>
public sealed class PlanStepRepository(FluxDbContext db) : IPlanStepRepository
{
    /// <inheritdoc />
    public async Task AddAsync(PlanStep step, CancellationToken cancellationToken = default)
    {
        db.PlanSteps.Add(step);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task AddRangeAsync(IEnumerable<PlanStep> steps, CancellationToken cancellationToken = default)
    {
        db.PlanSteps.AddRange(steps);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<PlanStep?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.PlanSteps.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlanStep>> ListByGoalIdsAsync(
        IReadOnlyCollection<Guid> businessGoalIds,
        CancellationToken cancellationToken = default)
    {
        if (businessGoalIds.Count == 0)
        {
            return [];
        }

        return await db.PlanSteps
            .AsNoTracking()
            .Where(x => businessGoalIds.Contains(x.BusinessGoalId))
            .OrderBy(x => x.WaveNumber)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlanStep>> ListByGoalIdAsync(
        Guid businessGoalId,
        CancellationToken cancellationToken = default) =>
        await db.PlanSteps
            .AsNoTracking()
            .Where(x => x.BusinessGoalId == businessGoalId)
            .OrderBy(x => x.WaveNumber)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task UpdateAsync(PlanStep step, CancellationToken cancellationToken = default)
    {
        db.PlanSteps.Update(step);
        await Task.CompletedTask;
    }
}
