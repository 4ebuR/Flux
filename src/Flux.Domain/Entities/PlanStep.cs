using Flux.Domain.Enums;

namespace Flux.Domain.Entities;

/// <summary>
/// Шаг плана выполнения бизнес-цели (один вызов метода GIIS).
/// </summary>
public sealed class PlanStep
{
    /// <summary>Уникальный идентификатор шага.</summary>
    public Guid Id { get; set; }

    /// <summary>Кластерный порядковый ключ (вставки в конец страниц).</summary>
    public long SeqId { get; set; }

    /// <summary>Идентификатор родительской бизнес-цели.</summary>
    public Guid BusinessGoalId { get; set; }

    /// <summary>Номер волны (шаги одной волны могут выполняться параллельно).</summary>
    public int WaveNumber { get; set; }

    /// <summary>Имя метода GIIS, например SendBatch.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>JSON с расчётными параметрами шага.</summary>
    public string PlannedParamsJson { get; set; } = "{}";

    /// <summary>JSON с фактическим результатом после Check (ObservedResult).</summary>
    public string? ObservedResultJson { get; set; }

    /// <summary>Ссылка на транспортный запрос, если шаг отправлен.</summary>
    public Guid? GiisRequestId { get; set; }

    /// <summary>Текущий статус шага.</summary>
    public PlanStepStatus Status { get; set; } = PlanStepStatus.Planned;

    /// <summary>Время создания записи (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Время последнего изменения (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Версия строки для оптимистической блокировки.</summary>
    public byte[] RowVersion { get; set; } = [];

    /// <summary>Родительская бизнес-цель.</summary>
    public BusinessGoal? BusinessGoal { get; set; }

    /// <summary>Связанный транспортный запрос.</summary>
    public GiisRequest? GiisRequest { get; set; }
}
