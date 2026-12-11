using System.Net;
using System.Text;

namespace Flux.Infrastructure.Giis;

internal static class GiisXml
{
    internal const string ExchangeNs = "urn://xsd.dmdk.goznak.ru/exchange/3.0";
    internal const string BatchNs = "urn://xsd.dmdk.goznak.ru/batch/3.0";
    internal const string ContractorNs = "urn://xsd.dmdk.goznak.ru/contractor/3.0";
    internal const string SoapEnvNs = "http://schemas.xmlsoap.org/soap/envelope/";

    internal static string Escape(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);

    internal static string Envelope(string innerBodyXml) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <soap:Envelope xmlns:soap="{SoapEnvNs}">
          <soap:Body>
            {innerBodyXml}
          </soap:Body>
        </soap:Envelope>
        """;

    internal static string WithSecretKey(string requestElementXml, string secretKey) =>
        $"{requestElementXml}<SecretKey xmlns=\"{ExchangeNs}\">{Escape(secretKey)}</SecretKey>";

    internal static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength] + "...";

    internal static string NormalizeOneLine(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    internal static string FormatHttpError(HttpStatusCode statusCode, string? reasonPhrase, string body)
    {
        var prefix = $"HTTP {(int)statusCode} {reasonPhrase}: ";
        return prefix + Truncate(NormalizeOneLine(body), 2000);
    }
}
