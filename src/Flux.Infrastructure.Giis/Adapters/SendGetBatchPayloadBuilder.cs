using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// PlannedParamsJson SendGetBatch: { "uin": "..." }. Без virtual=false.
/// </summary>
public sealed class SendGetBatchPayloadBuilder : IGiisPayloadBuilder
{
    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) =>
        string.Equals(sendMethodName, GiisMethodPair.SendGetBatch, StringComparison.Ordinal);

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        if (!CanBuild(sendMethodName))
        {
            throw new InvalidOperationException($"Адаптер SendGetBatch не обслуживает {sendMethodName}.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(plannedParamsJson) ? "{}" : plannedParamsJson);
        if (!doc.RootElement.TryGetProperty("uin", out var uinEl))
        {
            throw new InvalidOperationException("PlannedParamsJson SendGetBatch должен содержать uin.");
        }

        var uin = uinEl.GetString();
        if (string.IsNullOrWhiteSpace(uin))
        {
            throw new InvalidOperationException("uin SendGetBatch пуст.");
        }

        return $"<UIN_INP>{GiisXml.Escape(uin)}</UIN_INP>";
    }
}
