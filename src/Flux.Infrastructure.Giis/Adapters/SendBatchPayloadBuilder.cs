using System.Globalization;
using System.Text;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// XML SendBatch для TREATED_GEMSTONES, как LoadLot: GEMSTONE / GEMS_TREATMENT, parentList, index = GUID пакета.
/// </summary>
public sealed class SendBatchPayloadBuilder : IGiisPayloadBuilder
{
    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) =>
        string.Equals(sendMethodName, GiisMethodPair.SendBatch, StringComparison.Ordinal);

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        if (!CanBuild(sendMethodName))
        {
            throw new InvalidOperationException($"Адаптер SendBatch не обслуживает {sendMethodName}.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(plannedParamsJson) ? "{}" : plannedParamsJson);
        var root = doc.RootElement;
        var parentInp = root.TryGetProperty("parentInp", out var parentEl) ? parentEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(parentInp))
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatch должен содержать parentInp.");
        }

        if (!root.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatch должен содержать items[].");
        }

        var sb = new StringBuilder();
        foreach (var item in itemsEl.EnumerateArray())
        {
            AppendBatch(sb, parentInp, item);
        }

        return sb.ToString();
    }

    private static void AppendBatch(StringBuilder sb, string parentInp, JsonElement item)
    {
        var index = RequiredString(item, "index");
        var type = OptionalString(item, "type") ?? "GEMSTONE";
        var subType = OptionalString(item, "subType") ?? "TREATED_GEMSTONES";
        var phase = OptionalString(item, "phase") ?? "GEMS_TREATMENT";
        var name = OptionalString(item, "name") ?? index;
        var description = OptionalString(item, "description") ?? index;
        var okpd2 = OptionalString(item, "okpd2") ?? OptionalString(item, "OKPD2");
        var tnved = OptionalString(item, "tnved") ?? OptionalString(item, "TNVED");
        var classCode = OptionalString(item, "classCode") ?? description;
        var gemType = OptionalString(item, "gemType") ?? "DIAMOND";
        var quantity = OptionalInt(item, "quantity") ?? 1;
        var weightCt = RequiredDecimal(item, "weightCt");
        var usedWeightCt = item.TryGetProperty("usedWeightCt", out _)
            ? RequiredDecimal(item, "usedWeightCt")
            : weightCt;
        var weightRaw = GiisMass.ToRaw(weightCt);
        var usedRaw = GiisMass.ToRaw(usedWeightCt);

        sb.Append("<batch>");
        Field(sb, "index", index);
        Field(sb, "remains", "false");
        Field(sb, "name", name);
        Field(sb, "description", description);
        Field(sb, "type", type);
        Field(sb, "subType", subType);
        Field(sb, "phase", phase);
        Field(sb, "process", "STORED");
        Field(sb, "status", "STORING");
        if (!string.IsNullOrWhiteSpace(okpd2))
        {
            Field(sb, "OKPD2", okpd2);
        }

        if (!string.IsNullOrWhiteSpace(tnved))
        {
            Field(sb, "TNVED", tnved);
        }

        Field(sb, "quantity", quantity.ToString(CultureInfo.InvariantCulture));
        Field(sb, "weight", weightRaw.ToString(CultureInfo.InvariantCulture));
        Field(sb, "uom", GiisMass.UnitCtm);

        sb.Append("<Item xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        sb.Append("<type>").Append(GiisXml.Escape(gemType)).Append("</type>");
        sb.Append("<classCode>").Append(GiisXml.Escape(classCode)).Append("</classCode>");
        sb.Append("<weightRaw>").Append(usedRaw.ToString(CultureInfo.InvariantCulture)).Append("</weightRaw>");
        sb.Append("</Item>");

        sb.Append("<parentList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        sb.Append("<UIN_INP>").Append(GiisXml.Escape(parentInp)).Append("</UIN_INP>");
        sb.Append("<uom>").Append(GiisMass.UnitCtm).Append("</uom>");
        sb.Append("<weight>").Append(weightRaw.ToString(CultureInfo.InvariantCulture)).Append("</weight>");
        sb.Append("<weightRaw>").Append(usedRaw.ToString(CultureInfo.InvariantCulture)).Append("</weightRaw>");
        sb.Append("</parentList>");
        sb.Append("</batch>");
    }

    private static void Field(StringBuilder sb, string name, string value) =>
        sb.Append('<').Append(name).Append(" xmlns=\"").Append(GiisXml.BatchNs).Append("\">")
            .Append(GiisXml.Escape(value)).Append("</").Append(name).Append('>');

    private static string RequiredString(JsonElement item, string name)
    {
        var value = OptionalString(item, name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"SendBatch item.{name} обязателен.");
        }

        return value;
    }

    private static string? OptionalString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var el) ? el.GetString() : null;

    private static int? OptionalInt(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var el))
        {
            return null;
        }

        return el.TryGetInt32(out var n) ? n : null;
    }

    private static decimal RequiredDecimal(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var el))
        {
            throw new InvalidOperationException($"SendBatch item.{name} обязателен.");
        }

        return el.GetDecimal();
    }
}
