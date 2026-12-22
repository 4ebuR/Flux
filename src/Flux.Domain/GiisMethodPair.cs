namespace Flux.Domain;

/// <summary>
/// Пары Send… / Check… ProxyService. Отдельного GetBatch нет.
/// </summary>
public static class GiisMethodPair
{
    /// <summary>Имя Send-метода получения партии по UIN.</summary>
    public const string SendGetBatch = "SendGetBatch";

    /// <summary>Имя Check-метода пары SendGetBatch.</summary>
    public const string CheckGetBatch = "CheckGetBatch";

    /// <summary>Имя Send-метода иерархии партии.</summary>
    public const string SendGetBatchHierarchy = "SendGetBatchHierarchy";

    /// <summary>Имя Check-метода пары SendGetBatchHierarchy.</summary>
    public const string CheckGetBatchHierarchy = "CheckGetBatchHierarchy";

    /// <summary>Имя Send-метода записи партий.</summary>
    public const string SendBatch = "SendBatch";

    /// <summary>Имя Check-метода пары SendBatch.</summary>
    public const string CheckBatch = "CheckBatch";

    /// <summary>Имя Send-метода корректировки реквизитов без смены ИНП.</summary>
    public const string SendBatchEdit = "SendBatchEdit";

    /// <summary>Имя Check-метода пары SendBatchEdit.</summary>
    public const string CheckBatchEdit = "CheckBatchEdit";

    /// <summary>Имя Send-метода реклассификации партии ДК.</summary>
    public const string SendBatchReclassification = "SendBatchReclassification";

    /// <summary>Имя Check-метода пары SendBatchReclassification.</summary>
    public const string CheckBatchReclassification = "CheckBatchReclassification";

    /// <summary>SOAPAction: http://tempuri.org/exchange/{method}.</summary>
    public static string SoapAction(string methodName) =>
        $"http://tempuri.org/exchange/{methodName}";

    /// <summary>Check-метод для Send-метода.</summary>
    public static string CheckMethodFor(string sendMethodName) =>
        sendMethodName switch
        {
            SendGetBatch => CheckGetBatch,
            SendGetBatchHierarchy => CheckGetBatchHierarchy,
            SendBatch => CheckBatch,
            SendBatchEdit => CheckBatchEdit,
            SendBatchReclassification => CheckBatchReclassification,
            _ => throw new ArgumentOutOfRangeException(
                nameof(sendMethodName),
                sendMethodName,
                "Неизвестная пара Send/Check."),
        };

    /// <summary>Имя элемента SOAP-запроса, например SendGetBatchRequest.</summary>
    public static string RequestElementName(string methodName) => $"{methodName}Request";
}
