using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Flux.Application;

/// <summary>
/// JSON для FluxDb. Кириллица пишется буквами, не последовательностями \uXXXX.
/// </summary>
public static class FluxJson
{
    /// <summary>Анонимные объекты и словари, имена свойств уже в JSON-виде.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Снимки со свойствами PascalCase.</summary>
    public static JsonSerializerOptions CamelCase { get; } = new(Options)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
