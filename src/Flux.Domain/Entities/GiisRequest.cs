using Flux.Domain.Enums;

namespace Flux.Domain.Entities;

/// <summary>
/// Транспортный запрос к GIIS (гарантированная доставка Send/Check).
/// </summary>
public sealed class GiisRequest
{
    /// <summary>Уникальный идентификатор записи.</summary>
    public Guid Id { get; set; }

    /// <summary>Кластерный порядковый ключ (вставки в конец страниц).</summary>
    public long SeqId { get; set; }

    /// <summary>Имя метода GIIS.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>Документ учётной системы (часть idempotency key).</summary>
    public string SourceDocument { get; set; } = string.Empty;

    /// <summary>Идентификатор запроса (часть idempotency key).</summary>
    public string RequestId { get; set; } = string.Empty;

    /// <summary>Составной ключ идемпотентности.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>messageId от GIIS после успешного Send.</summary>
    public Guid? MessageId { get; set; }

    /// <summary>Сырой статус GIIS: ACCEPTED, PROCESSING, PREPARED.</summary>
    public string? GiisStatus { get; set; }

    /// <summary>Внутренний статус Flux.</summary>
    public GiisRequestStatus Status { get; set; } = GiisRequestStatus.New;

    /// <summary>XML отправленного запроса.</summary>
    public string? SendRequestXml { get; set; }

    /// <summary>XML ответа Send.</summary>
    public string? SendResponseXml { get; set; }

    /// <summary>XML ответа Check.</summary>
    public string? CheckResponseXml { get; set; }

    /// <summary>Число уже выполненных Check (не Send). Лимит — <see cref="Flux.Domain.GiisCheckPolicy.MaxAttempts"/>.</summary>
    public int CheckAttemptCount { get; set; }

    /// <summary>Последняя вычисленная задержка перед Check, секунды (диагностика). Считается по <see cref="Flux.Domain.GiisCheckPolicy"/>.</summary>
    public int CheckDelaySeconds { get; set; }

    /// <summary>Время следующего допустимого Check (UTC).</summary>
    public DateTimeOffset? NextCheckAt { get; set; }

    /// <summary>Меняет ли метод данные в GIIS.</summary>
    public bool IsMutating { get; set; }

    /// <summary>Запрос цели, запущенной с экрана. Копия признака цели.</summary>
    public bool IsManual { get; set; }

    /// <summary>Код ошибки.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>JSON с деталями ошибки.</summary>
    public string? ErrorInfoJson { get; set; }

    /// <summary>Ссылка на шаг плана, породивший запрос.</summary>
    public Guid? PlanStepId { get; set; }

    /// <summary>Время создания записи (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Время последнего изменения (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Версия строки для оптимистической блокировки.</summary>
    public byte[] RowVersion { get; set; } = [];

    /// <summary>Шаг плана.</summary>
    public PlanStep? PlanStep { get; set; }
}
