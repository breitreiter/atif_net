namespace Atif.Net;

/// <summary>What was done to a field before it was written: cut, redacted, or both.</summary>
public sealed record FieldModification : AtifExtensible
{
    public TruncationInfo? Truncation { get; set; }
    public List<RedactionInfo>? Redactions { get; set; }
}

public sealed record TruncationInfo : AtifExtensible
{
    public long? OriginalBytes { get; set; }
    /// <summary>"head", "tail" or "head_tail".</summary>
    public string? Strategy { get; set; }
    /// <summary>Where the whole of it is.</summary>
    public BlobReference? Blob { get; set; }
}

public sealed record RedactionInfo : AtifExtensible
{
    public string? Strategy { get; set; }
    public string? Reason { get; set; }
    public string? Code { get; set; }
    public int? Count { get; set; }
}

/// <summary>Content held outside the document, by <see cref="Digest"/> (urn:sha256:…), <see cref="Uri"/>, or both.</summary>
public sealed record BlobReference : AtifObject
{
    public string? Digest { get; set; }
    public string? Uri { get; set; }
    public string? MediaType { get; set; }
    public long? SizeBytes { get; set; }
    public string? Filename { get; set; }
}

public sealed record MediaSource : AtifObject
{
    public string? Digest { get; set; }
    public string? Uri { get; set; }
    public string? MediaType { get; set; }
    public long? SizeBytes { get; set; }
    public string? Filename { get; set; }
    public double? DurationSec { get; set; }
}
