using System.Text.Json;
using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Check по messageId. Backoff только для Check. Send не повторяет.
/// </summary>
public sealed class CheckWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<CheckWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(1, workersOptions.Value.CheckPollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "CheckWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var requests = scope.ServiceProvider.GetRequiredService<IGisRequestRepository>();
        var steps = scope.ServiceProvider.GetRequiredService<IPlanStepRepository>();
        var client = scope.ServiceProvider.GetRequiredService<IGiisProxyClient>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var batchSize = Math.Max(1, workersOptions.Value.CheckBatchSize);
        var due = await requests.ListDueForCheckAsync(clock.UtcNow, batchSize, cancellationToken);
        foreach (var request in due)
        {
            await CheckOneAsync(request, requests, steps, client, clock, uow, cancellationToken);
        }
    }

    private async Task CheckOneAsync(
        Flux.Domain.Entities.GisRequest request,
        IGisRequestRepository requests,
        IPlanStepRepository steps,
        IGiisProxyClient client,
        IClock clock,
        IUnitOfWork uow,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        request.UpdatedAt = now;

        if (GiisCheckPolicy.IsExhausted(request.CheckAttemptCount, request.CreatedAt, now))
        {
            FailExhausted(request, now);
            await PersistAsync(request, requests, steps, uow, now, cancellationToken);
            return;
        }

        if (request.MessageId is not { } messageId)
        {
            request.Status = GisRequestStatus.Error;
            request.ErrorCode = "no_message_id";
            request.ErrorInfoJson = JsonSerializer.Serialize(new { message = "Check без messageId" });
            request.NextCheckAt = null;
            await PersistAsync(request, requests, steps, uow, now, cancellationToken);
            return;
        }

        string checkMethod;
        try
        {
            checkMethod = GiisMethodPair.CheckMethodFor(request.MethodName);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            request.Status = GisRequestStatus.Error;
            request.ErrorCode = "unknown_method";
            request.ErrorInfoJson = JsonSerializer.Serialize(new { message = ex.Message });
            request.NextCheckAt = null;
            await PersistAsync(request, requests, steps, uow, now, cancellationToken);
            return;
        }

        var check = await client.CheckAsync(new GiisCheckRequest(checkMethod, messageId), cancellationToken);
        request.CheckAttemptCount++;
        request.GiisStatus = check.GiisStatus;
        if (!string.IsNullOrEmpty(check.ResponseXml))
        {
            request.CheckResponseXml = string.IsNullOrWhiteSpace(check.ResponseXml)
                ? request.CheckResponseXml
                : RedactSecret(check.ResponseXml);
        }

        if (check.IsPending || GisRequestCheckMapper.ToStatus(check) == GisRequestStatus.Processing)
        {
            if (GiisCheckPolicy.IsExhausted(request.CheckAttemptCount, request.CreatedAt, now))
            {
                FailExhausted(request, now);
            }
            else
            {
                request.Status = GisRequestStatus.Processing;
                var delay = GiisCheckPolicy.DelayBeforeAttempt(request.CheckAttemptCount + 1, Random.Shared);
                request.CheckDelaySeconds = (int)Math.Round(delay.TotalSeconds, MidpointRounding.AwayFromZero);
                request.NextCheckAt = now.Add(delay);
            }

            await PersistAsync(request, requests, steps, uow, now, cancellationToken);
            return;
        }

        var status = GisRequestCheckMapper.ToStatus(check);
        request.Status = status;
        request.ErrorCode = check.ErrorCode;
        request.ErrorInfoJson = check.ErrorMessage is null
            ? null
            : JsonSerializer.Serialize(new { message = check.ErrorMessage, isFatal = check.IsFatal });
        request.NextCheckAt = status is GisRequestStatus.SentToProxy or GisRequestStatus.Processing
            ? request.NextCheckAt
            : null;

        if (request.PlanStepId is { } stepId
            && status is GisRequestStatus.Success or GisRequestStatus.PartialSuccess or GisRequestStatus.Error)
        {
            var step = await steps.GetByIdAsync(stepId, cancellationToken);
            if (step is not null)
            {
                step.ObservedResultJson = GisRequestCheckMapper.ToObservedResultJson(check);
                step.Status = status switch
                {
                    GisRequestStatus.Success => PlanStepStatus.Completed,
                    GisRequestStatus.PartialSuccess => PlanStepStatus.PartialSuccess,
                    _ => PlanStepStatus.Failed,
                };
                step.UpdatedAt = now;
                await steps.UpdateAsync(step, cancellationToken);
            }
        }

        logger.LogInformation(
            "CheckWorker: {Method} gis_request {Id} → {Status} (attempt {Attempt}).",
            checkMethod,
            request.Id,
            status,
            request.CheckAttemptCount);

        await PersistAsync(request, requests, steps, uow, now, cancellationToken);
    }

    private static void FailExhausted(Flux.Domain.Entities.GisRequest request, DateTimeOffset now)
    {
        request.Status = GisRequestStatus.Error;
        request.ErrorCode = "check_exhausted";
        request.ErrorInfoJson = JsonSerializer.Serialize(new
        {
            message = "Лимит Check: 100 попыток или 24 часа.",
            attempts = request.CheckAttemptCount,
        });
        request.NextCheckAt = null;
        request.UpdatedAt = now;
    }

    private async Task PersistAsync(
        Flux.Domain.Entities.GisRequest request,
        IGisRequestRepository requests,
        IPlanStepRepository steps,
        IUnitOfWork uow,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Status == GisRequestStatus.Error && request.PlanStepId is { } stepId)
        {
            var step = await steps.GetByIdAsync(stepId, cancellationToken);
            if (step is not null && PlanStepFailure.TryMark(step, now))
            {
                await steps.UpdateAsync(step, cancellationToken);
            }
        }

        await requests.UpdateAsync(request, cancellationToken);
        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("CheckWorker: конфликт RowVersion, тик пропустит строку.");
        }
    }

    private static string? RedactSecret(string? xml)
    {
        if (string.IsNullOrEmpty(xml))
        {
            return xml;
        }

        return System.Text.RegularExpressions.Regex.Replace(
            xml,
            @"<SecretKey[^>]*>[\s\S]*?</SecretKey>",
            "<SecretKey>[REDACTED]</SecretKey>",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
