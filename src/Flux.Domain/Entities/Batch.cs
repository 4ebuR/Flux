namespace Flux.Domain.Entities;

/// <summary>
/// Бизнес-партия драгоценных камней (стабильный идентификатор на всю историю).
/// </summary>
public sealed class Batch
{
    /// <summary>Унутренний идентификатор партии.</summary>
    public Guid Id { get; set; }

    /// <summary>Документ учётной системы.</summary>
    public string SourceDocument { get; set; } = string.Empty;

    /// <summary>Время создания записи (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>История версий партии.</summary>
    public ICollection<BatchVersion> Versions { get; set; } = [];
}
