using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Atif.Net.Tests;

/// <summary>
/// Upstream's semantic comparator for trajectories documents (conformance/README.md), as far as hydration and
/// migration need it: records matched by their ids and not their line, keys in any order, an absent array the
/// same as an empty one outside the opaque subtrees, numbers by value within a tolerance, true never 1,
/// timestamps by instant, meta.create_time not compared, and a session record allowed to be left out.
/// </summary>
static class SemanticSame
{
    const string V1 = "com.harborframework.v1";

    static readonly HashSet<string> Opaque =
        ["annotations", "arguments", "data", "extensions", "headers", "input_schema", "output_schema", "parameters", "requested_schema"];

    // What v1-migration.md defines under the v1 namespace. Any other key there is a converter's own.
    static readonly HashSet<string> V1Defined =
    [
        "schema_version", "omitted_session_id", "omitted_trajectory_id", "llm_call_count", "message_was_string",
        "continued_trajectory_ref", "subagent_trajectory_ref", "extra", "tool_call_extra", "observation_extra",
    ];

    /// <summary>Null when the same; otherwise the first difference. With <paramref name="privateV1Keys"/> off, only the defined v1 keys are compared.</summary>
    public static string? Difference(string expected, string actual, bool privateV1Keys = true)
    {
        var (want, twiceExpected) = Records(expected, privateV1Keys);
        var (have, twiceActual) = Records(actual, privateV1Keys);
        // A record's id is its place. Two with one id would hide each other, whichever side they are on.
        if (twiceExpected is not null) return $"{twiceExpected}: more than once in what was expected";
        if (twiceActual is not null) return $"{twiceActual}: more than once";
        foreach (var (key, record) in want)
        {
            if (!have.TryGetValue(key, out var other))
            {
                if (key.StartsWith("session ")) continue;
                return $"{key}: missing";
            }
            if (Difference(record, other, key) is { } difference) return difference;
        }
        return have.Keys.Except(want.Keys).FirstOrDefault() is { } extra ? $"{extra}: not expected" : null;
    }

    static (Dictionary<string, JsonNode> Records, string? Twice) Records(string text, bool privateV1Keys)
    {
        string? twice = null;
        var records = new Dictionary<string, JsonNode>();
        var extensions = new Dictionary<string, int>();
        foreach (var line in text.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var record = JsonNode.Parse(line)!.AsObject();
            var type = (string?)record["type"];
            var key = type switch
            {
                "meta" => "meta",
                "session" => $"session {record["session_id"]}",
                "trajectory" => $"trajectory {record["trajectory_id"]}",
                "step" => $"step {record["trajectory_id"]}/{record["step"]?["step_id"]}",
                "extension" when (string?)record["extension"]?["namespace"] is var ns =>
                    $"extension {ns} #{extensions[ns ?? ""] = extensions.GetValueOrDefault(ns ?? "") + 1}",
                _ => $"{type} #{records.Count}",
            };
            if (type == "meta") record["meta"]?.AsObject().Remove("create_time");
            if (!records.TryAdd(key, Normal(record, opaque: false, privateV1Keys)!)) twice ??= key;
        }
        return (records, twice);
    }

    // Nulls and, outside an opaque subtree, empty arrays are as good as absent.
    static JsonNode? Normal(JsonNode? node, bool opaque, bool privateV1Keys)
    {
        switch (node)
        {
            case JsonObject o:
                var result = new JsonObject();
                foreach (var (name, value) in o)
                {
                    if (value is null && !opaque) continue;
                    if (!opaque && value is JsonArray { Count: 0 }) continue;
                    if (!opaque && name == "extensions" && value is JsonObject map)
                    {
                        var kept = new JsonObject();
                        foreach (var (ns, payload) in map)
                            kept[ns] = ns == V1 && !privateV1Keys && payload is JsonObject v1
                                ? new JsonObject(v1.Where(p => V1Defined.Contains(p.Key)).Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())))
                                : payload?.DeepClone();
                        if (kept[V1] is JsonObject { Count: 0 }) kept.Remove(V1);
                        if (kept.Count > 0) result[name] = kept;
                        continue;
                    }
                    result[name] = opaque || Opaque.Contains(name) ? value?.DeepClone() : Normal(value, false, privateV1Keys);
                }
                return result;
            case JsonArray a:
                return new JsonArray([.. a.Select(item => Normal(item, opaque, privateV1Keys))]);
            default:
                return node?.DeepClone();
        }
    }

    static string? Difference(JsonNode? expected, JsonNode? actual, string path)
    {
        var (a, b) = (expected?.GetValueKind() ?? JsonValueKind.Null, actual?.GetValueKind() ?? JsonValueKind.Null);
        if (a != b) return $"{path}: expected {Show(expected)}, was {Show(actual)}";
        switch (expected)
        {
            case JsonObject want:
                var have = actual!.AsObject();
                if (want.Select(p => p.Key).Except(have.Select(p => p.Key)).FirstOrDefault() is { } missing) return $"{path}.{missing}: missing, expected {Show(want[missing])}";
                if (have.Select(p => p.Key).Except(want.Select(p => p.Key)).FirstOrDefault() is { } extra) return $"{path}.{extra}: not expected, was {Show(have[extra])}";
                return want.Select(p => Difference(p.Value, have[p.Key], $"{path}.{p.Key}")).FirstOrDefault(d => d is not null);
            case JsonArray want:
                var items = actual!.AsArray();
                if (want.Count != items.Count) return $"{path}: expected {want.Count} items, was {items.Count}";
                return want.Select((item, i) => Difference(item, items[i], $"{path}[{i}]")).FirstOrDefault(d => d is not null);
            case JsonValue when a == JsonValueKind.String:
                string x = (string)expected!, y = (string)actual!;
                if (x == y) return null;
                var time = path.EndsWith("_time") || path.EndsWith("timestamp");
                return time && DateTimeOffset.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var s)
                    && DateTimeOffset.TryParse(y, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) && s == t
                    ? null : $"{path}: expected \"{x}\", was \"{y}\"";
            case JsonValue when a == JsonValueKind.Number:
                string p = expected.ToJsonString(), q = actual!.ToJsonString();
                if (p == q) return null;
                bool wholeP = long.TryParse(p, out var i1), wholeQ = long.TryParse(q, out var i2);
                if (wholeP && wholeQ) return i1 == i2 ? null : $"{path}: expected {p}, was {q}";
                double d1 = double.Parse(p, CultureInfo.InvariantCulture), d2 = double.Parse(q, CultureInfo.InvariantCulture);
                return Math.Abs(d1 - d2) <= Math.Max(1e-9 * Math.Max(Math.Abs(d1), Math.Abs(d2)), 1e-12) ? null : $"{path}: expected {p}, was {q}";
            default:
                return null;
        }
    }

    static string Show(JsonNode? node) => node?.ToJsonString() is { } text ? (text.Length > 160 ? text[..160] + "…" : text) : "null";
}
