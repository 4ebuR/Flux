namespace Flux.Application.LotLoad;

/// <summary>
/// Постоянные реквизиты XML LoadLot. Масса × 20000 и стоимость × 10000 здесь не задаются.
/// </summary>
public sealed class LotLoadOptions
{
    /// <summary>Имя секции.</summary>
    public const string SectionName = "LotLoad";

    /// <summary>type.</summary>
    public string Type { get; set; } = "GEMSTONE";

    /// <summary>subType.</summary>
    public string SubType { get; set; } = "TREATED_GEMSTONES";

    /// <summary>phase.</summary>
    public string Phase { get; set; } = "GEMS_TREATMENT";

    /// <summary>process.</summary>
    public string Process { get; set; } = "STORED";

    /// <summary>remains.</summary>
    public bool Remains { get; set; }

    /// <summary>uom.</summary>
    public string Uom { get; set; } = "CTM";

    /// <summary>OKPD2.</summary>
    public string Okpd2 { get; set; } = "32.12.11.121";

    /// <summary>TNVED.</summary>
    public string Tnved { get; set; } = "7102.39.000.0";

    /// <summary>Тип камня. Сейчас DIAMOND.</summary>
    public string GemType { get; set; } = "DIAMOND";

    /// <summary>costList/type.</summary>
    public string CostType { get; set; } = "P_REPORTEDVALUE";

    /// <summary>costList/currency.</summary>
    public string Currency { get; set; } = "USD";

    /// <summary>costList/rateVAT.</summary>
    public string RateVat { get; set; } = "NDS_NULL";

    /// <summary>Владелец партии.</summary>
    public LotLoadOwnerOptions Owner { get; set; } = new();
}

/// <summary>
/// legal владельца в SendBatch.
/// </summary>
public sealed class LotLoadOwnerOptions
{
    /// <summary>IDTOP.</summary>
    public string IdTop { get; set; } = "ЮЛ1140900090900000";

    /// <summary>ОГРН.</summary>
    public string Ogrn { get; set; } = "1021400967092";

    /// <summary>ИНН.</summary>
    public string Inn { get; set; } = "1433000147";

    /// <summary>КПП.</summary>
    public string Kpp { get; set; } = "143301001";
}
