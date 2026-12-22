using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Flux.Infrastructure.Cadas;

/// <summary>
/// Регистрация адаптера CADAS (SQL только в этой сборке).
/// </summary>
public static class DependencyInjection
{
    /// <summary>Подключает ITaskSource / IResultSink / IParentDirectory.</summary>
    public static IServiceCollection AddFluxCadas(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CadasOptions>(configuration.GetSection(CadasOptions.SectionName));
        services.AddScoped<CadasTaskAdapter>();
        services.AddScoped<ITaskSource>(sp => sp.GetRequiredService<CadasTaskAdapter>());
        services.AddScoped<IParentDirectory>(sp => sp.GetRequiredService<CadasTaskAdapter>());
        services.AddScoped<IResultSink>(sp => sp.GetRequiredService<CadasTaskAdapter>());
        services.AddScoped<ILotOverlay>(sp => sp.GetRequiredService<CadasTaskAdapter>());
        services.AddScoped<CadasDiamondPacket>();
        services.AddScoped<ICadasDiamondPacket>(sp => sp.GetRequiredService<CadasDiamondPacket>());
        return services;
    }
}
