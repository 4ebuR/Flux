using System.Text.Json;
using Flux.Domain;

namespace Flux.Application.Giis;

/// <summary>Дети партий из ObservedResultJson шага иерархии.</summary>
public static class DuplicateSearchObserved
{
    /// <summary>Прямые batches и число страниц. Пустой и битый JSON даёт одну пустую страницу.</summary>
    public static (int Pages, IReadOnlyList<DuplicateCandidate> Batches) Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (1, []);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var pages = root.TryGetProperty("pages", out var pagesEl) && pagesEl.TryGetInt32(out var count) && count > 0
                ? count
                : 1;
            var batches = new List<DuplicateCandidate>();
            if (root.TryGetProperty("batches", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var uin = Text(item, "UIN_INP") ?? Text(item, "uin") ?? string.Empty;
                    var name = Text(item, "name") ?? string.Empty;
                    var description = Text(item, "description") ?? string.Empty;
                    var weight = Whole(item, "weight");
                    batches.Add(new DuplicateCandidate(description, uin, name, weight));
                }
            }

            return (pages, batches);
        }
        catch (JsonException)
        {
            return (1, []);
        }
    }

    private static string? Text(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static long? Whole(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        return value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), out var parsed)
            ? parsed
            : null;
    }
}

/// <summary>Отбор пакетов по номерам из уже прочитанных детей.</summary>
public static class DuplicateSearchPackets
{
    /// <summary>Номера через запятую. Пробелы вокруг запятой снимаются, пустые и повторные пропускаются.</summary>
    public static IReadOnlyList<string> Split(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var numbers = new List<string>();
        foreach (var part in query.Split(','))
        {
            var number = part.Trim();
            if (number.Length == 0 || !seen.Add(number))
            {
                continue;
            }

            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>Совпадения в порядке ввода. Пустой запрос — null, таблица дубликатов остаётся.</summary>
    public static PacketLookup? Find(IEnumerable<DuplicateCandidate> children, string? query)
    {
        var numbers = Split(query);
        if (numbers.Count == 0)
        {
            return null;
        }

        var rows = children
            .Select(x => new DuplicateCandidate(
                x.Description.Trim(),
                x.Uin.Trim(),
                x.Name?.Trim() ?? string.Empty,
                x.Weight))
            .Where(x => x.Description.Length > 0 && x.Uin.Length > 0)
            .ToList();
        var duplicated = rows
            .GroupBy(x => x.Description, StringComparer.Ordinal)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);
        var byNumber = rows.ToLookup(x => x.Description, StringComparer.Ordinal);
        var found = new List<PacketMatch>();
        var missing = new List<string>();
        foreach (var number in numbers)
        {
            var hits = byNumber[number].OrderBy(x => x.Uin, StringComparer.Ordinal).ToList();
            if (hits.Count == 0)
            {
                missing.Add(number);
                continue;
            }

            var duplicate = duplicated.Contains(number);
            foreach (var hit in hits)
            {
                found.Add(new PacketMatch(
                    hit.Description,
                    hit.Uin,
                    hit.Name,
                    hit.Weight is { } stone ? GiisMass.ToCarats(stone) : 0m,
                    duplicate));
            }
        }

        return new PacketLookup(found, missing);
    }
}

/// <summary>Результат поиска номеров на одной карточке.</summary>
/// <param name="Found">Все строки найденных номеров.</param>
/// <param name="Missing">Номера из ввода, которых среди детей нет.</param>
public sealed record PacketLookup(IReadOnlyList<PacketMatch> Found, IReadOnlyList<string> Missing);

/// <summary>Одна строка таблицы найденных пакетов.</summary>
/// <param name="Description">Номер пакета.</param>
/// <param name="Uin">ИНП.</param>
/// <param name="Name">Наименование.</param>
/// <param name="WeightCt">Вес в каратах.</param>
/// <param name="Duplicate">Номер встречается среди детей больше одного раза.</param>
public sealed record PacketMatch(string Description, string Uin, string Name, decimal WeightCt, bool Duplicate);
