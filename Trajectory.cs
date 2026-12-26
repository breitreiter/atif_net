namespace Atif.Net;

/// <summary>
/// One linear path of steps. In a trajectories document every field the spec derives is present; in an event's
/// trajectory patch only what that event says.
/// </summary>
public sealed record Trajectory : AtifExtensible
{
    public string? ParentTrajectoryId { get; set; }
    /// <summary>Open vocabulary: subagent, fork, rewind, retry, candidate, compaction, continuation, other.</summary>
    public string? ParentReason { get; set; }
    public string? ParentEventId { get; set; }
    public string? ParentActionId { get; set; }
    public int? ParentStepId { get; set; }
    public bool? ParentStepsExcluded { get; set; }
    public List<string>? AncestorTrajectoryIds { get; set; }
    public List<string>? ChildTrajectoryIds { get; set; }
    public int? TrajectoryDepth { get; set; }
    public string? Version { get; set; }
    public string? Title { get; set; }
    public Principal? Principal { get; set; }
    /// <summary>Open vocabulary: running, completed, failed, cancelled, max_steps, context_limit.</summary>
    public string? Status { get; set; }
    public ErrorInfo? Error { get; set; }
    public Timestamp? StartTime { get; set; }
    public Timestamp? EndTime { get; set; }
    public AgentMetadata? Agent { get; set; }
    public List<EnvironmentDefinition>? Environments { get; set; }
    public int? StepCount { get; set; }
    public int? FirstStepId { get; set; }
    public FinalMetrics? FinalMetrics { get; set; }
    public List<string>? Tags { get; set; }
    public string? Notes { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }
}
