using System.Text.Json;

namespace Atif.Net;

public enum AtifFormat
{
    /// <summary>ATIF v1.x: one JSON document. This SDK detects it and does not yet read it.</summary>
    V1,
    /// <summary>ATIF v2.x events: an append-only stream.</summary>
    V2Events,
    /// <summary>ATIF v2.x trajectories: consolidated.</summary>
    V2Trajectories,
}

static class AtifFormatDetection
{
    /// <summary>
    /// The spec's four steps, on line 1 alone and never on a file's name: a meta record is v2 by its document_type;
    /// a schema_version of ATIF-v1 is v1 on one line; an event record is a v2 events stream with no header; anything
    /// else is taken for v1 written over several lines.
    /// </summary>
    public static AtifFormat Detect(string firstLine, out JsonDocument? parsed)
    {
        parsed = null;
        try { parsed = JsonDocument.Parse(firstLine); }
        catch (JsonException) when (firstLine.TrimStart().StartsWith('{')) { return AtifFormat.V1; }
        catch (JsonException e) { throw new AtifFormatException("invalid-json", "Line 1 is not JSON.", 1, e); }

        var root = parsed.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new AtifFormatException("invalid-document-framing", "Line 1 is not a JSON object.", 1);

        var type = root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        if (type == "meta")
        {
            var meta = root.TryGetProperty("meta", out var m) && m.ValueKind == JsonValueKind.Object ? m : default;
            var version = Str(meta, "schema_version");
            if (version is null || !IsV2(version))
                throw new AtifFormatException("invalid-schema-version", $"meta.schema_version is {(version is null ? "missing" : $"'{version}'")}; this reader takes ATIF-v2.x.", 1);
            return Str(meta, "document_type") switch
            {
                "events" => AtifFormat.V2Events,
                "trajectories" => AtifFormat.V2Trajectories,
                var other => throw new AtifFormatException("unknown-enum-value", $"meta.document_type is {(other is null ? "missing" : $"'{other}'")}; it is 'events' or 'trajectories'.", 1),
            };
        }
        if (Str(root, "schema_version") is { } v1 && v1.StartsWith("ATIF-v1", StringComparison.Ordinal)) return AtifFormat.V1;
        if (type == "event") return AtifFormat.V2Events;
        throw new AtifFormatException("invalid-meta-header", "Line 1 is neither an ATIF v2 meta record, an event record, nor an ATIF v1 document.", 1);
    }

    public static bool IsV2(string version) =>
        version.StartsWith("ATIF-v2.", StringComparison.Ordinal) && version.Length > 8 && version.AsSpan(8).IndexOfAnyExceptInRange('0', '9') < 0
        && (version.Length == 9 || version[8] != '0');

    static string? Str(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
