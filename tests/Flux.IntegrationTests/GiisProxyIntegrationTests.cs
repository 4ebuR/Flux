using Flux.Application.Ports;
using Flux.Infrastructure.Giis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Flux.IntegrationTests;

/// <summary>
/// Живой контур: FLUX_GIIS_URL и FLUX_GIIS_SECRET. Без них тесты пропускаются.
/// </summary>
public class GiisProxyIntegrationTests
{
    [SkippableFact]
    public async Task Health_OnConfiguredProxy()
    {
        var client = CreateClientOrSkip().GetRequiredService<IGiisHealthClient>();
        var result = await client.HealthAsync();
        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    [SkippableFact]
    public async Task SendGetBatch_CheckGetBatch_RoundTrip()
    {
        var uin = Environment.GetEnvironmentVariable("FLUX_GIIS_TEST_UIN");
        if (string.IsNullOrWhiteSpace(uin))
        {
            Skip.If(true, "Задайте FLUX_GIIS_TEST_UIN для round-trip SendGetBatch/CheckGetBatch.");
        }

        var proxy = CreateClientOrSkip().GetRequiredService<IGiisProxyClient>();
        var send = await proxy.SendAsync(new GiisSendRequest("SendGetBatch", $"<UIN_INP>{uin}</UIN_INP>"));
        Assert.NotNull(send.MessageId);

        GiisCheckResult? last = null;
        for (var i = 0; i < 20; i++)
        {
            last = await proxy.CheckAsync(new GiisCheckRequest("CheckGetBatch", send.MessageId!.Value));
            if (!last.IsPending)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        Assert.NotNull(last);
        Assert.False(last!.IsPending, last.ErrorMessage);
    }

    private static IServiceProvider CreateClientOrSkip()
    {
        var url = Environment.GetEnvironmentVariable("FLUX_GIIS_URL");
        if (string.IsNullOrWhiteSpace(url))
        {
            Skip.If(true, "Задайте FLUX_GIIS_URL и FLUX_GIIS_SECRET для debug-прокси.");
        }

        var secret = Environment.GetEnvironmentVariable("FLUX_GIIS_SECRET") ?? string.Empty;
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Giis:ProxyServiceUrl"] = url,
            ["Giis:SecretKey"] = secret,
            ["Giis:HttpTimeoutSeconds"] = "60",
        });
        builder.Services.AddFluxGiis(builder.Configuration);
        return builder.Build().Services;
    }
}
