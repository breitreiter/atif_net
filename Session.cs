namespace Atif.Net;

public sealed record Session : AtifExtensible
{
    public string? Title { get; set; }
    public Principal? Principal { get; set; }
    public Timestamp? StartTime { get; set; }
    public Timestamp? EndTime { get; set; }
    public FinalMetrics? FinalMetrics { get; set; }
    public List<string>? Tags { get; set; }
}

public sealed record Principal : AtifExtensible
{
    public string? Identifier { get; set; }
}

public sealed record ErrorInfo : AtifExtensible
{
    public string? Code { get; set; }
    public string? Message { get; set; }
}
