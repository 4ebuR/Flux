using System.Xml.Linq;
using Flux.Application.Giis;
using Flux.Application.Ports;

namespace Flux.Infrastructure.Giis;

/// <summary>
/// Разбор SOAP-ответа Check. Юнит-тесты на фикстурах, без сети.
/// </summary>
public static class GiisCheckXmlParser
{
    /// <summary>Разбирает XML CheckGetBatch или CheckBatch.</summary>
    public static GiisCheckResult Parse(string checkMethodName, string responseXml)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(responseXml);

        try
        {
            var doc = XDocument.Parse(responseXml);
            var responseData = FindLocal(doc, "ResponseData");
            if (responseData is null)
            {
                return Fatal(responseXml, "invalid_response", "ResponseData not found");
            }

            var status = FindLocal(responseData, "status")?.Value?.Trim();
            var error = FindLocal(responseData, "error");
            if (error is not null)
            {
                var (code, text) = ErrorParts(error);
                var message = FormatError(code, text);
                if (IsMessageNotFound(code, text, message))
                {
                    return new GiisCheckResult(
                        status,
                        IsPending: true,
                        IsFatal: false,
                        responseXml,
                        [],
                        [],
                        code,
                        message,
                        WeightRaw: null);
                }

                return new GiisCheckResult(
                    status,
                    IsPending: false,
                    IsFatal: IsFatalSoap(message),
                    responseXml,
                    [],
                    [],
                    code,
                    message,
                    WeightRaw: null);
            }

            if (IsPendingStatus(status))
            {
                return Pending(status, responseXml);
            }

            if (string.Equals(checkMethodName, "CheckGetBatch", StringComparison.OrdinalIgnoreCase)
                || string.Equals(checkMethodName, "CheckGetBatchHierarchy", StringComparison.OrdinalIgnoreCase))
            {
                return ParseBatchList(status, responseData, responseXml);
            }

            return ParseWriteBatch(status, responseData, responseXml);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException)
        {
            return Fatal(responseXml, "parse_error", ex.Message);
        }
    }

    private static GiisCheckResult ParseBatchList(string? status, XElement responseData, string responseXml)
    {
        var batches = new List<GiisBatchBrief>();
        foreach (var result in responseData.Elements().Where(e => e.Name.LocalName == "result"))
        {
            var uin = Direct(result, "UIN_INP");
            if (string.IsNullOrWhiteSpace(uin))
            {
                continue;
            }

            long? weight = null;
            var weightText = Direct(result, "weight");
            if (weightText is not null && long.TryParse(weightText, out var parsed))
            {
                weight = parsed;
            }

            batches.Add(new GiisBatchBrief(
                uin,
                Direct(result, "name"),
                Direct(result, "description"),
                weight,
                ReadFields(result)));
        }

        var page = ReadCount(Direct(responseData, "page"));
        var pages = ReadCount(Direct(responseData, "pages"));
        var size = ReadCount(Direct(responseData, "size"));
        if (batches.Count == 0 && pages == 0 && size is null or 0)
        {
            return EmptyParty(status, responseXml, page, size);
        }

        if (batches.Count == 0 && pages is null)
        {
            return ParseSingleBatch(status, responseData, responseXml);
        }

        long? singleWeight = batches.Count == 1 ? batches[0].Weight : null;
        return new GiisCheckResult(
            status,
            IsPending: false,
            IsFatal: false,
            responseXml,
            [],
            [],
            ErrorCode: null,
            ErrorMessage: null,
            singleWeight,
            batches,
            page,
            pages,
            size);
    }

    private static GiisCheckResult ParseSingleBatch(string? status, XElement responseData, string responseXml)
    {
        var result = responseData.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "result");
        if (result is null)
        {
            return IsPrepared(status) ? EmptyParty(status, responseXml, null, null) : Pending(status, responseXml);
        }

        long? weightRaw = null;
        var weightElement = result.Descendants().FirstOrDefault(e => e.Name.LocalName == "weight");
        if (weightElement is not null && long.TryParse(weightElement.Value, out var parsed))
        {
            weightRaw = parsed;
        }

        var uin = result.Descendants().FirstOrDefault(e => e.Name.LocalName == "UIN_INP")?.Value?.Trim();

        if (weightRaw is null && string.IsNullOrWhiteSpace(uin))
        {
            return IsPrepared(status) ? EmptyParty(status, responseXml, null, null) : Pending(status, responseXml);
        }

        IReadOnlyList<GiisBatchBrief>? batches = string.IsNullOrWhiteSpace(uin)
            ? null
            : [new GiisBatchBrief(uin, Direct(result, "name"), Direct(result, "description"), weightRaw, ReadFields(result))];
        return new GiisCheckResult(
            status,
            IsPending: false,
            IsFatal: false,
            responseXml,
            [],
            [],
            ErrorCode: null,
            ErrorMessage: null,
            weightRaw,
            batches);
    }

    /// <summary>Прямые дети result. Текст — строка или целое, вложенный тег — объект.</summary>
    private static Dictionary<string, object?>? ReadFields(XElement result)
    {
        var fields = ReadObject(result);
        return fields.Count == 0 ? null : fields;
    }

    private static Dictionary<string, object?> ReadObject(XElement parent)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var group in parent.Elements().GroupBy(e => e.Name.LocalName))
        {
            var values = group.Select(ReadValue).Where(v => v is not null).ToList();
            if (values.Count == 0)
            {
                continue;
            }

            fields[group.Key] = values.Count == 1 ? values[0] : values;
        }

        return fields;
    }

    private static object? ReadValue(XElement element)
    {
        if (element.Elements().Any())
        {
            var nested = ReadObject(element);
            return nested.Count == 0 ? null : nested;
        }

        var text = element.Value.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : text;
    }

    private static string? Direct(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim();

    private static int? ReadCount(string? text) =>
        int.TryParse(text, out var number) && number >= 0 ? number : null;

    private static bool IsPrepared(string? status) =>
        string.Equals(status, "PREPARED", StringComparison.OrdinalIgnoreCase);

    private static GiisCheckResult EmptyParty(string? status, string responseXml, int? page, int? size) =>
        new(
            status,
            IsPending: false,
            IsFatal: false,
            responseXml,
            [],
            [],
            ErrorCode: "empty_party",
            ErrorMessage: GiisRequestCheckMapper.PartyNotFoundMessage,
            WeightRaw: null,
            Batches: [],
            Page: page,
            Pages: 0,
            Size: size ?? 0);

    private static GiisCheckResult ParseWriteBatch(string? status, XElement responseData, string responseXml)
    {
        var success = new List<GiisObjectResult>();
        var failure = new List<GiisObjectResult>();

        foreach (var node in responseData.Elements().Where(e => e.Name.LocalName == "success"))
        {
            foreach (var result in OutcomeElements(node))
            {
                var index = IndexOf(result);
                if (string.IsNullOrWhiteSpace(index))
                {
                    continue;
                }

                var inp = result.Elements().FirstOrDefault(e => e.Name.LocalName == "UIN_INP")?.Value
                          ?? result.Descendants().FirstOrDefault(e => e.Name.LocalName == "UIN_INP")?.Value;
                success.Add(new GiisObjectResult(index, inp, Message: null));
            }
        }

        foreach (var node in responseData.Elements().Where(e => e.Name.LocalName == "failure"))
        {
            foreach (var result in OutcomeElements(node))
            {
                var index = IndexOf(result);
                if (string.IsNullOrWhiteSpace(index))
                {
                    continue;
                }

                var msg = result.Elements().FirstOrDefault(e => e.Name.LocalName == "msg")?.Value
                          ?? result.Descendants().FirstOrDefault(e => e.Name.LocalName == "msg")?.Value
                          ?? "failure";
                failure.Add(new GiisObjectResult(index, Inp: null, msg));
            }
        }

        if (success.Count == 0 && failure.Count == 0)
        {
            return Pending(status, responseXml);
        }

        return new GiisCheckResult(
            status,
            IsPending: false,
            IsFatal: false,
            responseXml,
            success,
            failure,
            ErrorCode: null,
            ErrorMessage: null,
            WeightRaw: null);
    }

    private static IEnumerable<XElement> OutcomeElements(XElement container)
    {
        var nested = container.Elements().Where(e => e.Name.LocalName == "result").ToList();
        return nested.Count > 0 ? nested : [container];
    }

    private static string? IndexOf(XElement result) =>
        result.Elements().FirstOrDefault(e => e.Name.LocalName == "index")?.Value
        ?? result.Attribute("index")?.Value;

    private static bool IsPendingStatus(string? status) =>
        string.Equals(status, "ACCEPTED", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "PROCESSING", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "TEST", StringComparison.OrdinalIgnoreCase);

    private static bool IsMessageNotFound(string? code, string? text, string message) =>
        ContainsNotFound(message) || ContainsNotFound(code) || ContainsNotFound(text);

    private static bool ContainsNotFound(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && (value.Contains("Message not found", StringComparison.OrdinalIgnoreCase)
            || value.Contains("MessageIdNotFound", StringComparison.OrdinalIgnoreCase));

    internal static bool IsFatalSoap(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var lower = message.ToLowerInvariant();
        return lower.Contains("secret", StringComparison.Ordinal)
               || lower.Contains("auth", StringComparison.Ordinal)
               || lower.Contains("unauthorized", StringComparison.Ordinal)
               || lower.Contains("forbidden", StringComparison.Ordinal)
               || lower.Contains("validatexml", StringComparison.Ordinal);
    }

    private static (string? Code, string? Text) ErrorParts(XElement error)
    {
        var msg = error.Elements().FirstOrDefault(e => e.Name.LocalName == "msg")?.Value?.Trim();
        var code = error.Elements().FirstOrDefault(e => e.Name.LocalName == "code")?.Value?.Trim();
        return (code, msg);
    }

    private static string FormatError(string? code, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(code))
        {
            return $"{code}: {text}";
        }

        return !string.IsNullOrWhiteSpace(text) ? text : code ?? "SOAP error";
    }

    private static XElement? FindLocal(XContainer container, string localName) =>
        container.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);

    private static GiisCheckResult Pending(string? status, string responseXml) =>
        new(status, IsPending: true, IsFatal: false, responseXml, [], [], null, null, null);

    private static GiisCheckResult Fatal(string responseXml, string code, string message) =>
        new(null, IsPending: false, IsFatal: true, responseXml, [], [], code, message, null);
}
