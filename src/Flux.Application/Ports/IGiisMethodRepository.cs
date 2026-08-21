using Flux.Domain.Entities;

namespace Flux.Application.Ports;

/// <summary>
/// Справочник методов GIIS.
/// </summary>
public interface IGiisMethodRepository
{
    /// <summary>Возвращает метод по имени или null.</summary>
    Task<GiisMethod?> GetByNameAsync(string methodName, CancellationToken cancellationToken = default);

    /// <summary>Возвращает все методы каталога.</summary>
    Task<IReadOnlyList<GiisMethod>> ListAllAsync(CancellationToken cancellationToken = default);
}
