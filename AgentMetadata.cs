using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>Who did the work, and what it was given: its model, its instructions and its catalogues of tools.</summary>
public sealed record AgentMetadata : AtifExtensible
{
    public string? Name { get; set; }
    public string? Version { get; set; }
    public string? Role { get; set; }
    public string? Identifier { get; set; }
    public ModelMetadata? Model { get; set; }
    public string? SystemInstructions { get; set; }
    public List<SkillDefinition>? Skills { get; set; }
    public List<McpServerDefinition>? McpServers { get; set; }
    public List<SubagentDefinition>? Subagents { get; set; }
    public List<ToolDefinition>? Tools { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }
}

public sealed record ModelMetadata : AtifExtensible
{
    public string? Name { get; set; }
    public string? Provider { get; set; }
    public string? Version { get; set; }
    public string? ReasoningEffort { get; set; }
    public double? ReasoningBudget { get; set; }
    public long? ContextWindowTokens { get; set; }
    public List<string>? SupportedModalities { get; set; }
    public JsonObject? Parameters { get; set; }
    public string? Identifier { get; set; }
}

public sealed record ToolDefinition : AtifExtensible
{
    public string? Name { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public JsonObject? InputSchema { get; set; }
    public JsonObject? OutputSchema { get; set; }
    public JsonObject? Annotations { get; set; }
    public string? Executor { get; set; }
    public string? McpServer { get; set; }
    public string? Identifier { get; set; }
}

public sealed record SkillDefinition : AtifExtensible
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Version { get; set; }
    public string? Uri { get; set; }
    public string? Identifier { get; set; }
    public string? Type { get; set; }
    public BlobReference? Source { get; set; }
}

public sealed record McpServerDefinition : AtifExtensible
{
    public string? Name { get; set; }
    public string? Transport { get; set; }
    public string? Uri { get; set; }
    public string? Command { get; set; }
    public List<string>? Args { get; set; }
    public string? Version { get; set; }
    public string? Identifier { get; set; }
    public List<string>? Tools { get; set; }
}

public sealed record SubagentDefinition : AtifExtensible
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? ModelName { get; set; }
    public string? SystemInstructions { get; set; }
    public List<string>? AllowedTools { get; set; }
    public string? Identifier { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }
}
