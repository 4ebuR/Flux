using System.Globalization;
using System.Text;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// XML SendBatchReclassification: новая партия GEMSTONE, текущий ИНП уходит в parentList.
/// Тип, вид и вид камня берутся из JSON как есть: apidoc запрещает их менять.
/// </summary>
public sealed class SendBatchReclassificationPayloadBuilder : IGiisPayloadBuilder
{
    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) =>
        string.Equals(sendMethodName, GiisMethodPair.SendBatchReclassification, StringComparison.Ordinal);

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        if (!CanBuild(sendMethodName))
        {
            throw new InvalidOperationException($"Адаптер SendBatchReclassification не обслуживает {sendMethodName}.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(plannedParamsJson) ? "{}" : plannedParamsJson);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatchReclassification должен содержать items[].");
        }

        if (items.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatchReclassification: items[] пуст.");
        }

        var sb = new StringBuilder();
        foreach (var item in items.EnumerateArray())
        {
            Require(item, "index");
            Require(item, "name");
            Require(item, "type");
            Require(item, "subType");
            Require(item, "phase");
            Require(item, "process");
            Require(item, "gemType");
            GiisBatchXml.RejectUnsupported(item, "SendBatchReclassification");
            GiisBatchXml.RequireGemstoneType(GiisBatchXml.Text(item, "type"), "SendBatchReclassification", required: true);
            GiisBatchXml.RequireGemstoneSubType(GiisBatchXml.Text(item, "subType"), "SendBatchReclassification", required: true);
            GiisBatchXml.RequireDiamondGemType(GiisBatchXml.Text(item, "gemType"), "SendBatchReclassification", required: true);
            if (GiisBatchXml.Whole(item, "quantity") is null)
            {
                throw new InvalidOperationException("SendBatchReclassification item.quantity обязателен.");
            }

            if (GiisBatchXml.Whole(item, "weight") is null && !item.TryGetProperty("weightCt", out _))
            {
                throw new InvalidOperationException("SendBatchReclassification item.weight или item.weightCt обязателен.");
            }

            if (!GiisBatchXml.HasParent(item))
            {
                throw new InvalidOperationException(
                    "SendBatchReclassification item.parentUin обязателен: текущий ИНП становится родителем.");
            }

            sb.Append("<batch>");
            GiisBatchXml.Field(sb, "index", GiisBatchXml.Text(item, "index"));
            GiisBatchXml.Field(sb, "name", GiisBatchXml.Text(item, "name"));
            GiisBatchXml.Field(sb, "type", GiisBatchXml.Text(item, "type"));
            GiisBatchXml.Field(sb, "subType", GiisBatchXml.Text(item, "subType"));
            GiisBatchXml.Field(sb, "phase", GiisBatchXml.Text(item, "phase"));
            GiisBatchXml.Field(sb, "process", GiisBatchXml.Text(item, "process"));
            GiisBatchXml.Field(sb, "OKPD2", GiisBatchXml.Text(item, "okpd2"));
            GiisBatchXml.Field(sb, "TNVED", GiisBatchXml.Text(item, "tnved"));
            GiisBatchXml.Party(sb, "producer", item, "producer");
            GiisBatchXml.Party(sb, "owner", item, "owner");
            GiisBatchXml.Field(
                sb,
                "quantity",
                GiisBatchXml.Whole(item, "quantity")!.Value.ToString(CultureInfo.InvariantCulture));
            GiisBatchXml.Weight(sb, item);
            GiisBatchXml.Field(sb, "uom", GiisBatchXml.Text(item, "uom") ?? GiisMass.UnitCtm);
            GiisBatchXml.Gemstone(sb, item);
            GiisBatchXml.Costs(sb, item);
            GiisBatchXml.Parents(sb, item);
            GiisBatchXml.Cert(sb, item, "cert");
            sb.Append("</batch>");
        }

        return sb.ToString();
    }

    private static void Require(JsonElement item, string name)
    {
        if (string.IsNullOrWhiteSpace(GiisBatchXml.Text(item, name)))
        {
            throw new InvalidOperationException($"SendBatchReclassification item.{name} обязателен.");
        }
    }
}
