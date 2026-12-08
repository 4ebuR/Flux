using Flux.Application.Ports;

namespace Flux.Infrastructure.Giis.Adapters;

/// <summary>
/// Выбирает адаптер по имени Send-метода.
/// </summary>
public sealed class CompositeGiisPayloadBuilder(IEnumerable<IGiisPayloadBuilder> builders) : IGiisPayloadBuilder
{
    private readonly IGiisPayloadBuilder[] _builders = builders.ToArray();

    /// <inheritdoc />
    public bool CanBuild(string sendMethodName) => _builders.Any(x => x.CanBuild(sendMethodName));

    /// <inheritdoc />
    public string BuildRequestXml(string sendMethodName, string plannedParamsJson)
    {
        var builder = _builders.FirstOrDefault(x => x.CanBuild(sendMethodName))
                      ?? throw new InvalidOperationException($"Нет адаптера XML для {sendMethodName}.");
        return builder.BuildRequestXml(sendMethodName, plannedParamsJson);
    }
}
