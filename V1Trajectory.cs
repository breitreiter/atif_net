using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Atif.Net;

/// <summary>
/// An ATIF v1.0–v1.8 trajectory: one JSON document, usually trajectory.json. Read here as it is written;
/// <see cref="Upgrade"/> makes the v2 document of it.
/// </summary>
public sealed partial record V1Trajectory : AtifObject
{
    public string? SchemaVersion { get; set; }
    public string? SessionId { get; set; }
    public string? TrajectoryId { get; set; }
    public V1Agent? Agent { get; set; }
    public List<V1Step>? Steps { get; set; }
    public string? Notes { get; set; }
    public V1FinalMetrics? FinalMetrics { get; set; }
    /// <summary>The file this trajectory goes on in, when the harness cut it at a context reset.</summary>
    public string? ContinuedTrajectoryRef { get; set; }
    public JsonObject? Extra { get; set; }
    /// <summary>v1.7: subagents' trajectories, held inside their parent's.</summary>
    public List<V1Trajectory>? SubagentTrajectories { get; set; }

    public static V1Trajectory Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public static V1Trajectory Load(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        return Parse(reader.ReadToEnd());
    }

    public static V1Trajectory Parse(string json)
    {
        JsonDocument parsed;
        try { parsed = JsonDocument.Parse(json.TrimStart('\uFEFF')); }
        catch (JsonException e) { throw new AtifFormatException("invalid-json", $"Not JSON: {e.Message}", inner: e); }

        V1Trajectory? trajectory;
        using (parsed)
        {
            if (AtifJson.NullItem(parsed.RootElement, OpaqueKeys) is { } where)
                throw new AtifFormatException("v1-invalid-trajectory", $"Not an ATIF v1 trajectory: a null in the list at {where}.");
            try { trajectory = parsed.Deserialize(AtifJsonContext.Shared.V1Trajectory); }
            catch (JsonException e) { throw new AtifFormatException("v1-invalid-trajectory", $"Not an ATIF v1 trajectory, at {e.Path}: {e.Message}", inner: e); }
        }
        if (trajectory is null) throw new AtifFormatException("invalid-document-framing", "The document is null.");
        Check(trajectory, "the trajectory");
        return trajectory;
    }

    public void Save(string path)
    {
        using var stream = File.Create(path);
        Save(stream);
    }

    public void Save(Stream stream)
    {
        using var writer = new Utf8JsonWriter(stream, new() { Indented = true, Encoder = AtifJson.Encoder });
        JsonSerializer.Serialize(writer, this, AtifJsonContext.Shared.V1Trajectory);
    }

    /// <summary>
    /// The ATIF v2.0 trajectories document of this trajectory, as the spec's v1 migration reference has it: each
    /// tool call joined to its result as one action, embedded subagents as trajectories of their own, a chain of
    /// continuation files as one trajectory, and whatever v2 has no field for kept under the
    /// <c>com.harborframework.v1</c> extension. What could not be carried over cleanly is in the document's findings.
    /// </summary>
    public AtifTrajectoriesDocument Upgrade(V1UpgradeOptions? options = null) => new V1Upgrade(options ?? new()).Run(this);

    // v1's fields that hold the harness's own JSON.
    static readonly HashSet<string> OpaqueKeys = ["extra", "arguments", "tool_definitions"];

    // Only what the upgrade cannot do without. This is not a v1 validator.
    static void Check(V1Trajectory trajectory, string where)
    {
        if (trajectory.SchemaVersion is not { } version || !Version().IsMatch(version))
            throw new AtifFormatException("v1-invalid-schema-version", $"schema_version of {where} is {(trajectory.SchemaVersion is null ? "missing" : $"'{trajectory.SchemaVersion}'")}; ATIF-v1.0 to ATIF-v1.8 are read here.");
        if (trajectory.Agent is null) throw new AtifFormatException("v1-invalid-trajectory", $"{where} has no agent.");
        if (trajectory.Steps is null) throw new AtifFormatException("v1-invalid-trajectory", $"{where} has no steps.");
        if (trajectory.Steps.Any(s => s is null || s.Message is null))
            throw new AtifFormatException("v1-invalid-step", $"A step of {where} has no message.");
        foreach (var (sub, i) in (trajectory.SubagentTrajectories ?? []).Select((s, i) => (s, i)))
            Check(sub ?? throw new AtifFormatException("v1-invalid-trajectory", $"subagent_trajectories[{i}] of {where} is null."), $"subagent_trajectories[{i}] of {where}");
    }

    [GeneratedRegex(@"^ATIF-v1\.[0-8]$")]
    private static partial Regex Version();
}

public sealed record V1Agent : AtifObject
{
    public string? Name { get; set; }
    public string? Version { get; set; }
    public string? ModelName { get; set; }
    /// <summary>As the harness had them: OpenAI function definitions, usually.</summary>
    public List<JsonObject>? ToolDefinitions { get; set; }
    public JsonObject? Extra { get; set; }
}

public sealed record V1FinalMetrics : AtifObject
{
    public long? TotalPromptTokens { get; set; }
    public long? TotalCompletionTokens { get; set; }
    public long? TotalCachedTokens { get; set; }
    public double? TotalCostUsd { get; set; }
    public int? TotalSteps { get; set; }
    public JsonObject? Extra { get; set; }
}

/// <summary>What <see cref="V1Trajectory.Upgrade"/> may be told.</summary>
public sealed class V1UpgradeOptions
{
    /// <summary>The id to give the root trajectory. Needed when the v1 document has neither a trajectory_id nor a session_id.</summary>
    public string? TrajectoryId { get; init; }

    /// <summary>The trajectory this one continues, when it is a continuation file read on its own.</summary>
    public string? ParentTrajectoryId { get; init; }

    /// <summary>
    /// Finds another v1 document by the reference this one makes to it (a continued_trajectory_ref, or a subagent's
    /// trajectory_path); null when there is none. Without it such references are left as references, and noted.
    /// </summary>
    public Func<string, V1Trajectory?>? Resolver { get; init; }

    /// <summary>A resolver that reads references as files in one directory, and nowhere outside it.</summary>
    public static Func<string, V1Trajectory?> FilesIn(string directory)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar;
        var loaded = new Dictionary<string, V1Trajectory>();
        return reference =>
        {
            var path = Path.GetFullPath(Path.Combine(root, reference));
            if (!path.StartsWith(root, StringComparison.Ordinal) || !File.Exists(path)) return null;
            // The same file is the same trajectory each time it is asked for: that is how a cycle is seen.
            if (!loaded.TryGetValue(path, out var trajectory)) loaded[path] = trajectory = V1Trajectory.Load(path);
            return trajectory;
        };
    }
}
