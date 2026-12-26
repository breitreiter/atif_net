using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Atif.Net;

/// <summary>One line of an ATIF v2.0 document. <see cref="Type"/> says which of the six it is.</summary>
public abstract record AtifRecord : AtifObject
{
    [JsonPropertyOrder(-100)]
    public abstract string Type { get; }
}

public sealed record MetaRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "meta";
    public required DocumentMeta Meta { get; set; }
}

public sealed record EventRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "event";
    [JsonPropertyOrder(-2)] public string? SessionId { get; set; }
    [JsonPropertyOrder(-1)] public string? TrajectoryId { get; set; }
    public required TrajectoryEvent Event { get; set; }
}

public sealed record SessionRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "session";
    [JsonPropertyOrder(-2)] public string? SessionId { get; set; }
    public Session? Session { get; set; }
}

public sealed record TrajectoryRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "trajectory";
    [JsonPropertyOrder(-2)] public string? SessionId { get; set; }
    [JsonPropertyOrder(-1)] public string? TrajectoryId { get; set; }
    public Trajectory? Trajectory { get; set; }
}

public sealed record StepRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "step";
    [JsonPropertyOrder(-2)] public string? SessionId { get; set; }
    [JsonPropertyOrder(-1)] public string? TrajectoryId { get; set; }
    public required Step Step { get; set; }
}

public sealed record ExtensionRecord : AtifRecord
{
    [JsonPropertyOrder(-100)] public override string Type => "extension";
    [JsonPropertyOrder(-2)] public string? SessionId { get; set; }
    [JsonPropertyOrder(-1)] public string? TrajectoryId { get; set; }
    public required ExtensionPayload Extension { get; set; }
}

public sealed record ExtensionPayload : AtifObject
{
    public string? Namespace { get; set; }
    public JsonObject? Data { get; set; }
}

public sealed record DocumentMeta : AtifExtensible
{
    public string? SchemaVersion { get; set; }
    /// <summary>"events" or "trajectories".</summary>
    public string? DocumentType { get; set; }
    public Timestamp? CreateTime { get; set; }
    public DocumentManifest? Manifest { get; set; }
}

/// <summary>A preview at the head of a trajectories document. The body records are authoritative.</summary>
public sealed record DocumentManifest : AtifObject
{
    public List<SessionRecord>? Sessions { get; set; }
    public List<TrajectoryRecord>? Trajectories { get; set; }
}
