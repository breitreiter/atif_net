namespace Atif.Net;

public enum Severity { Info, Warning, Error }

/// <summary>Something a reader noticed and recovered from. <see cref="Rule"/> is a slug from upstream's conformance/rules.json.</summary>
public sealed record Finding(string Rule, Severity Severity, string Message, int? Line = null)
{
    public override string ToString() => Line is { } line ? $"{Severity} {Rule} (line {line}): {Message}" : $"{Severity} {Rule}: {Message}";
}

/// <summary>A document a lenient reader still cannot read. <see cref="Rule"/> is a slug from upstream's conformance/rules.json.</summary>
public sealed class AtifFormatException(string rule, string message, int? line = null, Exception? inner = null)
    : Exception(line is { } n ? $"{message} (line {n})" : message, inner)
{
    public string Rule { get; } = rule;
    public int? Line { get; } = line;
}
