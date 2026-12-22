using Flux.Application.Ports;
using Flux.Infrastructure.Giis.Adapters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Flux.Infrastructure.Giis;

/// <summary>
/// Регистрация SOAP-клиента и адаптеров методов ГИИС.
/// </summary>
public static class DependencyInjection
{
    /// <summary>Подключает ProxyService HttpClient и payload-адаптеры.</summary>
    public static IServiceCollection AddFluxGiis(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GiisOptions>(configuration.GetSection(GiisOptions.SectionName));
        services.AddHttpClient<GiisSoapClient>();
        services.AddTransient<IGiisProxyClient>(sp => sp.GetRequiredService<GiisSoapClient>());
        services.AddTransient<IGiisHealthClient>(sp => sp.GetRequiredService<GiisSoapClient>());
        services.AddSingleton<IGiisPayloadBuilder>(_ => new CompositeGiisPayloadBuilder(
        [
            new SendGetBatchPayloadBuilder(),
            new SendGetBatchHierarchyPayloadBuilder(),
            new SendBatchPayloadBuilder(),
            new SendBatchEditPayloadBuilder(),
            new SendBatchReclassificationPayloadBuilder(),
        ]));
        return services;
    }
}
