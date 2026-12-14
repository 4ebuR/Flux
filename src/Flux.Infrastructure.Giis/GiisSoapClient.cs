using System.Net;
using System.Text;
using Flux.Application.Ports;
using Flux.Domain;
using Microsoft.Extensions.Options;

namespace Flux.Infrastructure.Giis;

/// <summary>
/// SOAP HttpClient к ProxyService. SecretKey только в Envelope, в giis_request не пишется.
/// </summary>
public sealed class GiisSoapClient : IGiisProxyClient, IGiisHealthClient
{
    private readonly HttpClient _httpClient;
    private readonly GiisOptions _options;

    /// <summary>Создаёт клиент с HttpClient из DI.</summary>
    public GiisSoapClient(HttpClient httpClient, IOptions<GiisOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
        if (_options.HttpTimeoutSeconds > 0)
        {
            _httpClient.Timeout = TimeSpan.FromSeconds(_options.HttpTimeoutSeconds);
        }
    }

    /// <inheritdoc />
    public async Task<GiisHealthResult> HealthAsync(CancellationToken cancellationToken = default)
    {
        var requestId = "1";
        var inner = $"""
            <HealthRequest xmlns="{GiisXml.ExchangeNs}">
              <TestMessage>test</TestMessage>
              <RequestData id="{requestId}">
                <DataForTest>test</DataForTest>
              </RequestData>
            </HealthRequest>
            """;
        var envelope = GiisXml.Envelope(GiisXml.WithSecretKey(inner, _options.SecretKey));

        try
        {
            var xml = await PostAsync(envelope, GiisMethodPair.SoapAction("Health"), cancellationToken);
            return ParseHealth(xml);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new GiisHealthResult(false, null, "HTTP timeout");
        }
        catch (Exception ex)
        {
            return new GiisHealthResult(false, null, ex.Message);
        }
    }

    /// <inheritdoc />
    public async Task<GiisSendResult> SendAsync(GiisSendRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requestId = Guid.NewGuid().ToString("D");
        var element = GiisMethodPair.RequestElementName(request.MethodName);
        var inner = $"""
            <{element} xmlns="{GiisXml.ExchangeNs}">
              <RequestData id="{requestId}">
                {request.RequestXml}
              </RequestData>
            </{element}>
            """;
        var envelope = GiisXml.Envelope(GiisXml.WithSecretKey(inner, _options.SecretKey));

        try
        {
            var xml = await PostAsync(envelope, GiisMethodPair.SoapAction(request.MethodName), cancellationToken);
            return GiisSendXmlParser.Parse(xml);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new GiisSendResult(null, string.Empty, "http_timeout", "HTTP timeout", IsFatal: false);
        }
        catch (GiisHttpFaultException ex)
        {
            var body = ex.ResponseBody ?? string.Empty;
            var parsed = TryParseSend(body);
            if (parsed is not null)
            {
                return parsed;
            }

            var status = (int)(ex.StatusCode ?? 0);
            var fatal = status is 401 or 403 or 404
                        || GiisCheckXmlParser.IsFatalSoap(ex.Message);
            return new GiisSendResult(null, body, "http_error", ex.Message, fatal);
        }
        catch (Exception ex)
        {
            return new GiisSendResult(null, string.Empty, "transport_error", ex.Message, IsFatal: false);
        }
    }

    /// <inheritdoc />
    public async Task<GiisCheckResult> CheckAsync(GiisCheckRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requestId = Guid.NewGuid().ToString("D");
        var element = GiisMethodPair.RequestElementName(request.MethodName);
        var messageId = request.MessageId.ToString("D").ToLowerInvariant();
        var inner = $"""
            <{element} xmlns="{GiisXml.ExchangeNs}">
              <RequestData id="{requestId}">
                <messageId>{messageId}</messageId>
              </RequestData>
            </{element}>
            """;
        var envelope = GiisXml.Envelope(GiisXml.WithSecretKey(inner, _options.SecretKey));

        try
        {
            var xml = await PostAsync(envelope, GiisMethodPair.SoapAction(request.MethodName), cancellationToken);
            return GiisCheckXmlParser.Parse(request.MethodName, xml);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PendingCheck("HTTP timeout");
        }
        catch (GiisHttpFaultException ex)
        {
            var body = ex.ResponseBody ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    return GiisCheckXmlParser.Parse(request.MethodName, body);
                }
                catch (Exception)
                {
                    // ниже — транспортная ошибка
                }
            }

            var fatal = (int)(ex.StatusCode ?? 0) is 401 or 403;
            return new GiisCheckResult(
                null,
                IsPending: !fatal,
                fatal,
                body,
                [],
                [],
                "http_error",
                ex.Message,
                null);
        }
        catch (Exception ex)
        {
            return PendingCheck(ex.Message);
        }
    }

    private async Task<string> PostAsync(string envelope, string soapAction, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.ProxyServiceUrl))
        {
            throw new InvalidOperationException("Giis:ProxyServiceUrl не задан.");
        }

        using var content = new StringContent(envelope, Encoding.UTF8, "text/xml");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, _options.ProxyServiceUrl)
        {
            Content = content,
        };
        httpRequest.Headers.TryAddWithoutValidation("SOAPAction", $"\"{soapAction}\"");

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new GiisHttpFaultException(
                GiisXml.FormatHttpError(response.StatusCode, response.ReasonPhrase, body),
                response.StatusCode,
                body);
        }

        return body;
    }

    private static GiisSendResult? TryParseSend(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.Contains("ResponseData", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return GiisSendXmlParser.Parse(body);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static GiisHealthResult ParseHealth(string responseXml)
    {
        try
        {
            var doc = System.Xml.Linq.XDocument.Parse(responseXml);
            var error = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "error");
            if (error is not null)
            {
                var msg = error.Elements().FirstOrDefault(e => e.Name.LocalName == "msg")?.Value
                          ?? error.Value;
                return new GiisHealthResult(false, null, msg);
            }

            var value = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Result")?.Value;
            if (string.IsNullOrWhiteSpace(value))
            {
                return new GiisHealthResult(false, null, "Health: Result not returned");
            }

            return new GiisHealthResult(true, value, null);
        }
        catch (Exception ex)
        {
            return new GiisHealthResult(false, null, ex.Message);
        }
    }

    private static GiisCheckResult PendingCheck(string message) =>
        new(null, IsPending: true, IsFatal: false, string.Empty, [], [], "transport", message, null);
}

internal sealed class GiisHttpFaultException(string message, HttpStatusCode statusCode, string? responseBody)
    : HttpRequestException(message, inner: null, statusCode)
{
    public string? ResponseBody { get; } = responseBody;
}
