using System.Globalization;
using System.Text;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// PlannedParamsJson SendGetBatch: ровно один ключ поиска.
/// uin → UIN_INP, setId → setID, protocolCertGemId → protocolCertGemID, specificationId → specificationID.
/// page и size необязательны для любого ключа.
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
        var root = doc.RootElement;
        var key = ReadKey(root);
        var page = ReadOptionalInt(root, "page");
        var size = ReadOptionalInt(root, "size");

        var sb = new StringBuilder();
        sb.Append('<').Append(key.ElementName).Append('>').Append(GiisXml.Escape(key.Value)).Append("</").Append(key.ElementName).Append('>');
        if (page is { } pageNo)
        {
            sb.Append("<page>").Append(pageNo.ToString(CultureInfo.InvariantCulture)).Append("</page>");
        }

        if (size is { } pageSize)
        {
            sb.Append("<size>").Append(pageSize.ToString(CultureInfo.InvariantCulture)).Append("</size>");
        }

        return sb.ToString();
    }

    private static SearchKey ReadKey(JsonElement root)
    {
        var found = new List<SearchKey>();
        TryAdd(found, root, "uin", "UIN_INP");
        TryAdd(found, root, "setId", "setID");
        TryAdd(found, root, "setID", "setID");
        TryAdd(found, root, "protocolCertGemId", "protocolCertGemID");
        TryAdd(found, root, "protocolCertGemID", "protocolCertGemID");
        TryAdd(found, root, "specificationId", "specificationID");
        TryAdd(found, root, "specificationID", "specificationID");

        var distinct = found
            .GroupBy(x => x.ElementName, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        if (distinct.Count != 1)
        {
            throw new InvalidOperationException(
                "SendGetBatch: нужен ровно один ключ — uin, setId, protocolCertGemId или specificationId.");
        }

        return distinct[0];
    }

    private static void TryAdd(List<SearchKey> found, JsonElement root, string jsonName, string elementName)
    {
        if (!root.TryGetProperty(jsonName, out var el))
        {
            return;
        }

        var value = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        found.Add(new SearchKey(elementName, value.Trim()));
    }

    private static int? ReadOptionalInt(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (el.TryGetInt32(out var number))
        {
            return number;
        }

        throw new InvalidOperationException($"SendGetBatch: {name} должен быть целым числом.");
    }

    private sealed record SearchKey(string ElementName, string Value);
}
