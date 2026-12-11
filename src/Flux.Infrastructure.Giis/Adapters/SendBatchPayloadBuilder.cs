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
        var classCode = OptionalString(item, "classCode");
        var gemType = OptionalString(item, "gemType") ?? "DIAMOND";
        var process = OptionalString(item, "process") ?? "STORED";
        var remains = OptionalString(item, "remains") ?? "false";
        var uom = OptionalString(item, "uom") ?? GiisMass.UnitCtm;
        var quantity = OptionalInt(item, "quantity") ?? 1;
        var weightCt = RequiredDecimal(item, "weightCt");
        var usedWeightCt = item.TryGetProperty("usedWeightCt", out _)
            ? RequiredDecimal(item, "usedWeightCt")
            : weightCt;
        var weight = GiisMass.ToRaw(weightCt);
        var used = GiisMass.ToRaw(usedWeightCt);

        sb.Append("<batch>");
        Field(sb, "index", index);
        Field(sb, "remains", remains);
        Field(sb, "name", name.Trim());
        Field(sb, "description", description.Trim());
        Field(sb, "type", type);
        Field(sb, "subType", subType);
        Field(sb, "phase", phase);
        Field(sb, "process", process);
        WriteIf(sb, "OKPD2", okpd2);
        WriteIf(sb, "TNVED", tnved);
        AppendOwner(sb, item);
        Field(sb, "quantity", quantity.ToString(CultureInfo.InvariantCulture));
        Field(sb, "weight", weight.ToString(CultureInfo.InvariantCulture));
        Field(sb, "uom", uom);
        AppendGemstone(sb, gemType, classCode, used);
        AppendCost(sb, item);
        AppendParent(sb, parentInp, uom, weight, used);
        sb.Append("</batch>");
    }

    private static void AppendOwner(StringBuilder sb, JsonElement item)
    {
        if (!item.TryGetProperty("owner", out var owner))
        {
            return;
        }

        var idTop = OptionalString(owner, "idTop");
        var ogrn = OptionalString(owner, "ogrn");
        var inn = OptionalString(owner, "inn");
        var kpp = OptionalString(owner, "kpp");
        if (string.IsNullOrWhiteSpace(idTop))
        {
            return;
        }

        sb.Append("<owner xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        sb.Append("<legal xmlns=\"").Append(GiisXml.ContractorNs).Append("\">");
        Bare(sb, "IDTOP", idTop);
        Bare(sb, "OGRN", ogrn);
        Bare(sb, "INN", inn);
        Bare(sb, "KPP", kpp);
        sb.Append("</legal></owner>");
    }

    private static void AppendGemstone(StringBuilder sb, string gemType, string? classCode, long usedRaw)
    {
        sb.Append("<batchGemstone xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "type", gemType);
        if (!string.IsNullOrWhiteSpace(classCode))
        {
            Bare(sb, "classCode", classCode.Trim());
        }

        Bare(sb, "weightRaw", usedRaw.ToString(CultureInfo.InvariantCulture));
        sb.Append("</batchGemstone>");
    }

    private static void AppendCost(StringBuilder sb, JsonElement item)
    {
        if (!item.TryGetProperty("cost", out var costEl) || !costEl.TryGetDecimal(out var cost))
        {
            return;
        }

        var type = OptionalString(item, "costType") ?? "P_REPORTEDVALUE";
        var currency = OptionalString(item, "currency") ?? "USD";
        var rateVat = OptionalString(item, "rateVat") ?? "NDS_NULL";
        sb.Append("<costList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "type", type);
        Bare(sb, "currency", currency);
        Bare(sb, "amount", GiisMoney.ToMinor(cost).ToString(CultureInfo.InvariantCulture));
        Bare(sb, "rateVAT", rateVat);
        sb.Append("</costList>");
    }

    private static void AppendParent(StringBuilder sb, string parentInp, string uom, long weight, long usedRaw)
    {
        sb.Append("<parentList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "UIN_INP", parentInp);
        Bare(sb, "weight", weight.ToString(CultureInfo.InvariantCulture));
        Bare(sb, "uom", uom);
        Bare(sb, "weightRaw", usedRaw.ToString(CultureInfo.InvariantCulture));
        sb.Append("</parentList>");
    }

    private static void WriteIf(StringBuilder sb, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Field(sb, name, value);
        }
    }

    private static void Bare(StringBuilder sb, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        sb.Append('<').Append(name).Append('>').Append(GiisXml.Escape(value)).Append("</").Append(name).Append('>');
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
