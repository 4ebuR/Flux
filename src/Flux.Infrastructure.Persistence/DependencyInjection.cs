using Flux.Application.Ports;
using Flux.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flux.Infrastructure.Persistence;

/// <summary>
/// Регистрация сервисов персистентности Flux в DI-контейнере.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Подключает FluxDb (MSSQL), репозитории и <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <param name="services">Коллекция сервисов.</param>
    /// <param name="connectionString">Строка подключения FluxDb.</param>
    public static IServiceCollection AddFluxPersistence(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<FluxDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(FluxDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            }));

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IClock, SystemClock>();
        services.AddScoped<IBusinessGoalRepository, BusinessGoalRepository>();
        services.AddScoped<IPlanStepRepository, PlanStepRepository>();
        services.AddScoped<IGiisRequestRepository, GiisRequestRepository>();
        services.AddScoped<IBatchRepository, BatchRepository>();
        services.AddScoped<IInboundRegistryRepository, InboundRegistryRepository>();
        services.AddScoped<IGiisMethodRepository, GiisMethodRepository>();

        return services;
    }
}
