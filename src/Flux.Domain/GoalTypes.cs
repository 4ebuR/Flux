namespace Flux.Domain;

/// <summary>
/// Имена целей. В работе LotLoad и поиск дубликатов.
/// </summary>
public static class GoalTypes
{
    /// <summary>Загрузка лота бриллиантов (замена LoadLot).</summary>
    public const string LotLoad = "LotLoad";

    /// <summary>Разовый запрос чтения ГИИС с экрана. Не пишет в CADAS.</summary>
    public const string GiisQuery = "GiisQuery";

    /// <summary>Поиск одинаковых номеров пакетов в детях партии. Только чтение.</summary>
    public const string DuplicateSearch = "DuplicateSearch";
}

/// <summary>
/// Экранный поиск дубликатов. Это не метод каталога giis_method.
/// </summary>
public static class DuplicateSearchTask
{
    /// <summary>Значение пункта в форме создания запроса.</summary>
    public const string FormValue = "duplicate-search";

    /// <summary>Размер страницы SendGetBatch и SendGetBatchHierarchy.</summary>
    public const int PageSize = 500;

    /// <summary>Иерархия для поиска всегда читает детей.</summary>
    public const string Relation = "child";
}
