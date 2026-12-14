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
    IGiisRequestRepository requests,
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
                GiisRequestId = requestGuid,
                Status = PlanStepStatus.Dispatched,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await requests.AddAsync(
            new GiisRequest
            {
                Id = requestGuid,
                MethodName = GiisMethodPair.SendGetBatch,
                SourceDocument = value,
                RequestId = keyName + ":" + submission,
                IdempotencyKey = $"{GoalTypes.GiisQuery}|{value}|{GiisMethodPair.SendGetBatch}|{submission}",
                Status = GiisRequestStatus.New,
                IsMutating = false,
                PlanStepId = stepId,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Очередь и архив SendGetBatch, новые сверху, и счётчики по всем статусам.</summary>
    public async Task<GiisQueueScreen> LoadAsync(
        int take,
        GiisRequestStatus? status,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var counts = await requests.CountByMethodAsync(GiisMethodPair.SendGetBatch, cancellationToken);
        var live = await requests.ListRecentByMethodAsync(
            GiisMethodPair.SendGetBatch, take, status, search, cancellationToken);
        var archived = await requests.ListRecentArchiveByMethodAsync(
            GiisMethodPair.SendGetBatch, take, status, search, cancellationToken);
        var rows = live.Select(ToRow)
            .Concat(archived.Select(ToArchiveRow))
            .OrderByDescending(x => x.UpdatedAt)
            .Take(take)
            .ToList();
        return new GiisQueueScreen(rows, counts);
    }

    private static GiisRequestRow ToRow(GiisRequest x) => new(
        x.Id,
        x.SeqId,
        "Очередь",
        x.Status,
        x.GiisStatus,
        x.MessageId,
        KeyLabel(x.RequestId),
        x.SourceDocument,
        x.ErrorCode,
        ErrorText(x.ErrorInfoJson),
        x.CreatedAt,
        x.UpdatedAt,
        ArchivedAt: null,
        x.CheckResponseXml,
        x.SendRequestXml,
        x.CheckAttemptCount);

    private static GiisRequestRow ToArchiveRow(GiisRequestArchive x) => new(
        x.Id,
        x.SeqId,
        "Архив",
        x.Status,
        x.GiisStatus,
        x.MessageId,
        KeyLabel(x.RequestId),
        x.SourceDocument,
        x.ErrorCode,
        ErrorText(x.ErrorInfoJson),
        x.CreatedAt,
        x.UpdatedAt,
        x.ArchivedAt,
        x.CheckResponseXml,
        x.SendRequestXml,
        x.CheckAttemptCount);

    private static string KeyLabel(string requestId)
    {
        if (requestId.StartsWith("uin:", StringComparison.Ordinal))
        {
            return "UIN_INP";
        }

        if (requestId.StartsWith("setId:", StringComparison.Ordinal))
        {
            return "setID";
        }

        return "—";
    }

    private static string? ErrorText(string? errorInfoJson)
    {
        if (string.IsNullOrWhiteSpace(errorInfoJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(errorInfoJson);
            if (doc.RootElement.TryGetProperty("message", out var message))
            {
                return message.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return errorInfoJson;
    }

    /// <summary>Сбои запроса для вкладки истории. Успех сюда не входит.</summary>
    public async Task<IReadOnlyList<GiisRequestErrorRow>> ListErrorsAsync(
        Guid gisRequestId,
        CancellationToken cancellationToken = default)
    {
        var rows = await requests.ListErrorsAsync(gisRequestId, cancellationToken);
        return rows.Select(x => new GiisRequestErrorRow(
            x.AttemptNo,
            x.Kind,
            x.CreatedAt,
            x.Status,
            x.GiisStatus,
            x.ErrorCode,
            x.Message)).ToList();
    }
}

/// <summary>Строки экрана и счётчики по всем запросам метода.</summary>
public sealed record GiisQueueScreen(
    IReadOnlyList<GiisRequestRow> Rows,
    IReadOnlyDictionary<GiisRequestStatus, int> Counts);

/// <summary>Строка очереди или архива для экрана.</summary>
public sealed record GiisRequestRow(
    Guid Id,
    long SeqId,
    string Place,
    GiisRequestStatus Status,
    string? GiisStatus,
    Guid? MessageId,
    string KeyName,
    string SourceDocument,
    string? ErrorCode,
    string? ErrorText,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    string? CheckResponseXml,
    string? SendRequestXml,
    int CheckAttemptCount);

/// <summary>Одна строка истории сбоев.</summary>
public sealed record GiisRequestErrorRow(
    int AttemptNo,
    GiisRequestErrorKind Kind,
    DateTimeOffset CreatedAt,
    GiisRequestStatus Status,
    string? GiisStatus,
    string? ErrorCode,
    string? Message);
