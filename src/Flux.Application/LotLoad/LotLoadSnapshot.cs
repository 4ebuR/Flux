using System.Text.Json;
using Flux.Application;

namespace Flux.Application.LotLoad;

/// <summary>
/// Снимок LotLoad в TargetParamsJson. Имена таблиц CADAS не входят.
/// </summary>
public sealed class LotLoadSnapshot
{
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

    /// <summary>Владелец лота у поставщика. Нужен строке учёта, не ГИИС.</summary>
    public int? OwnershipId { get; set; }

    /// <summary>Номер подлота у поставщика.</summary>
    public string? SubLotNumber { get; set; }

    /// <summary>Масса в производство, карат.</summary>
    public decimal? WeightForProduction { get; set; }

    /// <summary>Исходная ведомость, GUID строкой.</summary>
    public string? OriginPackageGuid { get; set; }

    /// <summary>Письмо «нет родителя» уже уходило с этой цели.</summary>
    public bool ParentMissingNotified { get; set; }

    /// <summary>Outbound уже писал overlay и финальный статус поставщику.</summary>
    public bool WriteBackDone { get; set; }

    /// <summary>Overlay строки лота уже записан.</summary>
    public bool OverlayLotDone { get; set; }

    /// <summary>Overlay пакетов уже записан.</summary>
    public bool OverlayPacketsDone { get; set; }

    /// <summary>Used-weight уже масштабировали по CheckGetBatch.</summary>
    public bool ObservedWeightApplied { get; set; }

    /// <summary>Дети ведомости уже прочитаны перед повтором SendBatch.</summary>
    public bool ChildLookupDone { get; set; }

    /// <summary>Повторный SendBatch после проверки номера уже поставлен.</summary>
    public bool ChildRetryDispatched { get; set; }

    /// <summary>Последняя ошибка цели. Бизнес-ошибка уходит в Outbound; сбой тика пока только на экране.</summary>
    public string? LastError { get; set; }

    /// <summary>Этап, на котором упал тик. Статус цели при этом остаётся Executing.</summary>
    public string? FailedStage { get; set; }

    /// <summary>Сколько камней лота прочитано при захвате, включая статус 100.</summary>
    public int DiamondFoundCount { get; set; }

    /// <summary>Сколько камней пропущено из-за DiamondState 100.</summary>
    public int DiamondSkippedStateCount { get; set; }

    /// <summary>Не писать отказ в CADAS. Сейчас так держим «пакеты не найдены».</summary>
    public bool HoldWriteBack { get; set; }

    /// <summary>Пакеты (камни лота).</summary>
    public List<LotLoadPacketSnapshot> Packets { get; set; } = [];

    /// <summary>Есть родительский ИНП.</summary>
    public bool HasParent => !string.IsNullOrWhiteSpace(ParentInp);

    /// <summary>Ключ «один раз на бокс».</summary>
    public string ParentMissingDedupeKey =>
        $"LotLoad|parent-missing|{BoxNumber}|{BoxDate}";

    /// <summary>Сериализация в TargetParamsJson.</summary>
    public string ToJson()
    {
        TrimText();
        return JsonSerializer.Serialize(this, FluxJson.CamelCase);
    }

    private void TrimText()
    {
        foreach (var packet in Packets)
        {
            packet.Name = string.IsNullOrWhiteSpace(packet.Name) ? null : packet.Name.Trim();
            packet.Number = string.IsNullOrWhiteSpace(packet.Number) ? null : packet.Number.Trim();
            packet.ClassCode = string.IsNullOrWhiteSpace(packet.ClassCode) ? null : packet.ClassCode.Trim();
        }
    }

    /// <summary>Разбор снимка. Пустой JSON — пустой снимок.</summary>
    public static LotLoadSnapshot Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            return new LotLoadSnapshot();
        }

        return JsonSerializer.Deserialize<LotLoadSnapshot>(json, FluxJson.CamelCase)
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

    /// <summary>Текст failure Check, если пакет не ушёл.</summary>
    public string? LastError { get; set; }

    /// <summary>Номер нашёлся у нескольких детей. Повторный SendBatch для пакета не ставим.</summary>
    public bool RegistrationBlocked { get; set; }

    /// <summary>Подтип XML ГИИС.</summary>
    public string SubType { get; set; } = "TREATED_GEMSTONES";

    /// <summary>Полный classCode. При чтении GohranPositionCode к нему уже добавлено 91.</summary>
    public string? ClassCode { get; set; }

    /// <summary>Стоимость из представления камней, в валюте, до × 10000.</summary>
    public decimal? Cost { get; set; }

    /// <summary>Владелец пакета у поставщика.</summary>
    public int? OwnershipId { get; set; }
}
