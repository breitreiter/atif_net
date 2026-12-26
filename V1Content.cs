using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Atif.Net;

/// <summary>
/// What a v1 step says or a v1 tool returned: a bare string through v1.5, and from v1.6 either that or a list of
/// parts. Which of the two it was is kept, so that it can be written back the same.
/// </summary>
[JsonConverter(typeof(V1ContentConverter))]
public sealed record V1Content
{
    public string? Text { get; init; }
    public List<V1ContentPart>? Parts { get; init; }

    /// <summary>The text, whichever way it was written: the string, or the text parts joined.</summary>
    public override string ToString() => Text ?? string.Concat((Parts ?? []).Select(p => p.Text));

    public static implicit operator V1Content(string text) => new() { Text = text };
}

/// <summary>A part of v1 content: text, an image (v1.6) or audio (v1.8).</summary>
public sealed record V1ContentPart : AtifObject
{
    public string? Type { get; set; }
    public string? Text { get; set; }
    public V1MediaSource? Source { get; set; }
}

public sealed record V1MediaSource : AtifObject
{
    public string? MediaType { get; set; }
    /// <summary>A path beside the trajectory, or a URL.</summary>
    public string? Path { get; set; }
    /// <summary>Audio only.</summary>
    public double? DurationSec { get; set; }
}

sealed class V1ContentConverter : JsonConverter<V1Content>
{
    public override V1Content Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => new() { Text = reader.GetString() },
        JsonTokenType.StartArray => new() { Parts = WithoutNulls(JsonSerializer.Deserialize(ref reader, Parts(options))) },
        _ => throw new JsonException("v1 content is a string or a list of parts."),
    };

    public override void Write(Utf8JsonWriter writer, V1Content value, JsonSerializerOptions options)
    {
        if (value.Parts is { } parts) JsonSerializer.Serialize(writer, parts, Parts(options));
        else writer.WriteStringValue(value.Text ?? "");
    }

    // The null check that follows the models cannot see inside a converter, so the parts are checked here.
    static List<V1ContentPart>? WithoutNulls(List<V1ContentPart>? parts) =>
        parts?.Contains(null!) == true ? throw new JsonException("A v1 content part is null.") : parts;

    static JsonTypeInfo<List<V1ContentPart>> Parts(JsonSerializerOptions options) => (JsonTypeInfo<List<V1ContentPart>>)options.GetTypeInfo(typeof(List<V1ContentPart>));
}
