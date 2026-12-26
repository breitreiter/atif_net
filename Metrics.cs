namespace Atif.Net;

/// <summary>
/// Token accounting is inclusive: <see cref="InputTokens"/> includes cache reads and writes, and
/// <see cref="OutputTokens"/> includes reasoning.
/// </summary>
public sealed record StepMetrics : AtifExtensible
{
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? CacheReadTokens { get; set; }
    public long? CacheWriteTokens { get; set; }
    public long? ReasoningTokens { get; set; }
    public double? CostUsd { get; set; }
    public string? CostSource { get; set; }
    public int? RetryCount { get; set; }
    public double? TimeToFirstTokenMs { get; set; }
    public double? DurationMs { get; set; }
    public string? ResponseId { get; set; }
    public List<long>? PromptTokenIds { get; set; }
    public List<long>? CompletionTokenIds { get; set; }
    public List<double>? Logprobs { get; set; }
    public List<GranularTokenUsage>? Granular { get; set; }
}

public sealed record FinalMetrics : AtifExtensible
{
    public long? TotalInputTokens { get; set; }
    public long? TotalOutputTokens { get; set; }
    public long? TotalCacheReadTokens { get; set; }
    public long? TotalCacheWriteTokens { get; set; }
    public long? TotalReasoningTokens { get; set; }
    public double? TotalCostUsd { get; set; }
    public string? CostSource { get; set; }
    public int? TotalSteps { get; set; }
    public int? TotalLlmCalls { get; set; }
    public double? TotalDurationMs { get; set; }
    public List<GranularTokenUsage>? Granular { get; set; }
}

/// <summary>Usage for one model and modality, where a step or a total splits by them.</summary>
public sealed record GranularTokenUsage : AtifObject
{
    public string? ModelName { get; set; }
    public string? Modality { get; set; }
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? CacheReadTokens { get; set; }
    public long? CacheWriteTokens { get; set; }
    public long? ReasoningTokens { get; set; }
    public double? CostUsd { get; set; }
}
