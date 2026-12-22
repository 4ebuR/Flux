using System.Text;
using System.Text.Json;
using Flux.Application.Ports;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// XML SendBatchEdit: корректировка реквизитов партии GEMSTONE без смены ИНП. Пишет только переданные поля.
/// </summary>
public sealed class SendBatchEditPayloadBuilder : IGiisPayloadBuilder
{
    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) =>
        string.Equals(sendMethodName, GiisMethodPair.SendBatchEdit, StringComparison.Ordinal);

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        if (!CanBuild(sendMethodName))
        {
            throw new InvalidOperationException($"Адаптер SendBatchEdit не обслуживает {sendMethodName}.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(plannedParamsJson) ? "{}" : plannedParamsJson);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatchEdit должен содержать items[].");
        }

        if (items.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("PlannedParamsJson SendBatchEdit: items[] пуст.");
        }

        var sb = new StringBuilder();
        foreach (var item in items.EnumerateArray())
        {
            var index = GiisBatchXml.Text(item, "index");
            if (string.IsNullOrWhiteSpace(index))
            {
                throw new InvalidOperationException("SendBatchEdit item.index обязателен: Check сопоставляет success[] по index.");
            }

            var uin = GiisBatchXml.Text(item, "uin");
            if (string.IsNullOrWhiteSpace(uin))
            {
                throw new InvalidOperationException("SendBatchEdit item.uin обязателен: ИНП партии не меняется.");
            }

            GiisBatchXml.RejectUnsupported(item, "SendBatchEdit");
            GiisBatchXml.RequireGemstoneType(GiisBatchXml.Text(item, "type"), "SendBatchEdit", required: false);
            GiisBatchXml.RequireGemstoneSubType(GiisBatchXml.Text(item, "subType"), "SendBatchEdit", required: false);
            GiisBatchXml.RequireDiamondGemType(GiisBatchXml.Text(item, "gemType"), "SendBatchEdit", required: false);

            sb.Append("<batch>");
            GiisBatchXml.Field(sb, "index", index);
            GiisBatchXml.Field(sb, "UIN_INP", uin);
            GiisBatchXml.Field(sb, "name", GiisBatchXml.Text(item, "name"));
            GiisBatchXml.Field(sb, "description", GiisBatchXml.Text(item, "description"));
            GiisBatchXml.Field(sb, "type", GiisBatchXml.Text(item, "type"));
            GiisBatchXml.Field(sb, "subType", GiisBatchXml.Text(item, "subType"));
            GiisBatchXml.Field(sb, "OKPD2", GiisBatchXml.Text(item, "okpd2"));
            GiisBatchXml.Field(sb, "TNVED", GiisBatchXml.Text(item, "tnved"));
            GiisBatchXml.Weight(sb, item);
            var quantity = GiisBatchXml.Whole(item, "quantity");
            if (quantity is not null)
            {
                GiisBatchXml.Field(sb, "quantity", quantity.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            GiisBatchXml.Field(sb, "uom", GiisBatchXml.Text(item, "uom"));
            GiisBatchXml.Gemstone(sb, item);
            GiisBatchXml.Costs(sb, item);
            GiisBatchXml.Parents(sb, item);
            GiisBatchXml.Cert(sb, item, "certBatch");
            sb.Append("</batch>");
        }

        return sb.ToString();
    }
}
