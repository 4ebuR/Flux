using System.Globalization;
using System.Text;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// PlannedParamsJson SendGetBatchHierarchy: UIN_INP партии и relation child или parent.
/// page и size необязательны.
/// </summary>
public sealed class SendGetBatchHierarchyPayloadBuilder : IGiisPayloadBuilder
{
    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) =>
        string.Equals(sendMethodName, GiisMethodPair.SendGetBatchHierarchy, StringComparison.Ordinal);

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        if (!CanBuild(sendMethodName))
        {
            throw new InvalidOperationException($"Адаптер SendGetBatchHierarchy не обслуживает {sendMethodName}.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(plannedParamsJson) ? "{}" : plannedParamsJson);
        var root = doc.RootElement;
        var uin = ReadString(root, "uin");
        var relation = ReadString(root, "relation");
        if (relation is not ("child" or "parent"))
        {
            throw new InvalidOperationException("SendGetBatchHierarchy: relation должен быть child или parent.");
        }

        var page = ReadOptionalInt(root, "page");
        var size = ReadOptionalInt(root, "size");
        var sb = new StringBuilder();
        sb.Append("<UIN_INP>").Append(GiisXml.Escape(uin)).Append("</UIN_INP>");
        sb.Append("<type><").Append(relation).Append(">1</").Append(relation).Append("></type>");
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

    private static string ReadString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el))
        {
            throw new InvalidOperationException($"SendGetBatchHierarchy: нет поля {name}.");
        }

        var value = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"SendGetBatchHierarchy: поле {name} пустое.");
        }

        return value.Trim();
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

        throw new InvalidOperationException($"SendGetBatchHierarchy: {name} должен быть целым числом.");
    }
}
