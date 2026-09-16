using System.Text.Json;
using System.Text.Json.Serialization;

namespace Flux.Application.LotLoad;

/// <summary>
/// Снимок LotLoad в TargetParamsJson. Имена таблиц CADAS не входят.
/// </summary>
public sealed class LotLoadSnapshot
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    /// <summary>TaskGuid поставщика.</summary>
    public string TaskGuid { get; set; } = string.Empty;

    /// <summary>LotGuid поставщика.</summary>
    public string LotGuid { get; set; } = string.Empty;

    /// <summary>Номер ведомости алмазов.</summary>
    public string? BoxNumber { get; set; }

    /// <summary>Дата ведомости (yyyy-MM-dd).</summary>
    public string? BoxDate { get; set; }

    /// <summary>ИНП родителя, если ведомость уже в ГИИС.</summary>
    public string? ParentInp { get; set; }

    /// <summary>Письмо «нет родителя» уже уходило с этой цели.</summary>
    public bool ParentMissingNotified { get; set; }

    /// <summary>Outbound уже писал overlay и финальный статус поставщику.</summary>
    public bool WriteBackDone { get; set; }

    /// <summary>Пакеты (камни лота).</summary>
    public List<LotLoadPacketSnapshot> Packets { get; set; } = [];

    /// <summary>Есть родительский ИНП.</summary>
    public bool HasParent => !string.IsNullOrWhiteSpace(ParentInp);

    /// <summary>Ключ «один раз на бокс».</summary>
    public string ParentMissingDedupeKey =>
        $"LotLoad|parent-missing|{BoxNumber}|{BoxDate}";

    /// <summary>Сериализация в TargetParamsJson.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Разбор снимка. Пустой JSON — пустой снимок.</summary>
    public static LotLoadSnapshot Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            return new LotLoadSnapshot();
        }

        return JsonSerializer.Deserialize<LotLoadSnapshot>(json, JsonOptions)
               ?? new LotLoadSnapshot();
    }
}

/// <summary>
/// Один пакет в снимке лота.
/// </summary>
public sealed class LotLoadPacketSnapshot
{
    /// <summary>Стабильный id пакета (= index SendBatch).</summary>
    public Guid PacketGuid { get; set; }

    /// <summary>Имя камня.</summary>
    public string? Name { get; set; }

    /// <summary>Номер пакета у поставщика.</summary>
    public string? Number { get; set; }

    /// <summary>Масса камня, карат.</summary>
    public decimal WeightCt { get; set; }

    /// <summary>Used-weight в снимке, не в мастере камня.</summary>
    public decimal UsedWeightCt { get; set; }

    /// <summary>Количество.</summary>
    public int Quantity { get; set; } = 1;

    /// <summary>ИНП, если уже есть (write-back).</summary>
    public string? Inp { get; set; }

    /// <summary>Подтип XML ГИИС.</summary>
    public string SubType { get; set; } = "TREATED_GEMSTONES";
}
