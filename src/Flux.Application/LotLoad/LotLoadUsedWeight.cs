namespace Flux.Application.LotLoad;

/// <summary>
/// Корректировка used-weight в снимке по массе родителя в ГИИС. Мастер камня не трогаем.
/// </summary>
public static class LotLoadUsedWeight
{
    /// <summary>
    /// Если суммы used-weight нет в ГИИС — пропорционально уменьшает used-weight пакетов без ИНП.
    /// </summary>
    /// <returns>false, если даже после scale массы не хватает.</returns>
    public static bool TryFit(IList<LotLoadPacketSnapshot> packets, decimal giisWeightCt)
    {
        var due = packets.Where(p => string.IsNullOrWhiteSpace(p.Inp)).ToList();
        if (due.Count == 0)
        {
            return true;
        }

        var left = due.Sum(p => p.UsedWeightCt);
        if (left <= giisWeightCt)
        {
            return true;
        }

        if (giisWeightCt <= 0)
        {
            return false;
        }

        var percent = giisWeightCt / left;
        foreach (var packet in due)
        {
            packet.UsedWeightCt = Math.Round(packet.UsedWeightCt * percent, 2, MidpointRounding.AwayFromZero);
        }

        var max = due.OrderByDescending(p => p.UsedWeightCt).First();
        left = due.Sum(p => p.UsedWeightCt);
        max.UsedWeightCt -= left - giisWeightCt;
        if (max.UsedWeightCt < 0)
        {
            max.UsedWeightCt = 0;
        }

        left = due.Sum(p => p.UsedWeightCt);
        return left <= giisWeightCt;
    }
}
