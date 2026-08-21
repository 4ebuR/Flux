namespace Flux.Domain.Entities;

/// <summary>
/// Связь «родительская версия → дочерняя версия» (SendBatch + parentList).
/// </summary>
public sealed class BatchLineage
{
    /// <summary>Идентификатор родительской версии.</summary>
    public Guid ParentVersionId { get; set; }

    /// <summary>Идентификатор дочерней версии.</summary>
    public Guid ChildVersionId { get; set; }

    /// <summary>Родительская версия.</summary>
    public BatchVersion? ParentVersion { get; set; }

    /// <summary>Дочерняя версия.</summary>
    public BatchVersion? ChildVersion { get; set; }
}
