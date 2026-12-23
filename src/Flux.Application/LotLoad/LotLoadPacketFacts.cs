namespace Flux.Application.LotLoad;

/// <summary>Счётчики пакетов и тексты отказа, когда грузить нечего.</summary>
public static class LotLoadPacketFacts
{
    /// <summary>Сколько пакетов уже с ИНП.</summary>
    public static int AlreadyWithInp(LotLoadSnapshot snapshot) =>
        snapshot.Packets.Count(packet => !string.IsNullOrWhiteSpace(packet.Inp));

    /// <summary>Текст отказа, если после захвата пакетов нет. Иначе null.</summary>
    public static string? MissingPacketsError(LotLoadSnapshot snapshot)
    {
        if (snapshot.Packets.Count > 0)
        {
            return null;
        }

        if (snapshot.DiamondFoundCount > 0
            && snapshot.DiamondSkippedStateCount == snapshot.DiamondFoundCount)
        {
            return "Пакеты не найдены: все камни в статусе 100. Пропущено: "
                + snapshot.DiamondSkippedStateCount
                + ".";
        }

        return "Пакеты не найдены.";
    }

    /// <summary>Результат захвата для экрана задач.</summary>
    public static string ClaimResult(LotLoadSnapshot snapshot)
    {
        if (snapshot.DiamondFoundCount == 0 && snapshot.Packets.Count == 0)
        {
            return "Задача взята из CADAS, статус 1015.";
        }

        var taken = snapshot.Packets.Count;
        var withInp = AlreadyWithInp(snapshot);
        var text = "Задача взята из CADAS, статус 1015. Камней: "
            + snapshot.DiamondFoundCount
            + ". Пропущено по статусу 100: "
            + snapshot.DiamondSkippedStateCount
            + ". Взято пакетов: "
            + taken
            + ".";
        if (withInp > 0)
        {
            text += " Уже с ИНП: " + withInp + ".";
        }

        return text;
    }
}
