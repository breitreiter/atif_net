using System.Globalization;
using System.Text.Json;

namespace Atif.Net.Tests;

/// <summary>
/// Whether two JSON values say the same thing: keys in any order, arrays in order, strings exact, true never 1,
/// and a number equal to another by value (5000 and 5000.0), as upstream's comparator has it for reader cases.
/// </summary>
static class JsonSame
{
    /// <summary>Null when the same; otherwise where they first differ.</summary>
    public static string? Difference(JsonElement expected, JsonElement actual, string path = "$")
    {
        if (expected.ValueKind != actual.ValueKind) return $"{path}: expected {expected.ValueKind}, was {actual.ValueKind}";
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                var want = expected.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                var have = actual.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                if (want.Keys.Except(have.Keys).FirstOrDefault() is { } missing) return $"{path}.{missing}: missing";
                if (have.Keys.Except(want.Keys).FirstOrDefault() is { } extra) return $"{path}.{extra}: not expected";
                return want.Select(p => Difference(p.Value, have[p.Key], $"{path}.{p.Key}")).FirstOrDefault(d => d is not null);
            case JsonValueKind.Array:
                if (expected.GetArrayLength() != actual.GetArrayLength()) return $"{path}: expected {expected.GetArrayLength()} items, was {actual.GetArrayLength()}";
                return expected.EnumerateArray().Zip(actual.EnumerateArray()).Select((p, i) => Difference(p.First, p.Second, $"{path}[{i}]")).FirstOrDefault(d => d is not null);
            case JsonValueKind.String:
                return expected.GetString() == actual.GetString() ? null : $"{path}: expected \"{expected.GetString()}\", was \"{actual.GetString()}\"";
            case JsonValueKind.Number:
                return Number(expected) == Number(actual) ? null : $"{path}: expected {expected.GetRawText()}, was {actual.GetRawText()}";
            default:
                return null;
        }
    }

    /// <summary>Two NDJSON documents, line by line. Blank lines are not records.</summary>
    public static string? Difference(string expected, string actual)
    {
        string[] want = Lines(expected), have = Lines(actual);
        for (var i = 0; i < Math.Min(want.Length, have.Length); i++)
        {
            using JsonDocument a = JsonDocument.Parse(want[i]), b = JsonDocument.Parse(have[i]);
            if (Difference(a.RootElement, b.RootElement) is { } difference) return $"line {i + 1}: {difference}";
        }
        return want.Length == have.Length ? null : $"expected {want.Length} lines, was {have.Length}";
    }

    static string[] Lines(string text) => [.. text.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))];

    static decimal Number(JsonElement n) =>
        n.TryGetDecimal(out var d) ? d : decimal.Parse(n.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture);
}
