using System.Xml.Linq;
using Flux.Application.Ports;

namespace Flux.Infrastructure.Giis;

/// <summary>
/// Разбор SOAP-ответа Send: messageId или ошибка.
/// </summary>
public static class GiisSendXmlParser
{
    /// <summary>Разбирает XML ответа Send.</summary>
    public static GiisSendResult Parse(string responseXml)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(responseXml);

        try
        {
            var doc = XDocument.Parse(responseXml);
            var responseData = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "ResponseData");
            if (responseData is null)
            {
                return new GiisSendResult(null, responseXml, "invalid_response", "ResponseData not found", IsFatal: true);
            }

            var error = responseData.Descendants().FirstOrDefault(e => e.Name.LocalName == "error");
            if (error is not null)
            {
                var msg = error.Elements().FirstOrDefault(e => e.Name.LocalName == "msg")?.Value?.Trim();
                var code = error.Elements().FirstOrDefault(e => e.Name.LocalName == "code")?.Value?.Trim();
                var text = !string.IsNullOrWhiteSpace(msg) && !string.IsNullOrWhiteSpace(code)
                    ? $"{code}: {msg}"
                    : msg ?? code ?? "SOAP error";
                return new GiisSendResult(null, responseXml, code, text, GiisCheckXmlParser.IsFatalSoap(text));
            }

            var messageIdText = responseData.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "messageId")?.Value;
            if (string.IsNullOrWhiteSpace(messageIdText) || !Guid.TryParse(messageIdText, out var messageId))
            {
                return new GiisSendResult(null, responseXml, "no_message_id", "messageId not returned", IsFatal: false);
            }

            return new GiisSendResult(messageId, responseXml, null, null, IsFatal: false);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException)
        {
            return new GiisSendResult(null, responseXml, "parse_error", ex.Message, IsFatal: true);
        }
    }
}
