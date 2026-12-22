using System.Globalization;
using System.Text;
using System.Text.Json;
using Flux.Domain;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>Общие теги batch/3.0 для корректировки и реклассификации партий GEMSTONE.</summary>
internal static class GiisBatchXml
{
    private static readonly HashSet<string> DiamondGemTypes = new(StringComparer.Ordinal)
    {
        "DIAMOND",
        "DIAMOND_GOST70856_2023",
        "DIAMOND_REFINED",
        "DIAMOND_RAW",
        "DIAMOND_RAW_ARKHANGELSK",
        "DIAMOND_POWDERS",
        "DIAMOND_PARTIALLY_PROCESSED",
    };

    private static readonly HashSet<string> GemstoneSubTypes = new(StringComparer.Ordinal)
    {
        "TREATED_GEMSTONES",
        "SUPPLY_ONLY_GEMSTONES",
    };

    private static readonly string[] UnsupportedFields =
    [
        "metal",
        "metals",
        "stones",
        "category",
        "brand",
        "article",
    ];

    public static void Field(StringBuilder sb, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        sb.Append('<').Append(name).Append(" xmlns=\"").Append(GiisXml.BatchNs).Append("\">")
            .Append(GiisXml.Escape(value)).Append("</").Append(name).Append('>');
    }

    public static void Bare(StringBuilder sb, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        sb.Append('<').Append(name).Append('>').Append(GiisXml.Escape(value)).Append("</").Append(name).Append('>');
    }

    public static string? Text(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var el))
        {
            return null;
        }

        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number => el.GetRawText(),
            _ => null,
        };
    }

    public static long? Whole(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var el))
        {
            return null;
        }

        if (el.TryGetInt64(out var number))
        {
            return number;
        }

        return el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var decimalNumber)
            ? (long)decimalNumber
            : null;
    }

    public static void Weight(StringBuilder sb, JsonElement item)
    {
        var raw = Whole(item, "weight");
        if (raw is null && item.TryGetProperty("weightCt", out var carats) && carats.TryGetDecimal(out var value))
        {
            raw = GiisMass.ToRaw(value);
        }

        if (raw is not null)
        {
            Field(sb, "weight", raw.Value.ToString(CultureInfo.InvariantCulture));
        }
    }

    public static void Costs(StringBuilder sb, JsonElement item)
    {
        if (!item.TryGetProperty("costs", out var costs) || costs.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var cost in costs.EnumerateArray())
        {
            sb.Append("<costList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
            Bare(sb, "type", Text(cost, "type"));
            Bare(sb, "currency", Text(cost, "currency"));
            var amount = Whole(cost, "amount");
            if (amount is not null)
            {
                Bare(sb, "amount", amount.Value.ToString(CultureInfo.InvariantCulture));
            }

            Bare(sb, "rateVAT", Text(cost, "rateVat"));
            var vat = Whole(cost, "amountVat");
            if (vat is not null)
            {
                Bare(sb, "amountVAT", vat.Value.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append("</costList>");
        }
    }

    public static void Party(StringBuilder sb, string tag, JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out var party))
        {
            return;
        }

        var idTop = Text(party, "idTop");
        var ogrn = Text(party, "ogrn");
        var inn = Text(party, "inn");
        var kpp = Text(party, "kpp");
        if (string.IsNullOrWhiteSpace(idTop)
            && string.IsNullOrWhiteSpace(ogrn)
            && string.IsNullOrWhiteSpace(inn)
            && string.IsNullOrWhiteSpace(kpp))
        {
            return;
        }

        sb.Append('<').Append(tag).Append(" xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        sb.Append("<legal xmlns=\"").Append(GiisXml.ContractorNs).Append("\">");
        Bare(sb, "IDTOP", idTop);
        Bare(sb, "OGRN", ogrn);
        Bare(sb, "INN", inn);
        Bare(sb, "KPP", kpp);
        sb.Append("</legal></").Append(tag).Append('>');
    }

    public static void RejectUnsupported(JsonElement item, string method)
    {
        foreach (var name in UnsupportedFields)
        {
            if (item.TryGetProperty(name, out _))
            {
                throw new InvalidOperationException(
                    $"{method} item.{name} не используется: Flux работает только с партиями GEMSTONE.");
            }
        }

        if (item.TryGetProperty("parents", out var parents) && parents.ValueKind == JsonValueKind.Array)
        {
            foreach (var parent in parents.EnumerateArray())
            {
                if (parent.TryGetProperty("metals", out _))
                {
                    throw new InvalidOperationException(
                        $"{method} parents.metals не используется: Flux работает только с партиями GEMSTONE.");
                }
            }
        }
    }

    public static void RequireGemstoneType(string? type, string method, bool required)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            if (required)
            {
                throw new InvalidOperationException($"{method} item.type обязателен и равен GEMSTONE.");
            }

            return;
        }

        if (!string.Equals(type, "GEMSTONE", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{method} item.type должен быть GEMSTONE.");
        }
    }

    public static void RequireGemstoneSubType(string? subType, string method, bool required)
    {
        if (string.IsNullOrWhiteSpace(subType))
        {
            if (required)
            {
                throw new InvalidOperationException(
                    $"{method} item.subType обязателен: TREATED_GEMSTONES или SUPPLY_ONLY_GEMSTONES.");
            }

            return;
        }

        if (!GemstoneSubTypes.Contains(subType))
        {
            throw new InvalidOperationException(
                $"{method} item.subType должен быть TREATED_GEMSTONES или SUPPLY_ONLY_GEMSTONES.");
        }
    }

    public static void RequireDiamondGemType(string? gemType, string method, bool required)
    {
        if (string.IsNullOrWhiteSpace(gemType))
        {
            if (required)
            {
                throw new InvalidOperationException($"{method} item.gemType обязателен и начинается на DIAMOND.");
            }

            return;
        }

        if (!DiamondGemTypes.Contains(gemType))
        {
            throw new InvalidOperationException($"{method} item.gemType должен быть видом камня DIAMOND… из apidoc.");
        }
    }

    public static void Gemstone(StringBuilder sb, JsonElement item)
    {
        var gemType = Text(item, "gemType");
        var classCode = Text(item, "classCode");
        if (string.IsNullOrWhiteSpace(gemType) && string.IsNullOrWhiteSpace(classCode))
        {
            return;
        }

        sb.Append("<batchGemstone xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "type", gemType);
        Bare(sb, "classCode", classCode);
        sb.Append("</batchGemstone>");
    }

    public static void Parents(StringBuilder sb, JsonElement item)
    {
        if (item.TryGetProperty("parents", out var parents)
            && parents.ValueKind == JsonValueKind.Array
            && parents.GetArrayLength() > 0)
        {
            foreach (var parent in parents.EnumerateArray())
            {
                AppendParent(sb, parent);
            }

            return;
        }

        var uin = Text(item, "parentUin");
        if (!string.IsNullOrWhiteSpace(uin))
        {
            sb.Append("<parentList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
            Bare(sb, "UIN_INP", uin);
            sb.Append("</parentList>");
        }
    }

    public static bool HasParent(JsonElement item) =>
        !string.IsNullOrWhiteSpace(Text(item, "parentUin"))
        || (item.TryGetProperty("parents", out var parents)
            && parents.ValueKind == JsonValueKind.Array
            && parents.GetArrayLength() > 0);

    public static void Cert(StringBuilder sb, JsonElement item, string tag)
    {
        if (!item.TryGetProperty("cert", out var cert))
        {
            return;
        }

        sb.Append('<').Append(tag).Append(" xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "type", Text(cert, "type"));
        Bare(sb, "number", Text(cert, "number"));
        Bare(sb, "date", Text(cert, "date"));
        var contractorId = Text(cert, "contractorId");
        if (!string.IsNullOrWhiteSpace(contractorId))
        {
            sb.Append("<contractor xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
            sb.Append("<outer xmlns=\"").Append(GiisXml.ContractorNs).Append("\">");
            Bare(sb, "IDNumber", contractorId);
            sb.Append("</outer></contractor>");
        }

        var position = Text(cert, "position");
        var family = Text(cert, "familyName");
        var first = Text(cert, "firstName");
        var second = Text(cert, "secondName");
        if (!string.IsNullOrWhiteSpace(position)
            || !string.IsNullOrWhiteSpace(family)
            || !string.IsNullOrWhiteSpace(first)
            || !string.IsNullOrWhiteSpace(second))
        {
            sb.Append("<detail xmlns=\"").Append(GiisXml.BatchNs).Append("\"><gem>");
            Bare(sb, "position", position);
            sb.Append("<person xmlns=\"").Append(GiisXml.ContractorNs).Append("\">");
            Bare(sb, "familyName", family);
            Bare(sb, "firstName", first);
            Bare(sb, "secondName", second);
            sb.Append("</person></gem></detail>");
        }

        sb.Append("</").Append(tag).Append('>');
    }

    private static void AppendParent(StringBuilder sb, JsonElement parent)
    {
        sb.Append("<parentList xmlns=\"").Append(GiisXml.BatchNs).Append("\">");
        Bare(sb, "UIN_INP", Text(parent, "uin"));
        sb.Append("</parentList>");
    }
}
