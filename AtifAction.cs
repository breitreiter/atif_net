using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Atif.Net;

/// <summary>
/// A tool call and its result, as one object. <see cref="Name"/> and <see cref="Arguments"/> are what the agent
/// called; <see cref="Canonical"/>, when a producer set it, says what kind of thing that was across agents.
/// ATIF's "action": named AtifAction because <c>System.Action</c> is in scope in every C# file.
/// </summary>
public sealed record AtifAction : AtifExtensible
{
    public string? ActionId { get; set; }
    public List<string>? EventIds { get; set; }
    /// <summary>Open vocabulary: tool, system, user_interaction, policy, internal.</summary>
    public string? Type { get; set; }
    public string? ParentActionId { get; set; }
    /// <summary>"client", "environment", "provider" or "external".</summary>
    public string? Executor { get; set; }
    public string? EnvironmentName { get; set; }
    public string? TaskId { get; set; }
    public bool? TaskDetached { get; set; }
    public bool? Errored { get; set; }
    public ErrorInfo? Error { get; set; }
    public string? Name { get; set; }
    public string? Uri { get; set; }
    public JsonObject? Arguments { get; set; }
    public ApprovalInfo? Approval { get; set; }
    public List<ContentPart>? Output { get; set; }
    public CanonicalAction? Canonical { get; set; }
    public ModelMetadata? Model { get; set; }
    public StepMetrics? Metrics { get; set; }
    public Timestamp? StartTime { get; set; }
    public Timestamp? EndTime { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }

    /// <summary>The output's text parts, joined.</summary>
    [JsonIgnore]
    public string OutputText => ContentPart.TextOf(Output);
}

public sealed record ApprovalInfo : AtifExtensible
{
    /// <summary>"approved", "rejected" or "timeout".</summary>
    public string? Decision { get; set; }
    /// <summary>"user", "agent" or "policy".</summary>
    public string? Authority { get; set; }
    public string? Reason { get; set; }
    public string? Reviewer { get; set; }
    public Timestamp? DecisionTime { get; set; }
}
