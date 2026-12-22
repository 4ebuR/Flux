using System.Globalization;
using System.Text.Json;
using Flux.Application;
using Flux.Domain;

namespace Flux.Application.Giis;

/// <summary>
/// Снимок поиска дубликатов в TargetParamsJson. CADAS только читается.
/// </summary>
public sealed class DuplicateSearchSnapshot
{
    /// <summary>uin или setId.</summary>
    public string Key { get; set; } = "uin";

    /// <summary>ИНП партии или ИНП ведомости комплектации.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>Текст, пока страницы ещё читаются.</summary>
    public string? Progress { get; set; }

    /// <summary>Текст, если один из запросов не выполнен.</summary>
    public string? Error { get; set; }

    /// <summary>Все страницы собраны, таблица окончательная.</summary>
    public bool Ready { get; set; }

    /// <summary>Оператор убрал карточку с экрана. Задача в базе остаётся.</summary>
    public bool Dismissed { get; set; }

    /// <summary>Строки с номером пакета, который встретился больше одного раза.</summary>
    public List<DuplicateSearchRow> Rows { get; set; } = [];

    /// <summary>Текст, если ИНП CADAS прочитать не удалось. Таблица ГИИС при этом остаётся.</summary>
    public string? CadasNote { get; set; }

    /// <summary>Имя файла: {setId}_set.xlsx или {uin}.xlsx.</summary>
    public static string FileNameFor(string key, string value)
    {
        var safe = SafeFileName(value);
        return string.Equals(key, "setId", StringComparison.Ordinal)
            ? safe + "_set.xlsx"
            : safe + ".xlsx";
    }

    /// <summary>Имя файла найденных пакетов: {setId}_set_packets.xlsx или {uin}_packets.xlsx.</summary>
    public static string PacketFileNameFor(string key, string value)
    {
        var safe = SafeFileName(value);
        return string.Equals(key, "setId", StringComparison.Ordinal)
            ? safe + "_set_packets.xlsx"
            : safe + "_packets.xlsx";
    }

    private static string SafeFileName(string value)
    {
        var safe = value.Trim();
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(ch, '_');
        }

        return safe.Length == 0 ? "duplicates" : safe;
    }

    /// <summary>JSON снимка.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, FluxJson.CamelCase);

    /// <summary>Снимок из JSON цели.</summary>
    public static DuplicateSearchSnapshot FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new DuplicateSearchSnapshot();
        }

        return JsonSerializer.Deserialize<DuplicateSearchSnapshot>(json, FluxJson.CamelCase)
               ?? new DuplicateSearchSnapshot();
    }
}

/// <summary>Одна строка таблицы дубликатов.</summary>
public sealed class DuplicateSearchRow
{
    /// <summary>Номер пакета, description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>ИНП партии.</summary>
    public string Uin { get; set; } = string.Empty;

    /// <summary>Наименование.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Вес в каратах.</summary>
    public decimal WeightCt { get; set; }

    /// <summary>Пакет с этим номером найден в CADAS.</summary>
    public bool CadasFound { get; set; }

    /// <summary>ИНП CADAS. Пусто, если пакета нет или DmdkCode ещё не записан.</summary>
    public string? CadasInp { get; set; }

    /// <summary>Сверка ИНП ГИИС с CADAS: match, other, empty или none.</summary>
    public string CadasMatch { get; set; } = DuplicateSearchCadas.None;
}

/// <summary>Сверка строк дубликатов с ИНП CADAS.</summary>
public static class DuplicateSearchCadas
{
    /// <summary>ИНП ГИИС совпал с CADAS.</summary>
    public const string Match = "match";

    /// <summary>В CADAS записан другой ИНП.</summary>
    public const string Other = "other";

    /// <summary>Пакет есть, ИНП в CADAS пустой.</summary>
    public const string Empty = "empty";

    /// <summary>Пакета с таким номером в CADAS нет.</summary>
    public const string None = "none";

    /// <summary>Номер пакета CADAS. Description ГИИС — текст, Number в CADAS — int.</summary>
    public static bool TryNumber(string? text, out int number) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    /// <summary>Ключ словаря без ведущих нулей.</summary>
    public static string NumberKey(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Проставляет ИНП CADAS и вид сверки. Порядок строк не меняет.</summary>
    public static void Apply(IReadOnlyList<DuplicateSearchRow> rows, IReadOnlyDictionary<string, string?> codes)
    {
        foreach (var row in rows)
        {
            if (!TryNumber(row.Description, out var number)
                || !codes.TryGetValue(NumberKey(number), out var code))
            {
                row.CadasFound = false;
                row.CadasInp = null;
                row.CadasMatch = None;
                continue;
            }

            row.CadasFound = true;
            row.CadasInp = string.IsNullOrWhiteSpace(code) ? null : code.Trim();
            if (row.CadasInp is null)
            {
                row.CadasMatch = Empty;
            }
            else if (string.Equals(row.CadasInp, row.Uin, StringComparison.Ordinal))
            {
                row.CadasMatch = Match;
            }
            else
            {
                row.CadasMatch = Other;
            }
        }
    }
}

/// <summary>Сбор дубликатов из детей всех страниц.</summary>
public static class DuplicateSearchRows
{
    /// <summary>Оставляет номера, которые встречаются больше одного раза, со всеми их ИНП.</summary>
    public static List<DuplicateSearchRow> Collect(IEnumerable<DuplicateCandidate> items)
    {
        var rows = items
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
        return rows
            .Where(x => duplicated.Contains(x.Description))
            .OrderBy(x => DuplicateSearchCadas.TryNumber(x.Description, out var number) ? number : int.MaxValue)
            .ThenBy(x => x.Description, StringComparer.Ordinal)
            .ThenBy(x => x.Uin, StringComparer.Ordinal)
            .Select(x => new DuplicateSearchRow
            {
                Description = x.Description,
                Uin = x.Uin,
                Name = x.Name,
                WeightCt = x.Weight is { } stone ? GiisMass.ToCarats(stone) : 0m,
            })
            .ToList();
    }
}

/// <summary>Ребёнок партии до отбора дубликатов.</summary>
/// <param name="Description">Номер пакета.</param>
/// <param name="Uin">ИНП.</param>
/// <param name="Name">Наименование.</param>
/// <param name="Weight">Элемент weight готового камня, единицы ГИИС.</param>
public sealed record DuplicateCandidate(string Description, string Uin, string Name, long? Weight);
