using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Flux.Domain;

namespace Flux.Application.Giis;

/// <summary>
/// Снимок поиска дубликатов в TargetParamsJson. CADAS не участвует.
/// </summary>
public sealed class DuplicateSearchSnapshot
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Снимок из JSON цели.</summary>
    public static DuplicateSearchSnapshot FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new DuplicateSearchSnapshot();
        }

        return JsonSerializer.Deserialize<DuplicateSearchSnapshot>(json, JsonOptions)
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
            .OrderBy(x => x.Description, StringComparer.Ordinal)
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
