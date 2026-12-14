using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence;

/// <summary>
/// Контекст базы данных Flux (оркестрация, транспорт, история партий).
/// </summary>
public sealed class FluxDbContext(DbContextOptions<FluxDbContext> options) : DbContext(options)
{
    /// <summary>Бизнес-цели.</summary>
    public DbSet<BusinessGoal> BusinessGoals => Set<BusinessGoal>();

    /// <summary>Шаги плана.</summary>
    public DbSet<PlanStep> PlanSteps => Set<PlanStep>();

    /// <summary>Транспортные запросы GIIS.</summary>
    public DbSet<GiisRequest> GiisRequests => Set<GiisRequest>();

    /// <summary>Архив закрытых транспортных запросов.</summary>
    public DbSet<GiisRequestArchive> GiisRequestArchives => Set<GiisRequestArchive>();

    /// <summary>Сбои Send и Check. Успешные вызовы не хранятся.</summary>
    public DbSet<GiisRequestError> GiisRequestErrors => Set<GiisRequestError>();

    /// <summary>Партии.</summary>
    public DbSet<Batch> Batches => Set<Batch>();

    /// <summary>Версии партий.</summary>
    public DbSet<BatchVersion> BatchVersions => Set<BatchVersion>();

    /// <summary>Связи lineage.</summary>
    public DbSet<BatchLineage> BatchLineages => Set<BatchLineage>();

    /// <summary>Реестр входящих заданий.</summary>
    public DbSet<InboundRegistry> InboundRegistries => Set<InboundRegistry>();

    /// <summary>Каталог методов GIIS.</summary>
    public DbSet<GiisMethod> GiisMethods => Set<GiisMethod>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FluxDbContext).Assembly);
        GiisMethodSeed.Apply(modelBuilder);
    }
}
