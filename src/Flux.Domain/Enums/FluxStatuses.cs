namespace Flux.Domain.Enums;

/// <summary>
/// Статус бизнес-цели верхнего уровня.
/// </summary>
public enum BusinessGoalStatus
{
    /// <summary>Цель создана, план формируется.</summary>
    Planning = 0,

    /// <summary>Цель выполняется (есть активные шаги или волны).</summary>
    Executing = 1,

    /// <summary>Цель достигнута успешно.</summary>
    Completed = 2,

    /// <summary>Цель завершена с ошибкой, дальнейшее выполнение невозможно.</summary>
    Failed = 3,

    /// <summary>Цель остановлена оператором или системой.</summary>
    Stopped = 4,

    /// <summary>
    /// Цель захвачена, но не может стартовать: не выполнен predecessor
    /// (для LotLoad — родительская ведомость ещё не загружена в ГИИС).
    /// Не ошибка: после появления DmdkCode выполнение продолжается.
    /// </summary>
    Waiting = 5,
}

/// <summary>
/// Статус шага плана выполнения бизнес-цели.
/// </summary>
public enum PlanStepStatus
{
    /// <summary>Шаг запланирован, запрос в GIIS ещё не отправлен.</summary>
    Planned = 0,

    /// <summary>Шаг передан транспортному слою (создан GiisRequest).</summary>
    Dispatched = 1,

    /// <summary>Шаг выполнен успешно по всем объектам пакета.</summary>
    Completed = 2,

    /// <summary>Часть объектов успешна, часть — с ошибкой (требуется новая волна).</summary>
    PartialSuccess = 3,

    /// <summary>Шаг завершён с ошибкой.</summary>
    Failed = 4,

    /// <summary>Шаг пропущен планировщиком (не требует выполнения).</summary>
    Skipped = 5,
}

/// <summary>
/// Внутренний статус транспортного запроса к GIIS (Send/Check).
/// </summary>
public enum GiisRequestStatus
{
    /// <summary>Запрос создан, отправка не выполнялась.</summary>
    New = 0,

    /// <summary>Запрос отправлен в ProxyService, получен messageId.</summary>
    SentToProxy = 1,

    /// <summary>GIIS обрабатывает запрос (ожидается Check).</summary>
    Processing = 2,

    /// <summary>Операция завершена успешно.</summary>
    Success = 3,

    /// <summary>Частичный успех (есть success[] и failure[]).</summary>
    PartialSuccess = 4,

    /// <summary>Операция завершена с ошибкой.</summary>
    Error = 5,

    /// <summary>Запрос остановлен.</summary>
    Stopped = 6,
}

/// <summary>
/// Какой вызов записал строку в giis_request_error.
/// </summary>
public enum GiisRequestErrorKind
{
    /// <summary>Send не вернул messageId или не собрал XML.</summary>
    Send = 0,

    /// <summary>Check вернул ошибку, частичный успех или исчерпал лимит.</summary>
    Check = 1,

    /// <summary>Оператор снял запрос с очереди.</summary>
    Stop = 2,
}
