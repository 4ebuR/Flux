using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IBusinessGoalRepository"/>.
/// </summary>
public sealed class BusinessGoalRepository(FluxDbContext db) : IBusinessGoalRepository
{
    /// <inheritdoc />
    public async Task AddAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
    {
        db.BusinessGoals.Add(goal);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.BusinessGoals.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<BusinessGoal>> ListByStatusAsync(
        BusinessGoalStatus status,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.BusinessGoals
            .AsNoTracking()
            .Where(x => x.Status == status)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<BusinessGoal>> ListByGoalTypeAsync(
        string goalType,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.BusinessGoals
            .AsNoTracking()
            .Where(x => x.GoalType == goalType)
            .OrderByDescending(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<BusinessGoal>> ListByTypeAndStatusAsync(
        string goalType,
        BusinessGoalStatus status,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.BusinessGoals
            .AsNoTracking()
            .Where(x => x.GoalType == goalType && x.Status == status)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
    {
        db.BusinessGoals.Update(goal);
        await Task.CompletedTask;
    }
}
