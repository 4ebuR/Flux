namespace Flux.Application.Ports;

/// <summary>
/// Чтение пакетов CADAS. Имена таблиц сюда не входят.
/// </summary>
public interface ICadasDiamondPacket
{
    /// <summary>
    /// ИНП по номеру пакета. Ключ — номер без ведущих нулей.
    /// Ключ есть только если пакет найден. Пустое значение — пакет есть, ИНП ещё не записан.
    /// </summary>
    Task<IReadOnlyDictionary<string, string?>> GetDmdkCodesAsync(
        IReadOnlyCollection<string> numbers,
        CancellationToken cancellationToken = default);
}
