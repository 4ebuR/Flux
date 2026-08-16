namespace Flux.Application.Ports;

/// <summary>
/// Источник текущего времени (для тестируемости и детерминизма).
/// </summary>
public interface IClock
{
    /// <summary>Текущее время в UTC.</summary>
    DateTimeOffset UtcNow { get; }
}

/// <summary>
/// Единица работы: фиксация изменений в постоянном хранилище Flux.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Сохраняет накопленные изменения в базе данных Flux.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
