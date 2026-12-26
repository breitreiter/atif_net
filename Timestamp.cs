using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atif.Net;

/// <summary>
/// An RFC 3339 timestamp that keeps the text it was read as, so a document written again says what it said:
/// ".500Z" stays ".500Z" and an offset stays an offset. <see cref="Value"/> is the instant.
/// </summary>
[JsonConverter(typeof(TimestampConverter))]
public readonly record struct Timestamp(string Text)
{
    public DateTimeOffset Value => DateTimeOffset.Parse(Text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public bool TryGetValue(out DateTimeOffset value) =>
        DateTimeOffset.TryParse(Text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);

    /// <summary>UTC with a trailing Z, and fractional seconds only where there are some, as the spec asks of writers.</summary>
    public static Timestamp From(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new(utc.ToString(utc.Ticks % TimeSpan.TicksPerSecond == 0 ? "yyyy-MM-dd'T'HH:mm:ss'Z'" : "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
    }

    public static implicit operator Timestamp(DateTimeOffset value) => From(value);

    public override string ToString() => Text;
}

sealed class TimestampConverter : JsonConverter<Timestamp>
{
    public override Timestamp Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetString() ?? throw new JsonException("A timestamp is a string."));

    public override void Write(Utf8JsonWriter writer, Timestamp value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Text);
}
