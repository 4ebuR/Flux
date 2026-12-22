namespace Flux.Application.LotLoad;

/// <summary>Имена этапов LotLoad на экране задач.</summary>
public static class LotLoadStageNames
{
    /// <summary>Задача взята из CADAS.</summary>
    public const string Claim = "Захват задачи";

    /// <summary>Ждём ИНП родительской ведомости.</summary>
    public const string Parent = "Родительская ведомость";

    /// <summary>Пишем строку лота.</summary>
    public const string LotOverlay = "Запись лота в CADAS";

    /// <summary>SendGetBatch по ИНП родителя.</summary>
    public const string GetBatch = "Чтение ведомости в ГИИС";

    /// <summary>Сверка массы ведомости.</summary>
    public const string Mass = "Проверка массы";

    /// <summary>Пишем строки пакетов.</summary>
    public const string Packets = "Запись пакетов в CADAS";

    /// <summary>SendBatch пакетов.</summary>
    public const string Send = "Регистрация пакетов";

    /// <summary>CheckBatch по отправленным пакетам.</summary>
    public const string CheckSend = "Проверка регистрации";

    /// <summary>Чтение детей ведомости.</summary>
    public const string Lookup = "Сверка номеров";

    /// <summary>Закрытие задачи.</summary>
    public const string Close = "Закрытие задачи";
}
