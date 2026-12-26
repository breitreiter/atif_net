using System.Text.Json;
using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>A step of an ATIF v1.x trajectory: one message, the tools it called and what they returned.</summary>
public sealed record V1Step : AtifObject
{
    public int StepId { get; set; }
    /// <summary>ISO 8601, as written. v1 did not ask for an offset.</summary>
    public string? Timestamp { get; set; }
    /// <summary>"system", "user" or "agent".</summary>
    public string? Source { get; set; }
    public string? ModelName { get; set; }
    /// <summary>A word ("high") or a number.</summary>
    public JsonElement? ReasoningEffort { get; set; }
    public V1Content? Message { get; set; }
    public string? ReasoningContent { get; set; }
    public List<V1ToolCall>? ToolCalls { get; set; }
    public V1Observation? Observation { get; set; }
    public V1Metrics? Metrics { get; set; }
    public bool? IsCopiedContext { get; set; }
    /// <summary>v1.7. Absent means one for an agent step.</summary>
    public int? LlmCallCount { get; set; }
    public JsonObject? Extra { get; set; }
}

public sealed record V1ToolCall : AtifObject
{
    public string? ToolCallId { get; set; }
    public string? FunctionName { get; set; }
    public JsonObject? Arguments { get; set; }
    public JsonObject? Extra { get; set; }
}

public sealed record V1Observation : AtifObject
{
    public List<V1ObservationResult>? Results { get; set; }
}

public sealed record V1ObservationResult : AtifObject
{
    /// <summary>The tool call this answers. Null for something the harness put in on its own.</summary>
    public string? SourceCallId { get; set; }
    public V1Content? Content { get; set; }
    public List<V1SubagentTrajectoryRef>? SubagentTrajectoryRef { get; set; }
    public JsonObject? Extra { get; set; }
}

/// <summary>Where a subagent's trajectory is: embedded in this document by id (v1.7), or in a file by path.</summary>
public sealed record V1SubagentTrajectoryRef : AtifObject
{
    public string? TrajectoryId { get; set; }
    public string? SessionId { get; set; }
    public string? TrajectoryPath { get; set; }
    public JsonObject? Extra { get; set; }
}

public sealed record V1Metrics : AtifObject
{
    public long? PromptTokens { get; set; }
    public long? CompletionTokens { get; set; }
    public long? CachedTokens { get; set; }
    public double? CostUsd { get; set; }
    public List<long>? PromptTokenIds { get; set; }
    public List<long>? CompletionTokenIds { get; set; }
    public List<double>? Logprobs { get; set; }
    public JsonObject? Extra { get; set; }
}
