using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Atif.Net;

/// <summary>How ATIF is read and written as JSON: snake_case names, nothing written for an unset field, integers accepted as strings.</summary>
[JsonSerializable(typeof(MetaRecord))]
[JsonSerializable(typeof(EventRecord))]
[JsonSerializable(typeof(SessionRecord))]
[JsonSerializable(typeof(TrajectoryRecord))]
[JsonSerializable(typeof(StepRecord))]
[JsonSerializable(typeof(ExtensionRecord))]
[JsonSerializable(typeof(V1Trajectory))]
[JsonSerializable(typeof(V1Step))]
[JsonSerializable(typeof(V1Agent))]
[JsonSerializable(typeof(V1FinalMetrics))]
[JsonSerializable(typeof(V1ObservationResult))]
[JsonSerializable(typeof(List<V1ContentPart>))]
partial class AtifJsonContext : JsonSerializerContext
{
    public static readonly AtifJsonContext Shared = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // protobuf's JSON writes a 64-bit integer as a string; the spec asks a reader to take it.
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        // Text is written as it is, not as \uXXXX escapes: a transcript is mostly text.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}

static class AtifJson
{
    public static AtifRecord? Read(JsonElement line, string type) => type switch
    {
        "meta" => line.Deserialize(AtifJsonContext.Shared.MetaRecord),
        "event" => line.Deserialize(AtifJsonContext.Shared.EventRecord),
        "session" => line.Deserialize(AtifJsonContext.Shared.SessionRecord),
        "trajectory" => line.Deserialize(AtifJsonContext.Shared.TrajectoryRecord),
        "step" => line.Deserialize(AtifJsonContext.Shared.StepRecord),
        "extension" => line.Deserialize(AtifJsonContext.Shared.ExtensionRecord),
        _ => null,
    };

    public static void Write(Utf8JsonWriter writer, AtifRecord record)
    {
        switch (record)
        {
            case MetaRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.MetaRecord); break;
            case EventRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.EventRecord); break;
            case SessionRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.SessionRecord); break;
            case TrajectoryRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.TrajectoryRecord); break;
            case StepRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.StepRecord); break;
            case ExtensionRecord r: JsonSerializer.Serialize(writer, r, AtifJsonContext.Shared.ExtensionRecord); break;
            default: throw new ArgumentException($"Not an ATIF record: {record.GetType().Name}", nameof(record));
        }
    }

    /// <summary>
    /// Where the first null is in a list or map the models have, following the models and nothing else; null when
    /// there is none. A field the models do not know, and the producer's own JSON (arguments, extensions, data),
    /// are not looked into: a null there is theirs to mean something by, and is kept.
    /// </summary>
    public static string? NullItem(JsonElement element, JsonTypeInfo type, string path = "$")
    {
        switch (type.Kind)
        {
            case JsonTypeInfoKind.Object when element.ValueKind == JsonValueKind.Object:
                var modeled = Modeled.GetOrAdd(type.Type, _ => type.Properties.Where(p => !p.IsExtensionData).ToDictionary(p => p.Name));
                foreach (var property in element.EnumerateObject())
                    if (modeled.TryGetValue(property.Name, out var known) && type.Options.TryGetTypeInfo(known.PropertyType, out var of)
                        && NullItem(property.Value, of, $"{path}.{property.Name}") is { } found) return found;
                return null;

            case JsonTypeInfoKind.Enumerable when element.ValueKind == JsonValueKind.Array:
                var item = type.ElementType is { } t && type.Options.TryGetTypeInfo(t, out var i) ? i : null;
                var n = 0;
                foreach (var each in element.EnumerateArray())
                {
                    if (each.ValueKind == JsonValueKind.Null) return $"{path}[{n}]";
                    if (item is not null && NullItem(each, item, $"{path}[{n}]") is { } found) return found;
                    n++;
                }
                return null;

            case JsonTypeInfoKind.Dictionary when element.ValueKind == JsonValueKind.Object:
                var value = type.ElementType is { } v && type.Options.TryGetTypeInfo(v, out var d) ? d : null;
                foreach (var entry in element.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.Null) return $"{path}.{entry.Name}";
                    if (value is not null && NullItem(entry.Value, value, $"{path}.{entry.Name}") is { } found) return found;
                }
                return null;

            default:
                return null;
        }
    }

    static readonly ConcurrentDictionary<Type, Dictionary<string, JsonPropertyInfo>> Modeled = [];

    public static JavaScriptEncoder Encoder => AtifJsonContext.Shared.Options.Encoder!;
}
