using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Atif.Net;

/// <summary>
/// The base of every structured ATIF object. A field this SDK does not know (a later ATIF-v2.x minor) is kept in
/// <see cref="UnknownFields"/> and written back, so reading and writing a document loses nothing.
/// </summary>
public abstract record AtifObject
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownFields { get; set; }
}

/// <summary>An <see cref="AtifObject"/> that carries <c>extensions</c>: a map from a reverse-DNS name or URI to an object.</summary>
public abstract record AtifExtensible : AtifObject
{
    [JsonPropertyOrder(1000)]
    public JsonObject? Extensions { get; set; }
}
