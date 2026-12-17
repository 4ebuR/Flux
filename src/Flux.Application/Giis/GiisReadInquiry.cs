using System.Text.Json;
using System.Text.Json.Serialization;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Чтение партий с экрана. Пишет только FluxDb. CADAS и SOAP не вызывает.
/// </summary>
public sealed class GiisReadInquiry(
    IBusinessGoalRepository goals,
    IPlanStepRepository steps,
    IGiisRequestRepository requests,
    IGiisMethodRepository methods,
    IUnitOfWork uow,
    IClock clock)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Ставит один запрос чтения в очередь Sender.</summary>
    public async Task SubmitAsync(
        string methodName,
        string keyName,
        string keyValue,
        int? page,
        int? size,
        CancellationToken cancellationToken = default)
    {
        if (methodName == GiisMethodPair.SendGetBatch && keyName is not ("uin" or "setId"))
        {
            throw new InvalidOperationException("Ключ SendGetBatch: uin или setId.");
        }

        if (methodName == GiisMethodPair.SendGetBatchHierarchy && keyName is not ("child" or "parent"))
        {
            throw new InvalidOperationException("SendGetBatchHierarchy: направление child или parent.");
        }

        if (methodName is not (GiisMethodPair.SendGetBatch or GiisMethodPair.SendGetBatchHierarchy))
        {
            throw new InvalidOperationException("С экрана можно создать только SendGetBatch и SendGetBatchHierarchy.");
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

        var payload = new Dictionary<string, object?>();
        if (methodName == GiisMethodPair.SendGetBatchHierarchy)
        {
            payload["uin"] = value;
            payload["relation"] = keyName;
        }
        else
        {
            payload[keyName] = value;
        }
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
                MethodName = methodName,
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
                MethodName = methodName,
                SourceDocument = value,
                RequestId = keyName + ":" + submission,
                IdempotencyKey = $"{GoalTypes.GiisQuery}|{value}|{methodName}|{submission}",
                Status = GiisRequestStatus.New,
                IsMutating = false,
                PlanStepId = stepId,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Очередь и архив по отбору экрана. Счётчики считаются по всем запросам.</summary>
    public async Task<GiisQueueScreen> LoadAsync(
        GiisQueueFilter filter,
        CancellationToken cancellationToken = default)
    {
        var counts = await requests.CountByMethodAsync(null, cancellationToken);
        var live = filter.Place == GiisQueuePlace.Archive
            ? []
            : await requests.ListForScreenAsync(filter, cancellationToken);
        var archived = filter.Place == GiisQueuePlace.Queue
            ? []
            : await requests.ListArchiveForScreenAsync(filter, cancellationToken);
        var rows = live.Select(ToRow)
            .Concat(archived.Select(ToArchiveRow))
            .OrderByDescending(x => x.UpdatedAt)
            .Take(filter.Take)
            .ToList();
        return new GiisQueueScreen(rows, counts);
    }

    /// <summary>Каталог методов GIIS.</summary>
    public Task<IReadOnlyList<GiisMethod>> ListCatalogAsync(
        CancellationToken cancellationToken = default) =>
        methods.ListAllAsync(cancellationToken);

    /// <summary>Ключи SourceDocument, в которых есть фрагмент.</summary>
    public Task<IReadOnlyList<string>> FindKeysAsync(
        string fragment,
        CancellationToken cancellationToken = default) =>
        requests.ListSourceDocumentsAsync(fragment, 20, cancellationToken);

    private static GiisRequestRow ToRow(GiisRequest x) => new(
        x.Id,
        x.SeqId,
        "Очередь",
        x.MethodName,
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
        x.MethodName,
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

        if (requestId.StartsWith("child:", StringComparison.Ordinal))
        {
            return "child";
        }

        if (requestId.StartsWith("parent:", StringComparison.Ordinal))
        {
            return "parent";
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

    /// <summary>Ставит поиск дубликатов. Первую страницу создаёт планировщик.</summary>
    public async Task StartDuplicateSearchAsync(
        string keyName,
        string keyValue,
        CancellationToken cancellationToken = default)
    {
        if (keyName is not ("uin" or "setId"))
        {
            throw new InvalidOperationException("Ключ поиска дубликатов: uin или setId.");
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

        var now = clock.UtcNow;
        var snapshot = new DuplicateSearchSnapshot
        {
            Key = keyName,
            Value = value,
            Progress = "Ожидает отправку.",
        };
        await goals.AddAsync(
            new BusinessGoal
            {
                Id = Guid.NewGuid(),
                GoalType = GoalTypes.DuplicateSearch,
                Status = BusinessGoalStatus.Executing,
                SourceDocument = value,
                TargetParamsJson = snapshot.ToJson(),
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Последний поиск дубликатов для блока на экране.</summary>
    public async Task<DuplicateSearchView?> LoadLatestDuplicateAsync(
        CancellationToken cancellationToken = default)
    {
        var found = await goals.ListByGoalTypeAsync(GoalTypes.DuplicateSearch, 1, cancellationToken);
        var goal = found.FirstOrDefault();
        if (goal is null)
        {
            return null;
        }

        var snapshot = DuplicateSearchSnapshot.FromJson(goal.TargetParamsJson);
        return new DuplicateSearchView(
            goal.Id,
            snapshot.Key,
            snapshot.Value,
            DuplicateSearchSnapshot.FileNameFor(snapshot.Key, snapshot.Value),
            snapshot.Progress,
            snapshot.Error,
            snapshot.Ready,
            snapshot.Rows);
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
    string MethodName,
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

/// <summary>Блок результата поиска дубликатов.</summary>
public sealed record DuplicateSearchView(
    Guid GoalId,
    string Key,
    string Value,
    string FileName,
    string? Progress,
    string? Error,
    bool Ready,
    IReadOnlyList<DuplicateSearchRow> Rows);

/// <summary>Одна строка истории сбоев.</summary>
public sealed record GiisRequestErrorRow(
    int AttemptNo,
    GiisRequestErrorKind Kind,
    DateTimeOffset CreatedAt,
    GiisRequestStatus Status,
    string? GiisStatus,
    string? ErrorCode,
    string? Message);
