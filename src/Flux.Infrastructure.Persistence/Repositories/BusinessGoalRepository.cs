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
    public async Task<BusinessGoal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tracked = db.BusinessGoals.Local.FirstOrDefault(x => x.Id == id);
        if (tracked is not null)
        {
            await db.Entry(tracked).ReloadAsync(cancellationToken);
            return db.Entry(tracked).State == EntityState.Detached ? null : tracked;
        }

        return await db.BusinessGoals.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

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
    public async Task<IReadOnlyList<BusinessGoal>> ListSupplierAsync(
        int take,
        CancellationToken cancellationToken = default) =>
        await db.BusinessGoals
            .AsNoTracking()
            .Where(x => !x.IsManual)
            .OrderByDescending(x => x.CreatedAt)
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
    public async Task<IReadOnlyList<BusinessGoal>> ListByStatusAndTypesAsync(
        BusinessGoalStatus status,
        IReadOnlyCollection<string> goalTypes,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (goalTypes.Count == 0)
        {
            return [];
        }

        return await db.BusinessGoals
            .AsNoTracking()
            .Where(x => x.Status == status && goalTypes.Contains(x.GoalType))
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(BusinessGoal goal, CancellationToken cancellationToken = default)
    {
        db.BusinessGoals.Update(goal);
        await Task.CompletedTask;
    }
}
