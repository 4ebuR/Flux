namespace Flux.Infrastructure.Cadas;

/// <summary>
/// Настройки чтения/write-back CADAS. Схему CADAS не меняем.
/// </summary>
public sealed class CadasOptions
{
    /// <summary>Имя секции.</summary>
    public const string SectionName = "Cadas";

    /// <summary>TaskTypeID DiamondLot в CADAS.</summary>
    public int DiamondLotTaskTypeId { get; set; } = 1;

    /// <summary>Корзина готовности (LoadLot: 1010).</summary>
    public int ReadyTaskStateId { get; set; } = 1010;

    /// <summary>Состояние «взято во Flux». 0 — не обновлять Tasks.</summary>
    public int ClaimTaskStateId { get; set; } = 1015;

    /// <summary>TaskState Finished у поставщика.</summary>
    public int FinishedTaskStateId { get; set; } = 100;

    /// <summary>SQL-схема таблиц CADAS. Пусто — имена без схемы, схема по умолчанию логина.</summary>
    public string Schema { get; set; } = "dmdk";
}
