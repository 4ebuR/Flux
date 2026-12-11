using System.Text.Json;
using System.Text.Json.Serialization;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Разовый SendGetBatch с экрана. Пишет только FluxDb. CADAS и SOAP не вызывает.
/// </summary>
public sealed class GiisReadInquiry(
    IBusinessGoalRepository goals,
    IPlanStepRepository steps,
    IGisRequestRepository requests,
    IUnitOfWork uow,
    IClock clock)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Ставит один запрос в очередь Sender.</summary>
    public async Task SubmitAsync(
        string keyName,
        string keyValue,
        int? page,
        int? size,
        CancellationToken cancellationToken = default)
    {
        if (keyName is not ("uin" or "setId"))
        {
            throw new InvalidOperationException("Ключ SendGetBatch: uin или setId.");
        }

        var value = keyValue.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("Значение ключа пустое.");
        }

        if (value.Length > 120)
        {
            throw new InvalidOperationException("Значение ключа длиннее 120 символов.");
        }

        var payload = new Dictionary<string, object?> { [keyName] = value };
        if (page is not null)
        {
            payload["page"] = page;
        }

        if (size is not null)
        {
            payload["size"] = size;
        }

        var planned = JsonSerializer.Serialize(payload, Json);
        var now = clock.UtcNow;
        var goalId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        var requestGuid = Guid.NewGuid();
        var submission = requestGuid.ToString("N");

        await goals.AddAsync(
            new BusinessGoal
            {
                Id = goalId,
                GoalType = GoalTypes.GiisQuery,
                Status = BusinessGoalStatus.Executing,
                SourceDocument = value,
                TargetParamsJson = planned,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await steps.AddAsync(
            new PlanStep
            {
                Id = stepId,
                BusinessGoalId = goalId,
                WaveNumber = 0,
                MethodName = GiisMethodPair.SendGetBatch,
                PlannedParamsJson = planned,
                GisRequestId = requestGuid,
                Status = PlanStepStatus.Dispatched,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await requests.AddAsync(
            new GisRequest
            {
                Id = requestGuid,
                MethodName = GiisMethodPair.SendGetBatch,
                SourceDocument = value,
                RequestId = submission,
                IdempotencyKey = $"{GoalTypes.GiisQuery}|{value}|{GiisMethodPair.SendGetBatch}|{submission}",
                Status = GisRequestStatus.New,
                IsMutating = false,
                PlanStepId = stepId,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Очередь и архив SendGetBatch, новые сверху.</summary>
    public async Task<IReadOnlyList<GiisRequestRow>> ListAsync(int take, CancellationToken cancellationToken = default)
    {
        var live = await requests.ListRecentByMethodAsync(GiisMethodPair.SendGetBatch, take, cancellationToken);
        var archived = await requests.ListRecentArchiveByMethodAsync(GiisMethodPair.SendGetBatch, take, cancellationToken);
        return live.Select(x => new GiisRequestRow(
                x.Id,
                "Очередь",
                x.Status,
                x.GiisStatus,
                x.MessageId,
                x.SourceDocument,
                x.ErrorCode,
                x.CreatedAt,
                x.UpdatedAt,
                ArchivedAt: null,
                x.CheckResponseXml,
                x.CheckAttemptCount))
            .Concat(archived.Select(x => new GiisRequestRow(
                x.Id,
                "Архив",
                x.Status,
                x.GiisStatus,
                x.MessageId,
                x.SourceDocument,
                x.ErrorCode,
                x.CreatedAt,
                x.UpdatedAt,
                x.ArchivedAt,
                x.CheckResponseXml,
                x.CheckAttemptCount)))
            .OrderByDescending(x => x.UpdatedAt)
            .Take(take)
            .ToList();
    }
}

/// <summary>Строка очереди или архива для экрана.</summary>
public sealed record GiisRequestRow(
    Guid Id,
    string Place,
    GisRequestStatus Status,
    string? GiisStatus,
    Guid? MessageId,
    string SourceDocument,
    string? ErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    string? CheckResponseXml,
    int CheckAttemptCount);
