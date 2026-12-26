namespace Atif.Net;

/// <summary>Where actions ran. A trajectory with several names each; an action says which by <c>environment_name</c>.</summary>
public sealed record EnvironmentDefinition : AtifExtensible
{
    public string? Name { get; set; }
    public string? Os { get; set; }
    public string? OsVersion { get; set; }
    public string? Arch { get; set; }
    public string? Cwd { get; set; }
    public string? Shell { get; set; }
    public string? Identifier { get; set; }
    public SandboxMetadata? Sandbox { get; set; }
    public VcsMetadata? Vcs { get; set; }
}

public sealed record SandboxMetadata : AtifExtensible
{
    public string? Type { get; set; }
    public string? Image { get; set; }
    public bool? NetworkRestricted { get; set; }
    public bool? FilesystemRestricted { get; set; }
    public List<string>? WritableRoots { get; set; }
    public string? ApprovalMode { get; set; }
}

public sealed record VcsMetadata : AtifExtensible
{
    public string? System { get; set; }
    public string? RepoUri { get; set; }
    public string? RootDir { get; set; }
    public string? Branch { get; set; }
    public string? Commit { get; set; }
    public bool? Dirty { get; set; }
    public BlobReference? Diff { get; set; }
}
