using System.Text.Json;
using Flux.Application;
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
        var requests = scope.ServiceProvider.GetRequiredService<IGiisRequestRepository>();
        var steps = scope.ServiceProvider.GetRequiredService<IPlanStepRepository>();
        var client = scope.ServiceProvider.GetRequiredService<IGiisProxyClient>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var closer = scope.ServiceProvider.GetRequiredService<GiisQueryCloser>();

        var batchSize = Math.Max(1, workersOptions.Value.CheckBatchSize);
        var due = await requests.ListDueForCheckAsync(clock.UtcNow, batchSize, cancellationToken);
        foreach (var request in due)
        {
            await CheckOneAsync(request, requests, steps, client, clock, uow, closer, cancellationToken);
        }

        var closed = await closer.SweepAsync(Math.Max(batchSize, 50), clock.UtcNow, cancellationToken);
        if (closed > 0)
        {
            await uow.SaveChangesAsync(cancellationToken);
            logger.LogInformation("CheckWorker: закрыто GiisQuery {Count}.", closed);
        }
    }

    private async Task CheckOneAsync(
        Flux.Domain.Entities.GiisRequest request,
        IGiisRequestRepository requests,
        IPlanStepRepository steps,
        IGiisProxyClient client,
        IClock clock,
        IUnitOfWork uow,
        GiisQueryCloser closer,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        request.UpdatedAt = now;

        if (GiisCheckPolicy.IsExhausted(request.CheckAttemptCount, request.CreatedAt, now))
        {
            FailExhausted(request, now);
            await PersistAsync(request, requests, steps, uow, now, cancellationToken, CheckError(request, now));
            await CloseQueryAsync(closer, request, uow, now, cancellationToken);
            return;
        }

        if (request.MessageId is not { } messageId)
        {
            request.Status = GiisRequestStatus.Error;
            request.ErrorCode = "no_message_id";
            request.ErrorInfoJson = JsonSerializer.Serialize(new { message = "Check без messageId" }, FluxJson.Options);
            request.NextCheckAt = null;
            await PersistAsync(
                request,
                requests,
                steps,
                uow,
                now,
                cancellationToken,
                GiisErrorLog.Create(request, GiisRequestErrorKind.Check, now, "Check без messageId"));
            await CloseQueryAsync(closer, request, uow, now, cancellationToken);
            return;
        }

        string checkMethod;
        try
        {
            checkMethod = GiisMethodPair.CheckMethodFor(request.MethodName);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            request.Status = GiisRequestStatus.Error;
            request.ErrorCode = "unknown_method";
            request.ErrorInfoJson = JsonSerializer.Serialize(new { message = ex.Message }, FluxJson.Options);
            request.NextCheckAt = null;
            await PersistAsync(
                request,
                requests,
                steps,
                uow,
                now,
                cancellationToken,
                GiisErrorLog.Create(request, GiisRequestErrorKind.Check, now, ex.Message));
            await CloseQueryAsync(closer, request, uow, now, cancellationToken);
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

        if (check.IsPending || GiisRequestCheckMapper.ToStatus(check) == GiisRequestStatus.Processing)
        {
            if (GiisCheckPolicy.IsExhausted(request.CheckAttemptCount, request.CreatedAt, now))
            {
                FailExhausted(request, now);
            }
            else
            {
                request.Status = GiisRequestStatus.Processing;
                var delay = GiisCheckPolicy.DelayBeforeAttempt(request.CheckAttemptCount + 1, Random.Shared);
                request.CheckDelaySeconds = (int)Math.Round(delay.TotalSeconds, MidpointRounding.AwayFromZero);
                request.NextCheckAt = now.Add(delay);
            }

            var exhausted = request.Status == GiisRequestStatus.Error
                ? CheckError(request, now)
                : null;
            await PersistAsync(request, requests, steps, uow, now, cancellationToken, exhausted);
            if (request.Status == GiisRequestStatus.Error)
            {
                await CloseQueryAsync(closer, request, uow, now, cancellationToken);
            }

            return;
        }

        var status = GiisRequestCheckMapper.ToStatus(check);
        var checkMessage = GiisErrorLog.DescribeCheck(check);
        request.Status = status;
        request.ErrorCode = status is GiisRequestStatus.Error or GiisRequestStatus.PartialSuccess
            ? check.ErrorCode
            : null;
        request.ErrorInfoJson = checkMessage is null || status is not (GiisRequestStatus.Error or GiisRequestStatus.PartialSuccess)
            ? null
            : JsonSerializer.Serialize(new { message = checkMessage, isFatal = check.IsFatal }, FluxJson.Options);
        request.NextCheckAt = status is GiisRequestStatus.SentToProxy or GiisRequestStatus.Processing
            ? request.NextCheckAt
            : null;

        if (request.PlanStepId is { } stepId
            && status is GiisRequestStatus.Success or GiisRequestStatus.PartialSuccess or GiisRequestStatus.Error)
        {
            var step = await steps.GetByIdAsync(stepId, cancellationToken);
            if (step is not null)
            {
                step.ObservedResultJson = GiisRequestCheckMapper.ToObservedResultJson(check);
                step.Status = status switch
                {
                    GiisRequestStatus.Success => PlanStepStatus.Completed,
                    GiisRequestStatus.PartialSuccess => PlanStepStatus.PartialSuccess,
                    _ => PlanStepStatus.Failed,
                };
                step.UpdatedAt = now;
                await steps.UpdateAsync(step, cancellationToken);
            }
        }

        logger.LogInformation(
            "CheckWorker: {Method} giis_request {Id} → {Status} (attempt {Attempt}).",
            checkMethod,
            request.Id,
            status,
            request.CheckAttemptCount);

        var logged = status is GiisRequestStatus.Error or GiisRequestStatus.PartialSuccess
            ? GiisErrorLog.Create(request, GiisRequestErrorKind.Check, now, checkMessage)
            : null;
        await PersistAsync(request, requests, steps, uow, now, cancellationToken, logged);
        await CloseQueryAsync(closer, request, uow, now, cancellationToken);
    }

    private static async Task CloseQueryAsync(
        GiisQueryCloser closer,
        Flux.Domain.Entities.GiisRequest request,
        IUnitOfWork uow,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await closer.CloseForRequestAsync(request, now, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    private static Flux.Domain.Entities.GiisRequestError CheckError(
        Flux.Domain.Entities.GiisRequest request,
        DateTimeOffset now) =>
        GiisErrorLog.Create(request, GiisRequestErrorKind.Check, now, "Лимит Check: 100 попыток или 24 часа.");

    private static void FailExhausted(Flux.Domain.Entities.GiisRequest request, DateTimeOffset now)
    {
        request.Status = GiisRequestStatus.Error;
        request.ErrorCode = "check_exhausted";
        request.ErrorInfoJson = JsonSerializer.Serialize(new
        {
            message = "Лимит Check: 100 попыток или 24 часа.",
            attempts = request.CheckAttemptCount,
        }, FluxJson.Options);
        request.NextCheckAt = null;
        request.UpdatedAt = now;
    }

    private async Task PersistAsync(
        Flux.Domain.Entities.GiisRequest request,
        IGiisRequestRepository requests,
        IPlanStepRepository steps,
        IUnitOfWork uow,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Flux.Domain.Entities.GiisRequestError? error = null)
    {
        if (error is not null)
        {
            await requests.AddErrorAsync(error, cancellationToken);
        }

        if (request.Status == GiisRequestStatus.Error && request.PlanStepId is { } stepId)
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
