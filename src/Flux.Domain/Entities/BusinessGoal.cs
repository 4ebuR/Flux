using Flux.Domain.Enums;

namespace Flux.Domain.Entities;

/// <summary>
/// Бизнес-цель верхнего уровня (намерение учётной системы).
/// </summary>
public sealed class BusinessGoal
{
    /// <summary>Уникальный идентификатор цели.</summary>
    public Guid Id { get; set; }

    /// <summary>Кластерный порядковый ключ (вставки в конец страниц).</summary>
    public long SeqId { get; set; }

    /// <summary>Тип цели, например LotLoad.</summary>
    public string GoalType { get; set; } = string.Empty;

    /// <summary>Цель запущена с экрана. Цель поставщика — false.</summary>
    public bool IsManual { get; set; }

    /// <summary>JSON с входными параметрами цели.</summary>
    public string TargetParamsJson { get; set; } = "{}";

    /// <summary>Текущий статус выполнения цели.</summary>
    public BusinessGoalStatus Status { get; set; } = BusinessGoalStatus.Planning;

    /// <summary>Ссылка на партию Flux, если цель привязана к партии.</summary>
    public Guid? BatchId { get; set; }

    /// <summary>Документ-источник во внешней системе (например GUID лота CADAS).</summary>
    public string SourceDocument { get; set; } = string.Empty;

    /// <summary>Время создания записи (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Время последнего изменения (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Версия строки для оптимистической блокировки.</summary>
    public byte[] RowVersion { get; set; } = [];

    /// <summary>Шаги плана, принадлежащие цели.</summary>
    public ICollection<PlanStep> PlanSteps { get; set; } = [];
}
