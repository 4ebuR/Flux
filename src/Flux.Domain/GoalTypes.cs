namespace Flux.Domain;

/// <summary>
/// Имена целей. Сейчас в работе только LotLoad.
/// </summary>
public static class GoalTypes
{
    /// <summary>Загрузка лота бриллиантов (замена LoadLot).</summary>
    public const string LotLoad = "LotLoad";

    /// <summary>Разовый запрос чтения ГИИС с экрана. Не пишет в CADAS.</summary>
    public const string GiisQuery = "GiisQuery";
}
