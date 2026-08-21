namespace Flux.Domain.Entities;

/// <summary>
/// Неизменяемая версия состояния партии (один ИНП на версию).
/// </summary>
public sealed class BatchVersion
{
    /// <summary>Уникальный идентификатор версии.</summary>
    public Guid Id { get; set; }

    /// <summary>Идентификатор партии.</summary>
    public Guid BatchId { get; set; }

    /// <summary>ИНП, присвоенный GIIS на этой версии.</summary>
    public string Inp { get; set; } = string.Empty;

    /// <summary>Масса партии на этой версии.</summary>
    public decimal Weight { get; set; }

    /// <summary>Признак текущей (актуальной) версии для планировщика.</summary>
    public bool IsCurrent { get; set; }

    /// <summary>Шаг плана, породивший версию (NULL для внешних партий).</summary>
    public Guid? ProducedByStepId { get; set; }

    /// <summary>JSON с дополнительными характеристиками (OKPD2, classCode и т.д.).</summary>
    public string? CharacteristicsJson { get; set; }

    /// <summary>Время фиксации версии (UTC).</summary>
    public DateTimeOffset FetchedAt { get; set; }

    /// <summary>Партия-владелец.</summary>
    public Batch? Batch { get; set; }
}
