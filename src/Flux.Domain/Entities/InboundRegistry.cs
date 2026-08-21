namespace Flux.Domain.Entities;

/// <summary>
/// Реестр входящих заданий из внешних систем (идемпотентность poll из CADAS).
/// </summary>
public sealed class InboundRegistry
{
    /// <summary>Имя внешней системы, например CADAS.</summary>
    public string SourceSystem { get; set; } = string.Empty;

    /// <summary>Идентификатор сущности во внешней системе (GUID лота).</summary>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>Созданная бизнес-цель Flux.</summary>
    public Guid BusinessGoalId { get; set; }

    /// <summary>Время захвата задания (UTC).</summary>
    public DateTimeOffset ClaimedAt { get; set; }

    /// <summary>Связанная бизнес-цель.</summary>
    public BusinessGoal? BusinessGoal { get; set; }
}
