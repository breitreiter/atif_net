namespace Atif.Net;

/// <summary>
/// One line of an events stream: a patch to a session, a trajectory, a step or an action, or a branch that
/// rewinds or retries. Events sharing a <see cref="ResponseId"/> are one step.
/// </summary>
public sealed record TrajectoryEvent : AtifExtensible
{
    public string? EventId { get; set; }
    public EventBranch? Branch { get; set; }
    public long? Seq { get; set; }
    public Timestamp? Timestamp { get; set; }
    public string? ResponseId { get; set; }
    public Session? Session { get; set; }
    public Trajectory? Trajectory { get; set; }
    public Step? Step { get; set; }
    public AtifAction? Action { get; set; }
}

public sealed record EventBranch : AtifObject
{
    /// <summary>The last event kept. Absent: branch from before every event.</summary>
    public string? AfterEventId { get; set; }
    /// <summary>Open vocabulary: rewind, retry.</summary>
    public string? Reason { get; set; }
}
