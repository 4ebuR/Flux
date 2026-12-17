using System.Globalization;

namespace Flux.Application.Giis;

/// <summary>Длительность запроса для экрана: секунды, затем минуты, затем часы.</summary>
public static class GiisDurationText
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Текст длительности от создания до последнего обновления.</summary>
    public static string Format(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        var seconds = elapsed.TotalSeconds;
        if (seconds < 60)
        {
            var whole = (long)Math.Round(seconds);
            if (whole >= 60)
            {
                return FromWholeSeconds(60);
            }

            var text = seconds < 10
                ? seconds.ToString("0.0", Ru)
                : whole.ToString("0", Ru);
            return text + " с";
        }

        return FromWholeSeconds((long)Math.Round(seconds));
    }

    private static string FromWholeSeconds(long total)
    {
        var hours = total / 3600;
        var minutes = total % 3600 / 60;
        var seconds = total % 60;
        if (hours > 0)
        {
            return hours.ToString(Ru) + " ч " + minutes.ToString(Ru) + " мин " + seconds.ToString(Ru) + " с";
        }

        return minutes.ToString(Ru) + " мин " + seconds.ToString(Ru) + " с";
    }
}
