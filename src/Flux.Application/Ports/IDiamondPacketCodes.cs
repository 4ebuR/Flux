namespace Flux.Application.Ports;

/// <summary>
/// Чтение ИНП пакетов. Имена таблиц поставщика сюда не входят.
/// </summary>
public interface IDiamondPacketCodes
{
    /// <summary>
    /// ИНП по номеру пакета. Ключ есть только если пакет найден.
    /// Пустое значение — пакет есть, ИНП ещё не записан.
    /// </summary>
    Task<IReadOnlyDictionary<string, string?>> GetDmdkCodesAsync(
        IReadOnlyCollection<string> numbers,
        CancellationToken cancellationToken = default);
}
