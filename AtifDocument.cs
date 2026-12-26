namespace Atif.Net;

/// <summary>A trajectory with the steps that belong to it: the shape the spec's Appendix B gives an SDK to hold in memory.</summary>
public sealed record TrajectoryWithSteps
{
    public string? SessionId { get; set; }
    public required string TrajectoryId { get; set; }
    public required Trajectory Trajectory { get; set; }
    public List<Step> Steps { get; set; } = [];
}

/// <summary>A whole trajectories document (.atif.jsonl) in memory.</summary>
public sealed class AtifTrajectoriesDocument
{
    public required DocumentMeta Meta { get; set; }
    public List<SessionRecord> Sessions { get; set; } = [];
    public List<TrajectoryWithSteps> Trajectories { get; set; } = [];
    public List<ExtensionRecord> Extensions { get; set; } = [];
    /// <summary>What the reader recovered from while loading.</summary>
    public IReadOnlyList<Finding> Findings { get; private set; } = [];

    public TrajectoryWithSteps? Find(string trajectoryId) => Trajectories.FirstOrDefault(t => t.TrajectoryId == trajectoryId);

    /// <summary>The trajectories with no parent in this document.</summary>
    public IEnumerable<TrajectoryWithSteps> Roots => Trajectories.Where(t => t.Trajectory.ParentTrajectoryId is not { } parent || Find(parent) is null);

    public IEnumerable<TrajectoryWithSteps> ChildrenOf(string trajectoryId) => Trajectories.Where(t => t.Trajectory.ParentTrajectoryId == trajectoryId);

    public static AtifTrajectoriesDocument Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public static AtifTrajectoriesDocument Load(Stream stream)
    {
        using var reader = new AtifReader(stream, leaveOpen: true);
        if (reader.Format == AtifFormat.V2Events)
            throw new AtifFormatException("invalid-record-type", "This is an events document. Load it with AtifEventsDocument; consolidating events into trajectories is not in Atif.Net yet.");

        var document = new AtifTrajectoriesDocument { Meta = reader.Meta };
        var byId = new Dictionary<string, TrajectoryWithSteps>();
        foreach (var record in reader.Records())
        {
            switch (record)
            {
                case SessionRecord session: document.Sessions.Add(session); break;
                case ExtensionRecord extension: document.Extensions.Add(extension); break;
                case TrajectoryRecord { TrajectoryId: { } id, Trajectory: { } trajectory } t:
                    if (!byId.TryAdd(id, new() { SessionId = t.SessionId, TrajectoryId = id, Trajectory = trajectory }))
                        throw new AtifFormatException("duplicate-record-id", $"Two trajectory records have the id '{id}'.");
                    document.Trajectories.Add(byId[id]);
                    break;
                case StepRecord { TrajectoryId: { } id } s:
                    if (!byId.TryGetValue(id, out var owner))
                        throw new AtifFormatException("step-before-trajectory", $"A step of trajectory '{id}' comes before that trajectory's record.");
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
        yield return new MetaRecord { Meta = Meta };
        foreach (var session in Sessions) yield return session;
        foreach (var t in Trajectories)
        {
            yield return new TrajectoryRecord { SessionId = t.SessionId, TrajectoryId = t.TrajectoryId, Trajectory = t.Trajectory };
            foreach (var step in t.Steps) yield return new StepRecord { SessionId = t.SessionId, TrajectoryId = t.TrajectoryId, Step = step };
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
    public List<EventRecord> Events { get; set; } = [];
    public List<ExtensionRecord> Extensions { get; set; } = [];
    public IReadOnlyList<Finding> Findings { get; private set; } = [];

    public static AtifEventsDocument Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public static AtifEventsDocument Load(Stream stream)
    {
        using var reader = new AtifReader(stream, leaveOpen: true);
        if (reader.Format == AtifFormat.V2Trajectories)
            throw new AtifFormatException("invalid-record-type", "This is a trajectories document. Load it with AtifTrajectoriesDocument.");

        var document = new AtifEventsDocument { Meta = reader.Meta };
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
