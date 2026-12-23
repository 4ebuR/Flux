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
/// Send для giis_request в статусе New. Не повторяет Send, если уже есть messageId.
/// Без messageId — не больше 10 попыток на строку, затем Error.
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
        var requests = scope.ServiceProvider.GetRequiredService<IGiisRequestRepository>();
        var steps = scope.ServiceProvider.GetRequiredService<IPlanStepRepository>();
        var payload = scope.ServiceProvider.GetRequiredService<IGiisPayloadBuilder>();
        var client = scope.ServiceProvider.GetRequiredService<IGiisProxyClient>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var closer = scope.ServiceProvider.GetRequiredService<GiisQueryCloser>();

        var batchSize = Math.Max(1, workersOptions.Value.SenderBatchSize);
        var due = await requests.ListReadyToSendAsync(batchSize, cancellationToken);
        foreach (var request in due)
        {
            await SendOneAsync(request, requests, steps, payload, client, clock, uow, closer, cancellationToken);
        }
    }

    private async Task SendOneAsync(
        Flux.Domain.Entities.GiisRequest request,
        IGiisRequestRepository requests,
        IPlanStepRepository steps,
        IGiisPayloadBuilder payload,
        IGiisProxyClient client,
        IClock clock,
        IUnitOfWork uow,
        GiisQueryCloser closer,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        request.UpdatedAt = now;

        if (request.MessageId.HasValue)
        {
            logger.LogWarning(
                "SenderWorker: giis_request {Id} уже имеет messageId, Send пропущен.",
                request.Id);
            request.Status = GiisRequestStatus.SentToProxy;
            await requests.UpdateAsync(request, cancellationToken);
            await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
            return;
        }

        string xml;
        try
        {
            if (request.PlanStepId is not { } stepId)
            {
                throw new InvalidOperationException("giis_request без PlanStepId: адаптер не из чего собрать XML.");
            }

            var step = await steps.GetByIdAsync(stepId, cancellationToken)
                       ?? throw new InvalidOperationException($"plan_step {stepId} не найден.");
            xml = payload.BuildRequestXml(request.MethodName, step.PlannedParamsJson);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SenderWorker: не собрали XML для {Id}.", request.Id);
            await FailSendAsync(request, requests, now, "payload", ex.Message, isFatal: true, cancellationToken);
            await MarkStepIfRequestFailedAsync(request, steps, now, cancellationToken);
            await requests.UpdateAsync(request, cancellationToken);
            await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
            await CloseQueryIfFailedAsync(closer, request, uow, now, cancellationToken);
            return;
        }

        var send = await client.SendAsync(new GiisSendRequest(request.MethodName, xml), cancellationToken);
        request.SendRequestXml = $"<SendPayload>{xml}</SendPayload>";
        request.SendResponseXml = string.IsNullOrWhiteSpace(send.ResponseXml) ? null : RedactSecret(send.ResponseXml);

        if (send.MessageId is { } messageId)
        {
            request.MessageId = messageId;
            request.Status = GiisRequestStatus.SentToProxy;
            request.ErrorCode = null;
            request.ErrorInfoJson = null;
            var delay = GiisCheckPolicy.DelayBeforeAttempt(1, Random.Shared);
            request.CheckDelaySeconds = (int)Math.Round(delay.TotalSeconds, MidpointRounding.AwayFromZero);
            request.NextCheckAt = now.Add(delay);
            logger.LogInformation(
                "SenderWorker: Send {Method} giis_request {Id} → messageId {MessageId}.",
                request.MethodName,
                request.Id,
                messageId);
        }
        else
        {
            var sendMessage = send.ErrorMessage ?? "Send без messageId";
            await FailSendAsync(
                request,
                requests,
                now,
                send.ErrorCode ?? "send_failed",
                sendMessage,
                send.IsFatal,
                cancellationToken);
            logger.LogError(
                "SenderWorker: Send {Id} без messageId, попытка будет не больше {Max}.",
                request.Id,
                GiisSendPolicy.MaxAttempts);
        }

        await MarkStepIfRequestFailedAsync(request, steps, now, cancellationToken);
        await requests.UpdateAsync(request, cancellationToken);
        await SaveIgnoringConcurrencyAsync(uow, cancellationToken);
        await CloseQueryIfFailedAsync(closer, request, uow, now, cancellationToken);
    }

    private static async Task CloseQueryIfFailedAsync(
        GiisQueryCloser closer,
        Flux.Domain.Entities.GiisRequest request,
        IUnitOfWork uow,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Status != GiisRequestStatus.Error)
        {
            return;
        }

        await closer.CloseForRequestAsync(request, now, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    private static async Task MarkStepIfRequestFailedAsync(
        Flux.Domain.Entities.GiisRequest request,
        IPlanStepRepository steps,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Status != GiisRequestStatus.Error || request.PlanStepId is not { } stepId)
        {
            return;
        }

        var step = await steps.GetByIdAsync(stepId, cancellationToken);
        if (step is not null && PlanStepFailure.TryMark(step, now))
        {
            await steps.UpdateAsync(step, cancellationToken);
        }
    }

    private static async Task FailSendAsync(
        Flux.Domain.Entities.GiisRequest request,
        IGiisRequestRepository requests,
        DateTimeOffset now,
        string code,
        string message,
        bool isFatal,
        CancellationToken cancellationToken)
    {
        await requests.AddErrorAsync(
            GiisErrorLog.Create(request, GiisRequestErrorKind.Send, now, message, GiisRequestStatus.Error),
            cancellationToken);
        var saved = await requests.ListErrorsAsync(request.Id, cancellationToken);
        var attempt = saved.Count(x => x.Kind == GiisRequestErrorKind.Send) + 1;
        request.ErrorCode = code;
        request.ErrorInfoJson = JsonSerializer.Serialize(new { message, isFatal, attempt }, FluxJson.Options);
        request.UpdatedAt = now;
        request.NextCheckAt = null;
        request.Status = attempt >= GiisSendPolicy.MaxAttempts
            ? GiisRequestStatus.Error
            : GiisRequestStatus.New;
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
