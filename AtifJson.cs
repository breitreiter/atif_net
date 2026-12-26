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

    public static JavaScriptEncoder Encoder => AtifJsonContext.Shared.Options.Encoder!;
}
