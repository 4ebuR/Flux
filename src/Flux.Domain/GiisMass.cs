namespace Flux.Domain;

/// <summary>
/// Единицы массы ГИИС: карат × 20000, uom CTM.
/// </summary>
public static class GiisMass
{
    /// <summary>Множитель XML ГИИС: карат × это число.</summary>
    public const int CaratMultiplier = 20000;

    /// <summary>Единица измерения в XML.</summary>
    public const string UnitCtm = "CTM";

    /// <summary>Караты → целое ГИИС.</summary>
    public static long ToRaw(decimal carats) =>
        (long)Math.Round(carats * CaratMultiplier, MidpointRounding.AwayFromZero);

    /// <summary>Целое ГИИС → караты.</summary>
    public static decimal ToCarats(long weightRaw) => weightRaw / (decimal)CaratMultiplier;
}
