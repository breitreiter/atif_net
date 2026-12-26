using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>
/// The spec's Phase 3: fills the fields a trajectories document derives from its own steps. Structure (types of
/// parts and canonical actions, step counts, lineage, compaction ranges, the manifest) is always worked out again;
/// summaries (status, start and end, final metrics) are filled only where absent, unless recompute is asked for.
/// A step's id is never changed. Follows upstream's reference, sdks/python/src/atif/hydration.py.
/// </summary>
static class AtifHydration
{
    const string V1 = "com.harborframework.v1";
    const int MaxCanonicalDepth = 64;

    static readonly HashSet<string> PartTypes = ["text", "reasoning", "data", "image", "audio", "video", "document", "action"];
    static readonly HashSet<string> FailedStops = ["max_tokens", "errored", "timed_out", "refused"];

    public static void Hydrate(AtifTrajectoriesDocument document, bool recompute)
    {
        var tree = new Lineage(document);
        foreach (var entry in tree.ParentsFirst()) Hydrate(entry, tree, recompute);

        foreach (var record in document.Sessions)
        {
            var session = record.Session ??= new();
            var own = document.Trajectories.Where(t => t.SessionId is not null && t.SessionId == record.SessionId).ToList();
            var start = Earliest(own.Select(t => t.Trajectory.StartTime));
            var end = Latest(own.Select(t => t.Trajectory.EndTime));
            if (start is not null && (recompute || session.StartTime is null)) session.StartTime = start;
            if (end is not null && (recompute || session.EndTime is null)) session.EndTime = end;
            if (recompute || session.FinalMetrics is null)
            {
                // A step copied from a parent is counted where it was made, not again here.
                var native = own.SelectMany(t => t.Steps).Where(s => s.OriginalTrajectoryId is null).ToList();
                if (Totals(native, session.StartTime, session.EndTime) is { } totals) session.FinalMetrics = totals;
            }
        }

        document.Meta.Manifest = Manifest(document);
    }

    static void Hydrate(TrajectoryWithSteps entry, Lineage tree, bool recompute)
    {
        var (trajectory, steps, id) = (entry.Trajectory, entry.Steps, entry.TrajectoryId);

        foreach (var step in steps)
        {
            Type(step.Content);
            foreach (var action in step.Actions ?? [])
            {
                Type(action.Output);
                if (action.Canonical is { } canonical) Type(canonical);
            }
        }

        trajectory.StepCount = steps.Count;
        trajectory.FirstStepId = steps.Count > 0 ? steps[0].StepId : null;

        var parent = trajectory.ParentTrajectoryId;
        if (!tree.Cyclic(id))
        {
            if (tree.AncestorsOf(id) is { } ancestors && (parent is null || tree.Has(parent)))
            {
                trajectory.AncestorTrajectoryIds = ancestors;
                trajectory.TrajectoryDepth = ancestors.Count;
            }
            if (parent is not null && tree.Has(parent) && tree.StepOf(parent, trajectory.ParentEventId, trajectory.ParentActionId) is { } at)
                trajectory.ParentStepId = at;

            var children = tree.ChildrenOf(id).Where(c => c.TrajectoryId != id && !tree.Cyclic(c.TrajectoryId))
                .OrderBy(c => Instant(Start(c, recompute)) is null).ThenBy(c => Instant(Start(c, recompute))).ThenBy(c => tree.Order(c.TrajectoryId))
                .Select(c => c.TrajectoryId);
            // A child this document does not hold is kept, after those it does.
            var elsewhere = (trajectory.ChildTrajectoryIds ?? []).Where(c => c != id && !tree.Has(c)).Distinct();
            List<string> all = [.. children, .. elsewhere];
            trajectory.ChildTrajectoryIds = all.Count > 0 ? all : null;
        }

        CompactionRanges(entry, tree);

        if (recompute || trajectory.Status is null) trajectory.Status = Status(steps);
        if (Earliest(steps.Select(s => s.StartTime)) is { } start && (recompute || trajectory.StartTime is null)) trajectory.StartTime = start;
        if (End(steps) is { } end && (recompute || trajectory.EndTime is null)) trajectory.EndTime = end;
        if ((recompute || trajectory.FinalMetrics is null) && Totals(steps, trajectory.StartTime, trajectory.EndTime) is { } totals)
            trajectory.FinalMetrics = totals;
    }

    // ---- types ----

    static void Type(List<ContentPart>? parts)
    {
        foreach (var part in parts ?? [])
        {
            if (part.Type is { Length: > 0 } current && !PartTypes.Contains(current)) continue;
            var payloads = (part.Text is not null ? 1 : 0) + (part.Reasoning is not null ? 1 : 0) + (part.Data is not null ? 1 : 0)
                + (part.Source is not null ? 1 : 0) + (part.ActionId is not null ? 1 : 0);
            if (payloads != 1) continue;

            if (part.ActionId is not null) part.Type = "action";
            else if (part.Text is not null) part.Type = "text";
            else if (part.Reasoning is not null) part.Type = "reasoning";
            else if (part.Data is not null) part.Type = "data";
            // A document may be of any media type, so one that says it is a document stays one.
            else if (part.Type != "document")
            {
                var media = part.Source!.MediaType?.ToLowerInvariant() ?? "";
                part.Type = media.StartsWith("image/") ? "image" : media.StartsWith("audio/") ? "audio" : media.StartsWith("video/") ? "video" : "document";
            }
        }
    }

    static void Type(CanonicalAction root)
    {
        var pending = new Stack<(CanonicalAction Action, int Depth)>([(root, 0)]);
        while (pending.TryPop(out var item))
        {
            var (action, depth) = item;
            if (depth > MaxCanonicalDepth) continue;

            var kinds = action.Kinds().ToList();
            if (action.Type is not { Length: > 0 } current || CanonicalAction.KnownTypes.Contains(current))
            {
                if (kinds.Count == 1) action.Type = kinds[0];
                // Only where the call went is known. A later minor's kind would be among the unknown fields.
                else if (kinds.Count == 0 && action.Mcp is not null && action.UnknownFields is not { Count: > 0 }) action.Type = "mcp_tool";
            }
            foreach (var nested in action.Multi?.Actions ?? []) pending.Push((nested, depth + 1));
        }
    }

    // ---- summaries ----

    static string Status(List<Step> steps) => steps.Count == 0 ? "running" : steps[^1].StopReason switch
    {
        "completed" => "completed",
        "cancelled" => "cancelled",
        "context_limit" => "context_limit",
        { } reason when FailedStops.Contains(reason) => "failed",
        _ => "running",
    };

    static Timestamp? Start(TrajectoryWithSteps entry, bool recompute)
    {
        var derived = Earliest(entry.Steps.Select(s => s.StartTime));
        return recompute ? derived ?? entry.Trajectory.StartTime : entry.Trajectory.StartTime ?? derived;
    }

    static Timestamp? End(List<Step> steps) =>
        Latest(steps.SelectMany(s => new[] { s.StartTime, s.EndTime }.Concat((s.Actions ?? []).SelectMany(a => new[] { a.StartTime, a.EndTime }))));

    // The timestamp is chosen and kept as written; only the choosing reads it as an instant.
    static Timestamp? Earliest(IEnumerable<Timestamp?> times) =>
        times.Where(t => Instant(t) is not null).Select(t => t!.Value).Aggregate((Timestamp?)null, (best, t) => best is null || Instant(t) < Instant(best) ? t : best);

    static Timestamp? Latest(IEnumerable<Timestamp?> times) =>
        times.Where(t => Instant(t) is not null).Select(t => t!.Value).Aggregate((Timestamp?)null, (best, t) => best is null || Instant(t) > Instant(best) ? t : best);

    static DateTimeOffset? Instant(Timestamp? time) => time is { } t && t.TryGetValue(out var value) ? value : null;

    /// <summary>The model calls a step itself made, apart from those inside its actions.</summary>
    static int OwnCalls(Step step)
    {
        if (step.Extensions?[V1] is JsonObject v1 && v1["llm_call_count"] is JsonValue count && count.GetValueKind() == System.Text.Json.JsonValueKind.Number
            && count.TryGetValue<int>(out var said) && said >= 0) return said;
        if (step.Metrics is not null) return 1;
        if (step.Source != "agent") return 0;
        return (step.Content ?? []).Any(p => p.Type != "action" && p.ActionId is null) || step.StopReason is not null ? 1 : 0;
    }

    /// <summary>Totals over steps and the metrics inside their actions. Null when nothing among them carries metrics.</summary>
    static FinalMetrics? Totals(List<Step> steps, Timestamp? start, Timestamp? end)
    {
        var metrics = new List<StepMetrics>();
        var unmetered = false;
        var calls = 0;
        foreach (var step in steps)
        {
            var own = OwnCalls(step);
            if (step.Metrics is not null) metrics.Add(step.Metrics);
            else if (own > 0) unmetered = true;
            var inside = (step.Actions ?? []).Where(a => a.Metrics is not null).Select(a => a.Metrics!).ToList();
            metrics.AddRange(inside);
            calls += own + inside.Count;
        }
        if (metrics.Count == 0) return null;

        var totals = new FinalMetrics
        {
            TotalSteps = steps.Count,
            TotalLlmCalls = calls,
            TotalInputTokens = Sum(metrics.Select(m => m.InputTokens)),
            TotalOutputTokens = Sum(metrics.Select(m => m.OutputTokens)),
            TotalCacheReadTokens = Sum(metrics.Select(m => m.CacheReadTokens)),
            TotalCacheWriteTokens = Sum(metrics.Select(m => m.CacheWriteTokens)),
            TotalReasoningTokens = Sum(metrics.Select(m => m.ReasoningTokens)),
        };
        // A cost is a total only when every call in scope has one.
        if (!unmetered && metrics.All(m => m.CostUsd is not null))
        {
            totals.TotalCostUsd = metrics.Aggregate(0.0, (sum, m) => sum + m.CostUsd!.Value);
            if (metrics.Select(m => m.CostSource).Distinct().ToList() is [{ } source]) totals.CostSource = source;
        }
        if (Instant(start) is { } from && Instant(end) is { } to && to >= from) totals.TotalDurationMs = (to - from).TotalMilliseconds;

        var granular = metrics.SelectMany(m => m.Granular ?? []).GroupBy(g => (g.ModelName, g.Modality)).Select(group => new GranularTokenUsage
        {
            ModelName = group.Key.ModelName,
            Modality = group.Key.Modality,
            InputTokens = Sum(group.Select(g => g.InputTokens)),
            OutputTokens = Sum(group.Select(g => g.OutputTokens)),
            CacheReadTokens = Sum(group.Select(g => g.CacheReadTokens)),
            CacheWriteTokens = Sum(group.Select(g => g.CacheWriteTokens)),
            ReasoningTokens = Sum(group.Select(g => g.ReasoningTokens)),
            CostUsd = group.All(g => g.CostUsd is not null) ? group.Aggregate(0.0, (sum, g) => sum + g.CostUsd!.Value) : null,
        }).ToList();
        if (granular.Count > 0) totals.Granular = granular;
        return totals;
    }

    static long? Sum(IEnumerable<long?> values) => values.Where(v => v is not null).Select(v => v!.Value).ToList() is { Count: > 0 } some ? some.Sum() : null;

    // ---- compaction ----

    static void CompactionRanges(TrajectoryWithSteps entry, Lineage tree)
    {
        if (!entry.Steps.Any(s => s.Compaction is { EventIdStart: not null } or { EventIdEnd: not null })) return;

        var (events, _) = Lineage.Index(entry.Steps);
        var trajectory = entry.Trajectory;
        if (trajectory is { ParentStepsExcluded: true, ParentTrajectoryId: { } parent } && tree.Has(parent) && !tree.Cyclic(parent))
        {
            // What a delta trajectory left out is its parent's: an event there may be where a compaction starts.
            var upTo = entry.Steps.Count > 0 ? entry.Steps[0].StepId - 1 : trajectory.FirstStepId is { } first ? first - 1 : trajectory.ParentStepId ?? 0;
            foreach (var (eventId, step) in tree.Maps(parent).Events.Where(e => e.Value <= upTo)) events.TryAdd(eventId, step);
        }
        foreach (var compaction in entry.Steps.Select(s => s.Compaction).OfType<CompactionInfo>())
        {
            if (compaction.EventIdStart is { } from && events.TryGetValue(from, out var start)) compaction.StepIdStart = start;
            if (compaction.EventIdEnd is { } to && events.TryGetValue(to, out var end)) compaction.StepIdEnd = end;
        }
    }

    // ---- the manifest ----

    static DocumentManifest? Manifest(AtifTrajectoriesDocument document)
    {
        if (document.Sessions.Count == 0 && document.Trajectories.Count == 0) return null;
        return new()
        {
            Sessions = document.Sessions.Count == 0 ? null : [.. document.Sessions.Select(s => new SessionRecord { SessionId = s.SessionId, Session = s.Session })],
            // A preview: what a reader needs to list the trajectories, and none of the large catalogues.
            Trajectories = document.Trajectories.Count == 0 ? null : [.. document.Trajectories.Select(t => new TrajectoryRecord
            {
                SessionId = t.SessionId,
                TrajectoryId = t.TrajectoryId,
                Trajectory = new()
                {
                    ParentTrajectoryId = t.Trajectory.ParentTrajectoryId,
                    ParentReason = t.Trajectory.ParentReason,
                    ParentStepId = t.Trajectory.ParentStepId,
                    ParentStepsExcluded = t.Trajectory.ParentStepsExcluded,
                    Agent = t.Trajectory.Agent is { } agent && (agent.Name is not null || agent.Model?.Name is not null)
                        ? new() { Name = agent.Name, Model = agent.Model?.Name is { } model ? new() { Name = model } : null }
                        : null,
                    Status = t.Trajectory.Status,
                    StepCount = t.Trajectory.StepCount,
                    FirstStepId = t.Trajectory.FirstStepId,
                    StartTime = t.Trajectory.StartTime,
                    EndTime = t.Trajectory.EndTime,
                },
            })],
        };
    }
}

/// <summary>The parent and child relations among the trajectories of one document, safe against a cycle.</summary>
sealed class Lineage
{
    readonly Dictionary<string, TrajectoryWithSteps> _byId = [];
    readonly Dictionary<string, int> _order = [];
    readonly Dictionary<string, List<TrajectoryWithSteps>> _children = [];
    readonly Dictionary<string, (Dictionary<string, int> Events, Dictionary<string, int> Actions)> _maps = [];
    readonly List<TrajectoryWithSteps> _entries = [];

    public Lineage(AtifTrajectoriesDocument document)
    {
        foreach (var entry in document.Trajectories)
        {
            if (!_byId.TryAdd(entry.TrajectoryId, entry)) continue;
            _order[entry.TrajectoryId] = _entries.Count;
            _entries.Add(entry);
            if (entry.Trajectory.ParentTrajectoryId is { } parent)
            {
                if (!_children.TryGetValue(parent, out var list)) _children[parent] = list = [];
                list.Add(entry);
            }
        }
    }

    public bool Has(string id) => _byId.ContainsKey(id);
    public int Order(string id) => _order.GetValueOrDefault(id);
    public IEnumerable<TrajectoryWithSteps> ChildrenOf(string id) => _children.GetValueOrDefault(id) ?? [];

    /// <summary>Whether following parents from here comes back on itself.</summary>
    public bool Cyclic(string id) => Chain(id).Cyclic;

    /// <summary>Root first, parent last; empty for a root. Null when the chain leaves the document at a trajectory that does not say its own ancestors, or cycles.</summary>
    public List<string>? AncestorsOf(string id)
    {
        var (chain, top, cyclic) = Chain(id);
        if (cyclic || top is null) return null;
        var parent = top.Trajectory.ParentTrajectoryId;
        IEnumerable<string>? outside = parent is null ? [] : top.Trajectory.AncestorTrajectoryIds;
        return outside is null ? null : [.. outside, .. chain.AsEnumerable().Reverse().SkipLast(1)];
    }

    /// <summary>Parents before their children; anything in a cycle last, in the order written.</summary>
    public List<TrajectoryWithSteps> ParentsFirst()
    {
        var ordered = new List<TrajectoryWithSteps>();
        var seen = new HashSet<string>();
        var queue = new Queue<TrajectoryWithSteps>(_entries.Where(e => e.Trajectory.ParentTrajectoryId is not { } p || !Has(p)));
        while (queue.TryDequeue(out var entry))
        {
            if (!seen.Add(entry.TrajectoryId)) continue;
            ordered.Add(entry);
            foreach (var child in ChildrenOf(entry.TrajectoryId)) queue.Enqueue(child);
        }
        ordered.AddRange(_entries.Where(e => !seen.Contains(e.TrajectoryId)));
        return ordered;
    }

    /// <summary>The step of a trajectory that holds an event, or failing that an action.</summary>
    public int? StepOf(string id, string? eventId, string? actionId)
    {
        var (events, actions) = Maps(id);
        if (eventId is not null && events.TryGetValue(eventId, out var byEvent)) return byEvent;
        if (actionId is not null && actions.TryGetValue(actionId, out var byAction)) return byAction;
        return null;
    }

    /// <summary>Event and action ids to step ids, over a trajectory's own steps and those it inherits unwritten.</summary>
    public (Dictionary<string, int> Events, Dictionary<string, int> Actions) Maps(string id)
    {
        if (_maps.TryGetValue(id, out var known)) return known;
        var maps = _byId.TryGetValue(id, out var entry) ? Index(Steps(entry)) : ([], []);
        return _maps[id] = maps;
    }

    public static (Dictionary<string, int> Events, Dictionary<string, int> Actions) Index(IEnumerable<Step> steps)
    {
        Dictionary<string, int> events = [], actions = [];
        foreach (var step in steps)
        {
            if (step.StepId is not { } at) continue;
            foreach (var e in step.EventIds ?? []) events.TryAdd(e, at);
            foreach (var action in step.Actions ?? [])
            {
                if (action.ActionId is { } a) actions.TryAdd(a, at);
                foreach (var e in action.EventIds ?? []) events.TryAdd(e, at);
            }
        }
        return (events, actions);
    }

    /// <summary>
    /// Every step a trajectory has: its own, and for a delta trajectory (parent_steps_excluded) the leading steps
    /// of its parent that it left out. Its own steps alone when the parent chain cannot supply them.
    /// </summary>
    public List<Step> Steps(TrajectoryWithSteps entry)
    {
        var chain = new List<(TrajectoryWithSteps Entry, int? UpTo)>();
        var seen = new HashSet<string>();
        for (var current = entry; ;)
        {
            if (!seen.Add(current.TrajectoryId)) return entry.Steps;
            var t = current.Trajectory;
            if (t.ParentStepsExcluded != true) { chain.Add((current, null)); break; }
            if (t.ParentTrajectoryId is not { } parent || !_byId.TryGetValue(parent, out var next)) return entry.Steps;
            chain.Add((current, current.Steps.Count > 0 ? current.Steps[0].StepId - 1 : t.FirstStepId is { } first ? first - 1 : t.ParentStepId ?? 0));
            current = next;
        }

        List<Step> resolved = [];
        foreach (var (link, upTo) in chain.AsEnumerable().Reverse())
        {
            if (upTo is not { } end) { resolved = [.. link.Steps]; continue; }
            var prefix = resolved.Where(s => s.StepId <= end).ToList();
            if (end < 0 || prefix.Count != end || prefix.Where((s, i) => s.StepId != i + 1).Any()) return entry.Steps;
            resolved = [.. prefix, .. link.Steps];
        }
        return resolved;
    }

    // From a trajectory up through its parents in this document: the ids passed, the last one reached, and whether it came back on itself.
    (List<string> Ids, TrajectoryWithSteps? Top, bool Cyclic) Chain(string id)
    {
        var ids = new List<string>();
        var seen = new HashSet<string>();
        TrajectoryWithSteps? top = null;
        for (var current = id; _byId.TryGetValue(current, out var entry);)
        {
            if (!seen.Add(current)) return (ids, top, true);
            ids.Add(current);
            top = entry;
            if (entry.Trajectory.ParentTrajectoryId is not { } parent) break;
            current = parent;
        }
        return (ids, top, false);
    }
}
