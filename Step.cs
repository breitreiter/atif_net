using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atif.Net;

/// <summary>
/// One turn: what a user, the system or the agent said, and for an agent the actions it took. In a trajectories
/// document <see cref="StepId"/> is set; in an event a step is a slice, and may have none.
/// </summary>
public sealed record Step : AtifExtensible
{
    public int? StepId { get; set; }
    public List<string>? EventIds { get; set; }
    /// <summary>On a step copied from a parent trajectory: where it came from.</summary>
    public string? OriginalTrajectoryId { get; set; }
    public string? OriginalTrajectoryReason { get; set; }
    /// <summary>"system", "user" or "agent".</summary>
    public string? Source { get; set; }
    public string? AgentName { get; set; }
    public Timestamp? StartTime { get; set; }
    public Timestamp? EndTime { get; set; }
    public ModelMetadata? Model { get; set; }
    public CompactionInfo? Compaction { get; set; }
    public List<ContentPart>? Content { get; set; }
    public List<AtifAction>? Actions { get; set; }
    public List<Citation>? Citations { get; set; }
    public ErrorInfo? Error { get; set; }
    /// <summary>Open vocabulary: completed, tools, cancelled, max_tokens, context_limit, timed_out, errored, refused.</summary>
    public string? StopReason { get; set; }
    public StepMetrics? Metrics { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }

    /// <summary>
    /// Fields on the step's record in a trajectories document, beside its ids and <c>step</c>, that this version
    /// does not know. Held on the step so they stay with it when steps are moved, and written back.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, JsonElement>? EnvelopeUnknownFields { get; set; }

    /// <summary>The step's text parts, joined. Reasoning, media and action markers are left out.</summary>
    [JsonIgnore]
    public string MessageText => ContentPart.TextOf(Content);
}

public sealed record Citation : AtifExtensible
{
    public string? Uri { get; set; }
    public string? Title { get; set; }
    public string? CitedText { get; set; }
}

public sealed record CompactionInfo : AtifExtensible
{
    public string? Trigger { get; set; }
    /// <summary>Open vocabulary: replace, truncate, append.</summary>
    public string? Boundary { get; set; }
    public string? EventIdStart { get; set; }
    public string? EventIdEnd { get; set; }
    public int? StepIdStart { get; set; }
    public int? StepIdEnd { get; set; }
    public string? Summary { get; set; }
    public long? TokensBefore { get; set; }
    public long? TokensAfter { get; set; }
    public string? CompactionTrajectoryId { get; set; }
}
