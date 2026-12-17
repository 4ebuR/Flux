using System.Text.Json;
using Flux.Application;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Перевод разобранного Check в статус giis_request и ObservedResultJson.
/// Без SOAP и без решений Planner (массу не масштабирует).
/// </summary>
public static class GiisRequestCheckMapper
{
    /// <summary>Статус транспорта после Check.</summary>
    public static GiisRequestStatus ToStatus(GiisCheckResult check)
    {
        ArgumentNullException.ThrowIfNull(check);

        if (check.IsPending)
        {
            return GiisRequestStatus.Processing;
        }

        if (check.IsFatal)
        {
            return GiisRequestStatus.Error;
        }

        if (check.Failure.Count > 0 && check.Success.Count > 0)
        {
            return GiisRequestStatus.PartialSuccess;
        }

        if (check.Failure.Count > 0)
        {
            return GiisRequestStatus.Error;
        }

        if (check.Success.Count > 0 || check.WeightRaw.HasValue)
        {
            return GiisRequestStatus.Success;
        }

        if (check.Batches is { Count: > 0 } || check.Pages is not null)
        {
            return GiisRequestStatus.Success;
        }

        if (!string.IsNullOrWhiteSpace(check.ErrorMessage))
        {
            return GiisRequestStatus.Error;
        }

        return GiisRequestStatus.Processing;
    }

    /// <summary>JSON для plan_step.ObservedResultJson.</summary>
    public static string ToObservedResultJson(GiisCheckResult check)
    {
        ArgumentNullException.ThrowIfNull(check);

        if (check.Batches is { Count: > 0 } || check.Pages is not null || check.Page is not null)
        {
            return JsonSerializer.Serialize(new
            {
                weightCt = check.WeightRaw is { } raw ? GiisMass.ToCarats(raw) : (decimal?)null,
                weightRaw = check.WeightRaw,
                page = check.Page,
                pages = check.Pages,
                batches = check.Batches?.Select(BatchJson).ToArray(),
            }, FluxJson.Options);
        }

        if (check.WeightRaw.HasValue && check.Success.Count == 0 && check.Failure.Count == 0)
        {
            return JsonSerializer.Serialize(new
            {
                weightCt = GiisMass.ToCarats(check.WeightRaw.Value),
                weightRaw = check.WeightRaw.Value,
            }, FluxJson.Options);
        }

        return JsonSerializer.Serialize(new
        {
            success = check.Success.Select(x => new { index = x.Index, inp = x.Inp, message = x.Message }).ToArray(),
            failure = check.Failure.Select(x => new { index = x.Index, inp = x.Inp, message = x.Message }).ToArray(),
        }, FluxJson.Options);
    }

    private static object BatchJson(GiisBatchBrief batch) =>
        batch.Fields is { Count: > 0 }
            ? batch.Fields
            : new
            {
                uin = batch.Uin,
                name = batch.Name,
                description = batch.Description,
                weight = batch.Weight,
            };
}
