using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Flux.WorkerHost;

/// <summary>
/// Фабрика контекста для CLI EF Core (dotnet ef migrations).
/// </summary>
public sealed class FluxDbContextFactory : IDesignTimeDbContextFactory<FluxDbContext>
{
    /// <inheritdoc />
    public FluxDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("FluxDb")
            ?? throw new InvalidOperationException("ConnectionStrings:FluxDb is not configured.");

        var optionsBuilder = new DbContextOptionsBuilder<FluxDbContext>();
        optionsBuilder.UseSqlServer(connectionString, sql =>
            sql.MigrationsAssembly(typeof(FluxDbContext).Assembly.FullName));

        return new FluxDbContext(optionsBuilder.Options);
    }
}
