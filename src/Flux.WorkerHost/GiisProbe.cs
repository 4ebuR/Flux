using System.Text.Json;
using Flux.Application;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Infrastructure.Giis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Flux.WorkerHost;

/// <summary>
/// Одноразовый Health / SendGetBatch+CheckGetBatch для приёмки фазы 2.
/// Не REPL и не бизнес-решения: только транспорт, без FluxDb и без воркеров.
/// </summary>
internal static class GiisProbe
{
    internal static bool IsRequested(string[] args) =>
        args.Any(a => string.Equals(a, "--probe", StringComparison.OrdinalIgnoreCase));

    internal static async Task<int> RunAsync(string[] args)
    {
        if (!TryParse(args, out var mode, out var uin, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine("Использование: --probe health | --probe get-batch [--uin UIN]");
            return 2;
        }

        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration
            .AddJsonFile("appsettings.Development.local.json", optional: true, reloadOnChange: true)
            .AddJsonFile("appsettings.Production.local.json", optional: true, reloadOnChange: true);
        OverlayGiisFromEnvironment(builder.Configuration);
        builder.Services.AddFluxGiis(builder.Configuration);
        using var host = builder.Build();

        return mode == ProbeMode.Health
            ? await RunHealthAsync(host.Services)
            : await RunGetBatchAsync(host.Services, uin!);
    }

    private static async Task<int> RunHealthAsync(IServiceProvider services)
    {
        var health = services.GetRequiredService<IGiisHealthClient>();
        var result = await health.HealthAsync();
        if (result.IsSuccess)
        {
            Console.WriteLine($"GIIS Health OK: {result.Result}");
            return 0;
        }

        Console.Error.WriteLine($"GIIS Health FAIL: {result.ErrorMessage}");
        return 1;
    }

    private static async Task<int> RunGetBatchAsync(IServiceProvider services, string uin)
    {
        var proxy = services.GetRequiredService<IGiisProxyClient>();
        var payload = services.GetRequiredService<IGiisPayloadBuilder>();
        var planned = JsonSerializer.Serialize(new { uin }, FluxJson.Options);
        var inner = payload.BuildRequestXml(GiisMethodPair.SendGetBatch, planned);
        var send = await proxy.SendAsync(new GiisSendRequest(GiisMethodPair.SendGetBatch, inner));
        if (send.MessageId is not { } messageId)
        {
            Console.Error.WriteLine($"SendGetBatch FAIL: {send.ErrorCode} {send.ErrorMessage}");
            return 1;
        }

        Console.WriteLine($"SendGetBatch OK messageId={messageId:D}");

        GiisCheckResult? last = null;
        for (var attempt = 1; attempt <= 20; attempt++)
        {
            last = await proxy.CheckAsync(new GiisCheckRequest(GiisMethodPair.CheckGetBatch, messageId));
            var extra = last.WeightRaw is { } raw
                ? $" weightCt={GiisMass.ToCarats(raw)}"
                : string.Empty;
            Console.WriteLine(
                $"CheckGetBatch #{attempt} pending={last.IsPending} status={last.GiisStatus}{extra} {last.ErrorMessage}");
            if (!last.IsPending)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        if (last is null || last.IsPending)
        {
            Console.Error.WriteLine("CheckGetBatch: всё ещё pending после 20 попыток.");
            return 1;
        }

        if (last.IsFatal || (!string.IsNullOrWhiteSpace(last.ErrorMessage) && last.WeightRaw is null))
        {
            Console.Error.WriteLine($"CheckGetBatch FAIL: {last.ErrorCode} {last.ErrorMessage}");
            return 1;
        }

        Console.WriteLine("CheckGetBatch OK");
        return 0;
    }

    private static void OverlayGiisFromEnvironment(IConfigurationBuilder configuration)
    {
        var url = Environment.GetEnvironmentVariable("FLUX_GIIS_URL");
        var secret = Environment.GetEnvironmentVariable("FLUX_GIIS_SECRET");
        var map = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(url))
        {
            map["Giis:ProxyServiceUrl"] = url;
        }

        if (!string.IsNullOrWhiteSpace(secret))
        {
            map["Giis:SecretKey"] = secret;
        }

        if (map.Count > 0)
        {
            configuration.AddInMemoryCollection(map);
        }
    }

    private static bool TryParse(string[] args, out ProbeMode mode, out string? uin, out string error)
    {
        mode = ProbeMode.Health;
        uin = Environment.GetEnvironmentVariable("FLUX_GIIS_TEST_UIN");
        error = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], "--probe", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(args[i], "--uin", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < args.Length)
                {
                    uin = args[++i];
                }

                continue;
            }

            if (i + 1 >= args.Length)
            {
                error = "--probe ожидает health или get-batch.";
                return false;
            }

            var value = args[++i];
            if (string.Equals(value, "health", StringComparison.OrdinalIgnoreCase))
            {
                mode = ProbeMode.Health;
            }
            else if (string.Equals(value, "get-batch", StringComparison.OrdinalIgnoreCase))
            {
                mode = ProbeMode.GetBatch;
            }
            else
            {
                error = $"Неизвестный режим probe: {value}.";
                return false;
            }
        }

        if (mode == ProbeMode.GetBatch && string.IsNullOrWhiteSpace(uin))
        {
            error = "get-batch: задайте --uin или FLUX_GIIS_TEST_UIN.";
            return false;
        }

        return true;
    }

    private enum ProbeMode
    {
        Health,
        GetBatch,
    }
}
