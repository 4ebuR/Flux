namespace Flux.Domain.Entities;

/// <summary>
/// Справочник методов GIIS и их ограничений (данные, не код).
/// </summary>
public sealed class GiisMethod
{
    /// <summary>Имя метода GIIS, например SendBatch.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>Меняет ли метод данные в GIIS.</summary>
    public bool IsMutating { get; set; }

    /// <summary>Максимальное число объектов в одном пакете.</summary>
    public int? MaxObjects { get; set; }

    /// <summary>Максимальный размер XML-пакета в символах.</summary>
    public int? MaxXmlSize { get; set; }

    /// <summary>JSON с прочими ограничениями (source: documented/empirical).</summary>
    public string ConstraintsJson { get; set; } = "{}";
}
