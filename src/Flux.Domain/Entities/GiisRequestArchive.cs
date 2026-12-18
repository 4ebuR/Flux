using Flux.Domain.Enums;

namespace Flux.Domain.Entities;

/// <summary>
/// Архив закрытого giis_request. Перенос, не копия: в операционной таблице строки нет.
/// </summary>
public sealed class GiisRequestArchive
{
    /// <summary>Тот же Guid, что у исходной строки.</summary>
    public Guid Id { get; set; }

    /// <summary>Тот же SeqId, что у исходной строки (кластер архива).</summary>
    public long SeqId { get; set; }

    /// <summary>Имя метода GIIS.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>Документ учётной системы.</summary>
    public string SourceDocument { get; set; } = string.Empty;

    /// <summary>Идентификатор запроса.</summary>
    public string RequestId { get; set; } = string.Empty;

    /// <summary>Ключ идемпотентности исходной строки.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>messageId ГИИС, если был.</summary>
    public Guid? MessageId { get; set; }

    /// <summary>Сырой статус GIIS.</summary>
    public string? GiisStatus { get; set; }

    /// <summary>Статус на момент архива.</summary>
    public GiisRequestStatus Status { get; set; }

    /// <summary>XML Send.</summary>
    public string? SendRequestXml { get; set; }

    /// <summary>XML ответа Send.</summary>
    public string? SendResponseXml { get; set; }

    /// <summary>XML ответа Check.</summary>
    public string? CheckResponseXml { get; set; }

    /// <summary>Число Check.</summary>
    public int CheckAttemptCount { get; set; }

    /// <summary>Последняя задержка Check.</summary>
    public int CheckDelaySeconds { get; set; }

    /// <summary>Когда планировался Check.</summary>
    public DateTimeOffset? NextCheckAt { get; set; }

    /// <summary>Мутирующий метод.</summary>
    public bool IsMutating { get; set; }

    /// <summary>Запрос цели, запущенной с экрана.</summary>
    public bool IsManual { get; set; }

    /// <summary>Код ошибки.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>JSON ошибки.</summary>
    public string? ErrorInfoJson { get; set; }

    /// <summary>Шаг плана на момент архива.</summary>
    public Guid? PlanStepId { get; set; }

    /// <summary>Создание исходной строки.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Последнее изменение исходной строки.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Когда перенесли в архив.</summary>
    public DateTimeOffset ArchivedAt { get; set; }

    /// <summary>Снимок операционной строки в архив.</summary>
    public static GiisRequestArchive From(GiisRequest source, DateTimeOffset archivedAt) =>
        new()
        {
            Id = source.Id,
            SeqId = source.SeqId,
            MethodName = source.MethodName,
            SourceDocument = source.SourceDocument,
            RequestId = source.RequestId,
            IdempotencyKey = source.IdempotencyKey,
            MessageId = source.MessageId,
            GiisStatus = source.GiisStatus,
            Status = source.Status,
            SendRequestXml = source.SendRequestXml,
            SendResponseXml = source.SendResponseXml,
            CheckResponseXml = source.CheckResponseXml,
            CheckAttemptCount = source.CheckAttemptCount,
            CheckDelaySeconds = source.CheckDelaySeconds,
            NextCheckAt = source.NextCheckAt,
            IsMutating = source.IsMutating,
            IsManual = source.IsManual,
            ErrorCode = source.ErrorCode,
            ErrorInfoJson = source.ErrorInfoJson,
            PlanStepId = source.PlanStepId,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt,
            ArchivedAt = archivedAt,
        };
}
