using System.Text.Json;

namespace Atif.Net;

/// <summary>A trajectory with the steps that belong to it: the shape the spec's Appendix B gives an SDK to hold in memory.</summary>
public sealed record TrajectoryWithSteps
{
    public string? SessionId { get; set; }
    public required string TrajectoryId { get; set; }
    public required Trajectory Trajectory { get; set; }
    public List<Step> Steps { get; set; } = [];

    /// <summary>Fields on the trajectory's record, beside its ids and <c>trajectory</c>, that this version does not know. Written back.</summary>
    public Dictionary<string, JsonElement>? EnvelopeUnknownFields { get; set; }
}

/// <summary>A whole trajectories document (.atif.jsonl) in memory.</summary>
public sealed class AtifTrajectoriesDocument
{
    public required DocumentMeta Meta { get; set; }

    /// <summary>Fields on the header's record, beside <c>meta</c>, that this version does not know. Written back.</summary>
    public Dictionary<string, JsonElement>? MetaEnvelopeUnknownFields { get; set; }

    public List<SessionRecord> Sessions { get; set; } = [];
    public List<TrajectoryWithSteps> Trajectories { get; set; } = [];
    public List<ExtensionRecord> Extensions { get; set; } = [];
    /// <summary>What the reader recovered from while loading.</summary>
    public IReadOnlyList<Finding> Findings { get; internal set; } = [];

    public TrajectoryWithSteps? Find(string trajectoryId) => Trajectories.FirstOrDefault(t => t.TrajectoryId == trajectoryId);

    /// <summary>The trajectories with no parent in this document.</summary>
    public IEnumerable<TrajectoryWithSteps> Roots => Trajectories.Where(t => t.Trajectory.ParentTrajectoryId is not { } parent || Find(parent) is null);

    public IEnumerable<TrajectoryWithSteps> ChildrenOf(string trajectoryId) => Trajectories.Where(t => t.Trajectory.ParentTrajectoryId == trajectoryId);

    /// <summary>
    /// Every step a trajectory has: its own, and for one written without its parent's leading steps
    /// (<c>parent_steps_excluded</c>) those steps too, from the parent.
    /// </summary>
    public List<Step> StepsOf(string trajectoryId) => Find(trajectoryId) is { } entry ? new Lineage(this).Steps(entry) : [];

    /// <summary>
    /// Fills what the spec derives from a document's own steps: the types of parts and canonical actions, step
    /// counts, lineage, compaction ranges and the manifest, always; status, start and end times and final metrics
    /// where absent, or from the steps whatever is there when <paramref name="recompute"/> is set. In place.
    /// </summary>
    public AtifTrajectoriesDocument Hydrate(bool recompute = false)
    {
        AtifHydration.Hydrate(this, recompute);
        return this;
    }

    /// <summary>
    /// Reads a trajectories document. An ATIF v1.x trajectory is upgraded on the way in
    /// (<see cref="V1Trajectory.Upgrade"/>), following its references to other files in the same directory. One
    /// with neither a trajectory_id nor a session_id, which v1.7 allows and v2 does not, is given its file's name.
    /// </summary>
    public static AtifTrajectoriesDocument Load(string path)
    {
        using var stream = AtifReader.OpenShared(path);
        return Load(stream, V1UpgradeOptions.FilesIn(Path.GetDirectoryName(Path.GetFullPath(path))!), Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>
    /// Reads a trajectories document. An ATIF v1.x trajectory is upgraded on the way in; its references to other
    /// files are left as references, and one with no id of its own is called "trajectory".
    /// </summary>
    public static AtifTrajectoriesDocument Load(Stream stream) => Load(stream, null, "trajectory");

    static AtifTrajectoriesDocument Load(Stream stream, Func<string, V1Trajectory?>? resolver, string nameIfNone)
    {
        using var reader = new AtifReader(stream, leaveOpen: true);
        if (reader.Format == AtifFormat.V1)
        {
            var v1 = V1Trajectory.Parse(reader.RestOfText());
            var nameless = v1 is { TrajectoryId: null or "", SessionId: null or "" };
            var upgraded = v1.Upgrade(new() { Resolver = resolver, TrajectoryId = nameless ? nameIfNone : null });
            if (nameless)
                upgraded.Findings = [new("reader-assumed-trajectory-id", Severity.Info, $"The v1 trajectory has neither a trajectory_id nor a session_id. It was given the id '{nameIfNone}'."), .. upgraded.Findings];
            return upgraded;
        }
        if (reader.Format == AtifFormat.V2Events)
            throw new AtifFormatException("invalid-record-type", "This is an events document. Load it with AtifEventsDocument; consolidating events into trajectories is not in Atif.Net yet.");

        var document = new AtifTrajectoriesDocument { Meta = reader.Meta, MetaEnvelopeUnknownFields = reader.MetaEnvelopeUnknownFields };
        var byId = new Dictionary<string, TrajectoryWithSteps>();
        foreach (var record in reader.Records())
        {
            switch (record)
            {
                case SessionRecord session: document.Sessions.Add(session); break;
                case ExtensionRecord extension: document.Extensions.Add(extension); break;
                case TrajectoryRecord { TrajectoryId: { } id, Trajectory: { } trajectory } t:
                    if (!byId.TryAdd(id, new() { SessionId = t.SessionId, TrajectoryId = id, Trajectory = trajectory, EnvelopeUnknownFields = t.UnknownFields }))
                        throw new AtifFormatException("duplicate-record-id", $"Two trajectory records have the id '{id}'.");
                    document.Trajectories.Add(byId[id]);
                    break;
                case StepRecord { TrajectoryId: { } id } s:
                    if (!byId.TryGetValue(id, out var owner))
                        throw new AtifFormatException("step-before-trajectory", $"A step of trajectory '{id}' comes before that trajectory's record.");
                    s.Step.EnvelopeUnknownFields = s.UnknownFields;
                    owner.Steps.Add(s.Step);
                    break;
                case TrajectoryRecord or StepRecord:
                    throw new AtifFormatException("invalid-envelope-id", $"A {record.Type} record has no trajectory_id, or no {record.Type}.");
                case EventRecord:
                    throw new AtifFormatException("invalid-record-type", "An event record in a trajectories document.");
            }
        }
        document.Findings = reader.Findings;
        return document;
    }

    /// <summary>The records in the order the spec asks: the header, sessions, then each trajectory and its steps.</summary>
    public IEnumerable<AtifRecord> Records()
    {
        yield return new MetaRecord { Meta = Meta, UnknownFields = MetaEnvelopeUnknownFields };
        foreach (var session in Sessions) yield return session;
        foreach (var t in Trajectories)
        {
            yield return new TrajectoryRecord { SessionId = t.SessionId, TrajectoryId = t.TrajectoryId, Trajectory = t.Trajectory, UnknownFields = t.EnvelopeUnknownFields };
            foreach (var step in t.Steps)
                yield return new StepRecord { SessionId = t.SessionId, TrajectoryId = t.TrajectoryId, Step = step, UnknownFields = step.EnvelopeUnknownFields };
        }
        foreach (var extension in Extensions) yield return extension;
    }

    public void Save(string path)
    {
        using var writer = AtifWriter.Create(path);
        writer.Write(Records());
    }

    public void Save(Stream stream)
    {
        using var writer = new AtifWriter(stream, leaveOpen: true);
        writer.Write(Records());
    }
}

/// <summary>A whole events document (.atif-e.jsonl) in memory.</summary>
public sealed class AtifEventsDocument
{
    public required DocumentMeta Meta { get; set; }

    /// <summary>Fields on the header's record, beside <c>meta</c>, that this version does not know.</summary>
    public Dictionary<string, JsonElement>? MetaEnvelopeUnknownFields { get; set; }

    public List<EventRecord> Events { get; set; } = [];
    public List<ExtensionRecord> Extensions { get; set; } = [];
    public IReadOnlyList<Finding> Findings { get; private set; } = [];

    public static AtifEventsDocument Load(string path)
    {
        using var stream = AtifReader.OpenShared(path);
        return Load(stream);
    }

    public static AtifEventsDocument Load(Stream stream)
    {
        using var reader = new AtifReader(stream, leaveOpen: true);
        if (reader.Format == AtifFormat.V2Trajectories)
            throw new AtifFormatException("invalid-record-type", "This is a trajectories document. Load it with AtifTrajectoriesDocument.");

        var document = new AtifEventsDocument { Meta = reader.Meta, MetaEnvelopeUnknownFields = reader.MetaEnvelopeUnknownFields };
        foreach (var record in reader.Records())
        {
            switch (record)
            {
                case EventRecord e: document.Events.Add(e); break;
                case ExtensionRecord extension: document.Extensions.Add(extension); break;
                default: throw new AtifFormatException("invalid-record-type", $"A {record.Type} record in an events document.");
            }
        }
        document.Findings = reader.Findings;
        return document;
    }
}
