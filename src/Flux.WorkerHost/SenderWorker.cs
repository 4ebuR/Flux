using System.Text.Json;
using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Flux.WorkerHost;

/// <summary>
/// Send для gis_request в статусе New. Не повторяет Send, если уже есть messageId.
/// XML собирает адаптер из PlannedParamsJson.
/// </summary>
public sealed class SenderWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<SenderWorker> logger,
    IOptions<WorkersOptions> workersOptions) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(1, workersOptions.Value.SenderPollSeconds));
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
                logger.LogError(ex, "SenderWorker: сбой тика.");
            }

            await Task.Delay(poll, stoppingToken);
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var requests = scope.ServiceProvider.GetRequiredService<IGisRequestRepository>();
        var steps = scope.ServiceProvider.GetRequiredService<IPlanStepRepository>();
        var payload = scope.ServiceProvider.GetRequiredService<IGiisPayloadBuilder>();
        var client = scope.ServiceProvider.GetRequiredService<IGiisProxyClient>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var batchSize = Math.Max(1, workersOptions.Value.SenderBatchSize);
        var due = await requests.ListReadyToSendAsync(batchSize, cancellationToken);
        foreach (var request in due)
        {
            await SendOneAsync(request, requests, steps, payload, client, clock, uow, cancellationToken);
        }
    }

    private async Task SendOneAsync(
        Flux.Domain.Entities.GisRequest request,
        IGisRequestRepository requests,
        IPlanStepRepository steps,
        IGiisPayloadBuilder payload,
        IGiisProxyClient client,
        IClock clock,
        IUnitOfWork uow,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        request.UpdatedAt = now;

        if (request.MessageId.HasValue)
        {
            logger.LogWarning(
                "SenderWorker: gis_request {Id} уже имеет messageId, Send пропущен.",
                request.Id);
            request.Status = GisRequestStatus.SentToProxy;
            await requests.UpdateAsync(request, cancellationToken);
            await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
            return;
        }

        string xml;
        try
        {
            if (request.PlanStepId is not { } stepId)
            {
                throw new InvalidOperationException("gis_request без PlanStepId: адаптер не из чего собрать XML.");
            }

            var step = await steps.GetByIdAsync(stepId, cancellationToken)
                       ?? throw new InvalidOperationException($"plan_step {stepId} не найден.");
            xml = payload.BuildRequestXml(request.MethodName, step.PlannedParamsJson);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SenderWorker: не собрали XML для {Id}.", request.Id);
            Fail(request, now, "payload", ex.Message, isFatal: true);
            await MarkStepIfRequestFailedAsync(request, steps, now, cancellationToken);
            await requests.UpdateAsync(request, cancellationToken);
            await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
            return;
        }

        var send = await client.SendAsync(new GiisSendRequest(request.MethodName, xml), cancellationToken);
        request.SendRequestXml = $"<SendPayload>{xml}</SendPayload>";
        request.SendResponseXml = string.IsNullOrWhiteSpace(send.ResponseXml) ? null : RedactSecret(send.ResponseXml);

        if (send.MessageId is { } messageId)
        {
            request.MessageId = messageId;
            request.Status = GisRequestStatus.SentToProxy;
            request.ErrorCode = null;
            request.ErrorInfoJson = null;
            var delay = GiisCheckPolicy.DelayBeforeAttempt(1, Random.Shared);
            request.CheckDelaySeconds = (int)Math.Round(delay.TotalSeconds, MidpointRounding.AwayFromZero);
            request.NextCheckAt = now.Add(delay);
            logger.LogInformation(
                "SenderWorker: Send {Method} gis_request {Id} → messageId {MessageId}.",
                request.MethodName,
                request.Id,
                messageId);
        }
        else
        {
            Fail(request, now, send.ErrorCode ?? "send_failed", send.ErrorMessage ?? "Send без messageId", send.IsFatal);
            if (!send.IsFatal)
            {
                request.Status = GisRequestStatus.New;
                request.MessageId = null;
                logger.LogWarning(
                    "SenderWorker: временный сбой Send {Id}: {Error}. Повторим.",
                    request.Id,
                    send.ErrorMessage);
            }
            else
            {
                logger.LogError("SenderWorker: фатальный Send {Id}: {Error}.", request.Id, send.ErrorMessage);
            }
        }

        await MarkStepIfRequestFailedAsync(request, steps, now, cancellationToken);
        await requests.UpdateAsync(request, cancellationToken);
        await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
    }

    private static async Task MarkStepIfRequestFailedAsync(
        Flux.Domain.Entities.GisRequest request,
        IPlanStepRepository steps,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Status != GisRequestStatus.Error || request.PlanStepId is not { } stepId)
        {
            return;
        }

        var step = await steps.GetByIdAsync(stepId, cancellationToken);
        if (step is not null && PlanStepFailure.TryMark(step, now))
        {
            await steps.UpdateAsync(step, cancellationToken);
        }
    }

    private static void Fail(
        Flux.Domain.Entities.GisRequest request,
        DateTimeOffset now,
        string code,
        string message,
        bool isFatal)
    {
        request.ErrorCode = code;
        request.ErrorInfoJson = JsonSerializer.Serialize(new { message, isFatal });
        request.UpdatedAt = now;
        if (isFatal)
        {
            request.Status = GisRequestStatus.Error;
            request.NextCheckAt = null;
        }
    }

    private async Task SaveIgnoringConcurrencyAsync(IUnitOfWork uow, CancellationToken cancellationToken)
    {
        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("SenderWorker: конфликт RowVersion, тик пропустит строку.");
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
