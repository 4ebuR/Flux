using System.Security.Cryptography;
using System.Text;
using Flux.Domain;

namespace Flux.Application.LotLoad;

/// <summary>
/// IdempotencyKey = GoalType|SourceDocument|MethodName|RequestId. Guid.NewGuid в ключе запрещён.
/// </summary>
public static class LotLoadIdempotency
{
    /// <summary>Ключ SendGetBatch по UIN_INP ведомости.</summary>
    public static string GetBatch(string taskGuid, string parentInp) =>
        $"{GoalTypes.LotLoad}|{taskGuid}|{GiisMethodPair.SendGetBatch}|uin:{parentInp}";

    /// <summary>Ключ одной страницы детей ведомости перед повтором SendBatch.</summary>
    public static string ChildPage(string taskGuid, string parentInp, int page) =>
        $"{GoalTypes.LotLoad}|{taskGuid}|{GiisMethodPair.SendGetBatchHierarchy}|child:{parentInp}:{page}";

    /// <summary>Ключ SendBatch по составу пачки (сортированные GUID).</summary>
    public static string SendBatch(string taskGuid, IEnumerable<Guid> packetIds)
    {
        var joined = string.Join(
            ",",
            packetIds.OrderBy(x => x).Select(x => x.ToString("D")));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)))
            .ToLowerInvariant();
        return $"{GoalTypes.LotLoad}|{taskGuid}|{GiisMethodPair.SendBatch}|packets:{hash}";
    }

    /// <summary>RequestId из полного ключа (четвёртая часть).</summary>
    public static string RequestIdOf(string idempotencyKey)
    {
        var parts = idempotencyKey.Split('|');
        return parts.Length >= 4 ? parts[3] : idempotencyKey;
    }
}
