namespace Flux.Application.Ports;

/// <summary>
/// Клиент взаимодействия с GIIS через ProxyService (Send/Check).
/// </summary>
public interface IGiisProxyClient
{
    /// <summary>
    /// Отправляет запрос в GIIS. Возвращает messageId для последующего Check.
    /// </summary>
    /// <param name="request">Параметры Send-операции.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task<GiisSendResult> SendAsync(GiisSendRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Проверяет статус ранее отправленного запроса по messageId.
    /// </summary>
    /// <param name="request">Параметры Check-операции.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task<GiisCheckResult> CheckAsync(GiisCheckRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Запрос Send к GIIS.
/// </summary>
/// <param name="MethodName">Имя метода GIIS, например SendBatch.</param>
/// <param name="RequestXml">XML тела запроса (до подписи ProxyService).</param>
public sealed record GiisSendRequest(string MethodName, string RequestXml);

/// <summary>
/// Ответ Send: идентификатор сообщения GIIS.
/// </summary>
/// <param name="MessageId">messageId из ResponseData.</param>
/// <param name="ResponseXml">XML ответа Send.</param>
public sealed record GiisSendResult(Guid MessageId, string ResponseXml);

/// <summary>
/// Запрос Check по ранее отправленному messageId.
/// </summary>
/// <param name="MethodName">Имя Check-метода, например CheckBatch.</param>
/// <param name="MessageId">Идентификатор сообщения из Send.</param>
public sealed record GiisCheckRequest(string MethodName, Guid MessageId);

/// <summary>
/// Разобранный результат Check-ответа GIIS.
/// </summary>
/// <param name="GiisStatus">Сырой статус GIIS: ACCEPTED, PROCESSING, PREPARED и т.д.</param>
/// <param name="IsTerminal">Признак терминального ответа (обычно PREPARED).</param>
/// <param name="ResponseXml">Полный XML ответа Check.</param>
/// <param name="Success">Успешно обработанные объекты пакетной операции.</param>
/// <param name="Failure">Объекты с ошибками пакетной операции.</param>
/// <param name="ErrorCode">Код общей ошибки ResponseData.error, если есть.</param>
/// <param name="ErrorMessage">Текст общей ошибки ResponseData.error, если есть.</param>
public sealed record GiisCheckResult(
    string GiisStatus,
    bool IsTerminal,
    string ResponseXml,
    IReadOnlyList<GiisObjectResult> Success,
    IReadOnlyList<GiisObjectResult> Failure,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// Результат по одному объекту внутри пакетной операции GIIS.
/// </summary>
/// <param name="Index">Стабильный идентификатор объекта (GUID пакета в LotLoad).</param>
/// <param name="Inp">Новый UIN_INP при успехе.</param>
/// <param name="Message">Сообщение об ошибке или дополнительная информация.</param>
public sealed record GiisObjectResult(string Index, string? Inp, string? Message);
