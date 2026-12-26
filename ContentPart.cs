using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>
/// One part of a step's content or an action's output, with exactly one payload: <see cref="Text"/>,
/// <see cref="Reasoning"/>, <see cref="Data"/>, <see cref="Source"/> (an image, audio, video or document) or
/// <see cref="ActionId"/>, which marks where in a step an action was called.
/// </summary>
public sealed record ContentPart : AtifExtensible
{
    /// <summary>"text", "reasoning", "data", "image", "audio", "video", "document" or "action". An event may leave it out.</summary>
    public string? Type { get; set; }
    public string? Text { get; set; }
    public ReasoningContent? Reasoning { get; set; }
    public JsonObject? Data { get; set; }
    public MediaSource? Source { get; set; }
    public string? ActionId { get; set; }
    public Dictionary<string, FieldModification>? ModifiedFields { get; set; }

    public static ContentPart OfText(string text) => new() { Type = "text", Text = text };

    internal static string TextOf(List<ContentPart>? parts) =>
        parts is null ? "" : string.Concat(parts.Where(p => p.Text is not null).Select(p => p.Text));
}

public sealed record ReasoningContent : AtifObject
{
    public string? Text { get; set; }
    public bool? Summarized { get; set; }
    public string? Signature { get; set; }
}
