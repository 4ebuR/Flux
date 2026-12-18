namespace Flux.Application.Ports;

/// <summary>
/// Клиент взаимодействия с GIIS через ProxyService (Send/Check).
/// </summary>
public interface IGiisProxyClient
{
    /// <summary>
    /// Отправляет запрос в GIIS. Возвращает messageId для последующего Check.
    /// </summary>
    Task<GiisSendResult> SendAsync(GiisSendRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Проверяет статус ранее отправленного запроса по messageId.
    /// </summary>
    Task<GiisCheckResult> CheckAsync(GiisCheckRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Health ProxyService.
/// </summary>
public interface IGiisHealthClient
{
    /// <summary>Вызывает Health на ProxyService.</summary>
    Task<GiisHealthResult> HealthAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// XML тела Send из PlannedParamsJson. Sender не знает схему камня.
/// </summary>
public interface IGiisPayloadBuilder
{
    /// <summary>Может ли построить XML для Send-метода.</summary>
    bool CanBuild(string sendMethodName);

    /// <summary>Внутренности RequestData (без SecretKey и Envelope).</summary>
    string BuildRequestXml(string sendMethodName, string plannedParamsJson);
}

/// <summary>
/// Запрос Send к GIIS.
/// </summary>
/// <param name="MethodName">Имя Send-метода, например SendBatch.</param>
/// <param name="RequestXml">Содержимое RequestData без Envelope и SecretKey.</param>
public sealed record GiisSendRequest(string MethodName, string RequestXml);

/// <summary>
/// Ответ Send.
/// </summary>
/// <param name="MessageId">messageId при успехе.</param>
/// <param name="ResponseXml">XML ответа Send.</param>
/// <param name="ErrorCode">Код ошибки, если Send не дал messageId.</param>
/// <param name="ErrorMessage">Текст ошибки.</param>
/// <param name="IsFatal">Фатальная ошибка (auth, ValidateXML) — не ретраить Send.</param>
public sealed record GiisSendResult(
    Guid? MessageId,
    string ResponseXml,
    string? ErrorCode,
    string? ErrorMessage,
    bool IsFatal);

/// <summary>
/// Запрос Check по ранее отправленному messageId.
/// </summary>
/// <param name="MethodName">Имя Check-метода, например CheckBatch.</param>
/// <param name="MessageId">Идентификатор сообщения из Send.</param>
public sealed record GiisCheckRequest(string MethodName, Guid MessageId);

/// <summary>
/// Разобранный результат Check-ответа GIIS.
/// </summary>
/// <param name="GiisStatus">Сырой статус: ACCEPTED, PROCESSING, PREPARED.</param>
/// <param name="IsPending">Ещё не терминальный ответ (в том числе Message not found).</param>
/// <param name="IsFatal">Фатальная ошибка транспорта/SOAP.</param>
/// <param name="ResponseXml">Полный XML ответа Check.</param>
/// <param name="Success">Успешные объекты пакетной операции.</param>
/// <param name="Failure">Объекты с ошибками. Разбираем все, не останавливаемся на первом.</param>
/// <param name="ErrorCode">Код общей ошибки ResponseData.error.</param>
/// <param name="ErrorMessage">Текст общей ошибки.</param>
/// <param name="WeightRaw">Масса из CheckGetBatch (единицы ГИИС), если партия одна.</param>
/// <param name="Batches">Партии из result CheckGetBatch или CheckGetBatchHierarchy.</param>
/// <param name="Page">Запрошенная страница, если она есть в ответе.</param>
/// <param name="Pages">Число страниц, элемент pages. Ноль — партий нет.</param>
/// <param name="Size">Число партий в ответе, элемент size.</param>
public sealed record GiisCheckResult(
    string? GiisStatus,
    bool IsPending,
    bool IsFatal,
    string ResponseXml,
    IReadOnlyList<GiisObjectResult> Success,
    IReadOnlyList<GiisObjectResult> Failure,
    string? ErrorCode,
    string? ErrorMessage,
    long? WeightRaw,
    IReadOnlyList<GiisBatchBrief>? Batches = null,
    int? Page = null,
    int? Pages = null,
    int? Size = null);

/// <summary>
/// Одна партия из прямого result. Поля result лежат в Fields, вложенные блоки не подняты наверх.
/// </summary>
/// <param name="Uin">Прямой UIN_INP партии.</param>
/// <param name="Name">Прямой name.</param>
/// <param name="Description">Прямой description, номер пакета, если его заполнили при регистрации.</param>
/// <param name="Weight">Прямой элемент weight: вес готового камня, единицы ГИИС. Не weightRaw ведомости.</param>
/// <param name="Fields">Все прямые элементы result. Вложенный элемент — объект, повтор имени — массив.</param>
public sealed record GiisBatchBrief(
    string Uin,
    string? Name,
    string? Description,
    long? Weight,
    IReadOnlyDictionary<string, object?>? Fields = null);

/// <summary>
/// Результат по одному объекту внутри пакетной операции GIIS.
/// </summary>
/// <param name="Index">Стабильный идентификатор объекта (GUID пакета в LotLoad).</param>
/// <param name="Inp">Новый UIN_INP при успехе.</param>
/// <param name="Message">Сообщение об ошибке или дополнительная информация.</param>
public sealed record GiisObjectResult(string Index, string? Inp, string? Message);

/// <summary>
/// Ответ Health.
/// </summary>
/// <param name="IsSuccess">Прокси ответил Result.</param>
/// <param name="Result">Текст Result.</param>
/// <param name="ErrorMessage">Ошибка, если неуспех.</param>
public sealed record GiisHealthResult(bool IsSuccess, string? Result, string? ErrorMessage);
