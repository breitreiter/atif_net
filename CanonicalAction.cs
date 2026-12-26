using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>
/// What kind of thing an action was, in terms every agent shares. <see cref="Type"/> names the one member that is
/// set. It sits beside the raw call and never replaces it: a producer may leave it thin or empty.
/// </summary>
public sealed record CanonicalAction : AtifExtensible
{
    public string? Type { get; set; }
    public string? Reason { get; set; }
    /// <summary>Which MCP server and tool the call went to, whatever its type.</summary>
    public CanonicalMcpProvenance? Mcp { get; set; }
    public CanonicalMulti? Multi { get; set; }
    public CanonicalSubagent? Subagent { get; set; }
    public CanonicalMessageSend? MessageSend { get; set; }
    public CanonicalMessageRead? MessageRead { get; set; }
    public CanonicalElicitation? Elicitation { get; set; }
    public CanonicalTimer? Timer { get; set; }
    public CanonicalSyntheticContext? SyntheticContext { get; set; }
    public CanonicalTaskStatus? TaskStatus { get; set; }
    public CanonicalTaskList? TaskList { get; set; }
    public CanonicalTaskStop? TaskStop { get; set; }
    public CanonicalShellCommand? ShellCommand { get; set; }
    public CanonicalShellSendInput? ShellSendInput { get; set; }
    public CanonicalScriptExec? ScriptExec { get; set; }
    public CanonicalFileRead? FileRead { get; set; }
    public CanonicalFileWrite? FileWrite { get; set; }
    public CanonicalFileSearch? FileSearch { get; set; }
    public CanonicalFileList? FileList { get; set; }
    public CanonicalFileMove? FileMove { get; set; }
    public CanonicalFileDelete? FileDelete { get; set; }
    public CanonicalSearch? Search { get; set; }
    public CanonicalWebFetch? WebFetch { get; set; }
    public CanonicalSkillActivate? SkillActivate { get; set; }
    public CanonicalSkillReference? SkillReference { get; set; }
    public CanonicalSkillScript? SkillScript { get; set; }
    public CanonicalGenerateMedia? GenerateMedia { get; set; }
    public CanonicalExtension? Extension { get; set; }
    public CanonicalResourceDiscovery? ResourceDiscovery { get; set; }
}

public sealed record CanonicalMcpProvenance : AtifObject
{
    public string? ServerName { get; set; }
    public string? ServerIdentifier { get; set; }
    public string? ToolName { get; set; }
}

public sealed record MessageParticipant : AtifObject
{
    public string? Name { get; set; }
    public string? TrajectoryId { get; set; }
    public string? Identifier { get; set; }
}

public sealed record CanonicalMulti : AtifObject
{
    public List<CanonicalAction>? Actions { get; set; }
}

public sealed record CanonicalSubagent : AtifObject
{
    /// <summary>The child trajectory this call started.</summary>
    public string? TrajectoryId { get; set; }
    public string? Uri { get; set; }
    public string? AgentName { get; set; }
    public string? AgentIdentifier { get; set; }
    public string? Prompt { get; set; }
    public FinalMetrics? Usage { get; set; }
}

public sealed record CanonicalMessageSend : AtifObject
{
    public MessageParticipant? Sender { get; set; }
    public List<MessageParticipant>? Recipients { get; set; }
    public bool? Broadcast { get; set; }
    public string? TaskId { get; set; }
    public string? ChannelId { get; set; }
    public string? ThreadId { get; set; }
    public string? MessageId { get; set; }
    public string? Message { get; set; }
}

public sealed record CanonicalMessageRead : AtifObject
{
    public string? ChannelId { get; set; }
    public string? ThreadId { get; set; }
    public List<string>? MessageIds { get; set; }
    public List<MessageParticipant>? Senders { get; set; }
    public bool? Wait { get; set; }
}

public sealed record CanonicalElicitation : AtifObject
{
    public string? Question { get; set; }
    public List<string>? Choices { get; set; }
    public JsonObject? RequestedSchema { get; set; }
}

public sealed record CanonicalTimer : AtifObject
{
    public double? DurationSec { get; set; }
    public string? CronExpression { get; set; }
    public Timestamp? ExpireTime { get; set; }
    public string? Prompt { get; set; }
}

public sealed record CanonicalSyntheticContext : AtifObject
{
    /// <summary>"system", "environment" or "event".</summary>
    public string? Source { get; set; }
}

public sealed record CanonicalTaskStatus : AtifObject
{
    public string? TaskId { get; set; }
    public bool? Wait { get; set; }
    public double? WaitTimeoutSec { get; set; }
}

public sealed record CanonicalTaskList : AtifObject
{
    public string? TaskType { get; set; }
    public bool? IncludeCompleted { get; set; }
}

public sealed record CanonicalTaskStop : AtifObject
{
    public string? TaskId { get; set; }
    public string? Signal { get; set; }
    public string? Reason { get; set; }
}

public sealed record CanonicalShellCommand : AtifObject
{
    public string? TaskId { get; set; }
    public string? Cwd { get; set; }
    public string? Command { get; set; }
    public int? ExitCode { get; set; }
    public double? TimeoutSec { get; set; }
}

public sealed record CanonicalShellSendInput : AtifObject
{
    public string? TaskId { get; set; }
    public string? Input { get; set; }
}

public sealed record CanonicalScriptExec : AtifObject
{
    public string? Pid { get; set; }
    public string? Language { get; set; }
    public string? Path { get; set; }
    public string? Source { get; set; }
    public List<string>? Arguments { get; set; }
    public int? ExitCode { get; set; }
}

public sealed record CanonicalFileRead : AtifObject
{
    public string? Scope { get; set; }
    public string? Path { get; set; }
    public int? LineStart { get; set; }
    public int? LineEnd { get; set; }
    public string? Digest { get; set; }
}

public sealed record CanonicalFileWrite : AtifObject
{
    public string? Scope { get; set; }
    public string? Path { get; set; }
    /// <summary>"create", "edit" or "append".</summary>
    public string? Operation { get; set; }
    public string? Diff { get; set; }
    public int? LinesAdded { get; set; }
    public int? LinesDeleted { get; set; }
    public string? BeforeDigest { get; set; }
    public string? AfterDigest { get; set; }
}

public sealed record CanonicalFileSearch : AtifObject
{
    public string? Scope { get; set; }
    public string? Query { get; set; }
    public string? Directory { get; set; }
    public List<string>? FileExtensions { get; set; }
}

public sealed record CanonicalFileList : AtifObject
{
    public string? Scope { get; set; }
    public string? Directory { get; set; }
    public string? GlobPattern { get; set; }
    public bool? Recurse { get; set; }
}

public sealed record CanonicalFileMove : AtifObject
{
    public string? Scope { get; set; }
    public string? Source { get; set; }
    public string? Destination { get; set; }
}

public sealed record CanonicalFileDelete : AtifObject
{
    public string? Scope { get; set; }
    public string? Path { get; set; }
    public bool? Recurse { get; set; }
    public string? BeforeDigest { get; set; }
}

public sealed record CanonicalSearch : AtifObject
{
    public string? Query { get; set; }
    public string? Source { get; set; }
}

public sealed record CanonicalWebFetch : AtifObject
{
    public string? Method { get; set; }
    public string? Url { get; set; }
    public JsonObject? Headers { get; set; }
    public string? RequestBody { get; set; }
    public int? ResponseStatus { get; set; }
}

public sealed record CanonicalSkillActivate : AtifObject
{
    public string? SkillName { get; set; }
    public string? SkillIdentifier { get; set; }
    public string? Prompt { get; set; }
}

public sealed record CanonicalSkillReference : AtifObject
{
    public string? SkillName { get; set; }
    public string? SkillIdentifier { get; set; }
    public string? Path { get; set; }
}

public sealed record CanonicalSkillScript : AtifObject
{
    public string? SkillName { get; set; }
    public string? SkillIdentifier { get; set; }
    public string? ScriptName { get; set; }
    public List<string>? Arguments { get; set; }
    public string? Cwd { get; set; }
}

public sealed record CanonicalGenerateMedia : AtifObject
{
    public string? Modality { get; set; }
    public string? Prompt { get; set; }
    public ModelMetadata? Model { get; set; }
    public int? CandidateCount { get; set; }
}

public sealed record CanonicalExtension : AtifObject
{
    public string? Namespace { get; set; }
    public JsonObject? Data { get; set; }
}

public sealed record CanonicalResourceDiscovery : AtifObject
{
    public string? Query { get; set; }
    public List<string>? Types { get; set; }
}
