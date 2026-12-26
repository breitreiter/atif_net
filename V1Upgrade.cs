using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Atif.Net;

/// <summary>
/// ATIF v1.x to v2.0, by the spec's references/v1-migration.md, and where that leaves a choice by upstream's
/// reference (sdks/python/src/atif/migration.py), so that a document upgraded here can be downgraded there.
/// One instance upgrades one root trajectory and everything it reaches.
/// </summary>
sealed class V1Upgrade(V1UpgradeOptions options)
{
    const string V1 = V1Carried.Namespace;
    const int MaxSubagentDepth = 64;
    const int MaxContinuationSegments = 1024;

    // What a harness may have called a count that v1 had no field for, most exact name first.
    static readonly string[] CacheWrite = ["cache_write_tokens", "cache_write_input_tokens", "cache_creation_input_tokens", "cache_creation_tokens"];
    static readonly string[] Reasoning = ["reasoning_tokens", "reasoning_output_tokens", "thoughts_tokens", "thoughts"];

    static readonly Dictionary<string, string> AudioAliases = new()
    {
        ["audio/mp3"] = "audio/mpeg", ["audio/mpga"] = "audio/mpeg", ["audio/x-mpeg"] = "audio/mpeg",
        ["audio/x-wav"] = "audio/wav", ["audio/wave"] = "audio/wav", ["audio/vnd.wave"] = "audio/wav",
        ["audio/x-m4a"] = "audio/mp4", ["audio/m4a"] = "audio/mp4", ["audio/x-aac"] = "audio/aac",
        ["audio/x-flac"] = "audio/flac", ["audio/x-aiff"] = "audio/aiff",
    };

    readonly HashSet<string> _usedTrajectoryIds = [];
    readonly List<string> _sessions = [];
    readonly List<TrajectoryWithSteps> _trajectories = [];
    readonly Dictionary<(string Path, string? Id), string> _externalChildren = [];
    readonly List<Finding> _findings = [];

    /// <summary>Where a v1 trajectory goes in the v2 document, and what of its v1 shape is remembered.</summary>
    sealed record Placement(string Id, string? SessionId)
    {
        public bool OmittedSessionId, OmittedTrajectoryId, Embedded;
        public string? OriginalTrajectoryId, ParentTrajectoryId, ParentReason, ParentActionId, ExternalPath;
        public int? ParentStepId, EmbeddedIndex, EmbeddedSegment;
        // The files and trajectories already being upgraded above this one: meeting one again is a cycle.
        public HashSet<string> ActiveRefs = [];
        public HashSet<V1Trajectory> ActiveObjects = new(ReferenceEqualityComparer.Instance);
    }

    /// <summary>One v2 trajectory being built, and within it the continuation segment being read.</summary>
    sealed class Scope(Placement at)
    {
        public readonly Placement At = at;
        public readonly HashSet<string> UsedActionIds = [];
        public readonly List<(V1Trajectory Source, Placement At)> Children = [];
        public int NextSub;
        public bool IsChain;
        public HashSet<string> Refs = [];
        public HashSet<V1Trajectory> Objects = [];

        public int SegmentIndex;
        public Dictionary<string, (int Index, V1Trajectory Sub)> Embedded = [];
        public HashSet<int> Consumed = [];
    }

    public AtifTrajectoriesDocument Run(V1Trajectory root)
    {
        if (options.TrajectoryId is "" || options.ParentTrajectoryId is "")
            throw new ArgumentException("An id given for the upgrade cannot be empty.", nameof(options));

        string id;
        if (options.TrajectoryId is { } given) id = given;
        else if (root.TrajectoryId is { Length: > 0 } own) id = own;
        else if (root.SessionId is { Length: > 0 } session) id = session;
        else throw new AtifFormatException("v1-invalid-trajectory", "The trajectory has neither a trajectory_id nor a session_id. Give it one with V1UpgradeOptions.TrajectoryId.");

        _usedTrajectoryIds.Add(id);
        Trajectory(root, new(id, root.SessionId is { Length: > 0 } s ? s : null)
        {
            OmittedTrajectoryId = options.TrajectoryId is null ? root.TrajectoryId is not { Length: > 0 } : root.TrajectoryId is null,
            OriginalTrajectoryId = options.TrajectoryId is not null && root.TrajectoryId is { } replaced && replaced != id ? replaced : null,
            ParentTrajectoryId = options.ParentTrajectoryId,
            ParentReason = options.ParentTrajectoryId is null ? null : "continuation",
        }, depth: 0);

        var document = new AtifTrajectoriesDocument
        {
            Meta = new() { SchemaVersion = "ATIF-v2.0", DocumentType = "trajectories" },
            Sessions = [.. _sessions.Select(sid => new SessionRecord { SessionId = sid, Session = new() })],
            Trajectories = _trajectories,
        };
        document.Hydrate();
        document.Findings = _findings;
        return document;
    }

    void Trajectory(V1Trajectory v1, Placement at, int depth)
    {
        if (depth > MaxSubagentDepth)
            throw new AtifFormatException("v1-invalid-trajectory", $"Subagents are nested more than {MaxSubagentDepth} deep at trajectory '{at.Id}'.");
        if (at.SessionId is { } sid && !_sessions.Contains(sid)) _sessions.Add(sid);

        var scope = new Scope(at);
        var (segments, unresolvedTail) = Chain(v1, scope);
        scope.IsChain = segments.Count > 1;
        var head = segments[0];
        var (agent, environments) = Agent(head.Agent!);

        var steps = new List<Step>();
        var descriptors = new JsonArray();
        var nextStepId = 1;
        foreach (var (segment, segmentIndex) in segments.Select((s, i) => (s, i)))
        {
            var subs = segment.SubagentTrajectories ?? [];
            scope.SegmentIndex = segmentIndex;
            scope.Consumed = [];
            scope.Embedded = [];
            foreach (var (sub, i) in subs.Select((sub, i) => (sub, i)))
                if (sub.TrajectoryId is { } subId) scope.Embedded[subId] = (i, sub);

            int? first = null, last = null;
            var dropped = new JsonArray();
            var written = segment.Steps!;
            for (var position = 0; position < written.Count; position++)
            {
                var step = written[position];
                // A later segment starts by repeating what it was handed. The trajectory already has those steps.
                if (segmentIndex > 0 && step.IsCopiedContext == true)
                {
                    dropped.Add((JsonNode)new JsonObject { ["index"] = position, ["step"] = Json(step, AtifJsonContext.Shared.V1Step) });
                    continue;
                }
                var stepId = nextStepId++;
                first ??= stepId;
                last = stepId;
                steps.Add(Step(scope, step, stepId, lastBeforeSuccessor: segmentIndex < segments.Count - 1 && position == written.Count - 1, first.Value));
            }

            // An embedded subagent nothing pointed at is still a child, only without a place in its parent.
            foreach (var (sub, i) in subs.Select((sub, i) => (sub, i)))
                if (!scope.Consumed.Contains(i)) scope.Children.Add((sub, EmbeddedChild(scope, i, sub, "subagent", null, null)));

            if (!scope.IsChain) continue;
            var descriptor = new JsonObject { ["schema_version"] = segment.SchemaVersion, ["step_id_start"] = first, ["step_id_end"] = last };
            if (segment.SessionId is not null) descriptor["session_id"] = segment.SessionId;
            if (segment.TrajectoryId is not null) descriptor["trajectory_id"] = segment.TrajectoryId;
            if (segment.ContinuedTrajectoryRef is not null) descriptor["continued_trajectory_ref"] = segment.ContinuedTrajectoryRef;
            if (dropped.Count > 0) descriptor["dropped_copied_steps"] = dropped;
            if (segmentIndex > 0)
            {
                descriptor["agent"] = Json(segment.Agent!, AtifJsonContext.Shared.V1Agent);
                if (segment.Notes is not null) descriptor["notes"] = segment.Notes;
                if (segment.Extra is not null) descriptor["extra"] = segment.Extra.DeepClone();
            }
            if (segment.FinalMetrics is not null) descriptor["final_metrics"] = Json(segment.FinalMetrics, AtifJsonContext.Shared.V1FinalMetrics);
            descriptors.Add((JsonNode)descriptor);
        }

        var ext = new JsonObject { ["schema_version"] = head.SchemaVersion };
        if (at.OmittedSessionId) ext["omitted_session_id"] = true;
        if (at.OmittedTrajectoryId) ext["omitted_trajectory_id"] = true;
        if (at.OriginalTrajectoryId is not null) ext["original_trajectory_id"] = at.OriginalTrajectoryId;
        if (at.Embedded)
        {
            ext["embedded_subagent"] = true;
            if (at.EmbeddedIndex is not null) ext["embedded_subagent_index"] = at.EmbeddedIndex;
            if (at.EmbeddedSegment is not null) ext["embedded_segment_index"] = at.EmbeddedSegment;
        }
        if (at.ExternalPath is not null) ext["external_trajectory_path"] = at.ExternalPath;
        if (!scope.IsChain && unresolvedTail is not null) ext["continued_trajectory_ref"] = unresolvedTail;
        if (head.Extra is not null) ext["extra"] = head.Extra.DeepClone();
        if (scope.IsChain) ext["continuation_segments"] = descriptors;

        // A chain's totals are left for hydration to work out over all its steps; each segment's own are in its descriptor.
        FinalMetrics? totals = null;
        if (!scope.IsChain)
        {
            if (head.FinalMetrics is not null) totals = Totals(head.FinalMetrics, at.Id);
            else ext["omitted_final_metrics"] = true;
        }

        _trajectories.Add(new()
        {
            SessionId = at.SessionId,
            TrajectoryId = at.Id,
            Trajectory = new()
            {
                ParentTrajectoryId = at.ParentTrajectoryId,
                ParentReason = at.ParentReason,
                ParentActionId = at.ParentActionId,
                ParentStepId = at.ParentStepId,
                Agent = agent,
                Environments = environments,
                FinalMetrics = totals,
                Notes = head.Notes,
                Extensions = WithV1(ext),
            },
            Steps = steps,
        });
        foreach (var (child, where) in scope.Children) Trajectory(child, where, depth + 1);
    }

    // ---- continuation chains ----

    /// <summary>A trajectory and the files it goes on in, as far as they can be followed; and the reference that could not be.</summary>
    (List<V1Trajectory> Segments, string? UnresolvedTail) Chain(V1Trajectory head, Scope scope)
    {
        var segments = new List<V1Trajectory> { head };
        scope.Refs = [.. scope.At.ActiveRefs];
        scope.Objects = new(scope.At.ActiveObjects, ReferenceEqualityComparer.Instance) { head };
        // What each reference was followed from. A file that says the same and points back to it is where the chain began.
        var from = new Dictionary<string, JsonNode>();
        if (head.ContinuedTrajectoryRef is { Length: > 0 } start) from[start] = Json(head, AtifJsonContext.Shared.V1Trajectory);

        for (var current = head; current.ContinuedTrajectoryRef is { } reference;)
        {
            if (segments.Count >= MaxContinuationSegments)
                throw new AtifFormatException("v1-invalid-trajectory", $"Trajectory '{scope.At.Id}' continues through more than {MaxContinuationSegments} files.");

            var next = reference.Length > 0 && !scope.Refs.Contains(reference) ? options.Resolver?.Invoke(reference) : null;
            var cycle = scope.Refs.Contains(reference) || next is not null && (scope.Objects.Contains(next)
                || next.ContinuedTrajectoryRef is { } after && from.TryGetValue(after, out var origin) && JsonNode.DeepEquals(Json(next, AtifJsonContext.Shared.V1Trajectory), origin));
            if (cycle || next is null)
            {
                if (cycle) Warn("migration-continuation-cycle", $"Trajectory '{scope.At.Id}': continued_trajectory_ref '{reference}' leads back to a file already read. The chain stops there.");
                else Warn("migration-unresolved-external-ref", $"Trajectory '{scope.At.Id}': continued_trajectory_ref '{reference}' was not found{(options.Resolver is null ? " (no resolver was given)" : "")}.");
                return (segments, reference);
            }

            scope.Refs.Add(reference);
            scope.Objects.Add(next);
            if (next.ContinuedTrajectoryRef is { Length: > 0 } onward) from[onward] = Json(next, AtifJsonContext.Shared.V1Trajectory);
            segments.Add(next);
            current = next;
        }
        return (segments, null);
    }

    // ---- steps ----

    Step Step(Scope scope, V1Step v1, int stepId, bool lastBeforeSuccessor, int segmentFirstStep)
    {
        var at = scope.At;
        var ext = new JsonObject();
        if (v1.LlmCallCount is { } calls) ext["llm_call_count"] = calls;

        // v1 has one time for a step. It is both ends of the v2 step unless the harness left an end in extra.
        Timestamp? start = null, end = null;
        if (v1.Timestamp is { } written)
        {
            var utc = Utc(written, $"Step {stepId} of '{at.Id}': timestamp");
            if (utc != written) ext["original_timestamp"] = written;
            start = end = new Timestamp(utc);
        }

        JsonObject? contextManagement = null;
        if (v1.Extra is { } extra)
        {
            ext["extra"] = extra.DeepClone();
            if (Text(extra["end_time"]) is { Length: > 0 } rawEnd)
            {
                try { end = new Timestamp(Utc(rawEnd, $"Step {stepId} of '{at.Id}': extra.end_time")); }
                catch (AtifFormatException) { }
            }
            contextManagement = extra["context_management"] as JsonObject;
        }

        ModelMetadata? model = null;
        if (v1.ModelName is not null || v1.ReasoningEffort is not null)
        {
            model = new() { Name = v1.ModelName };
            switch (v1.ReasoningEffort)
            {
                case { ValueKind: JsonValueKind.String } word: model.ReasoningEffort = word.GetString(); break;
                case { ValueKind: JsonValueKind.Number } number when number.GetDouble() is >= 0 and < double.PositiveInfinity and var budget: model.ReasoningBudget = budget; break;
                case { } other: ext["raw_reasoning_effort"] = JsonNode.Parse(other.GetRawText()); break;
            }
            if (model is { Name: null, ReasoningEffort: null, ReasoningBudget: null }) model = null;
        }

        var content = new List<ContentPart>();
        if (v1.ReasoningContent is { } reasoning) content.Add(new() { Type = "reasoning", Reasoning = new() { Text = reasoning } });
        var message = v1.Message!;
        if (message.Parts is { } parts)
        {
            // Text-only parts would read as a string on the way back. This says they were not one.
            if (parts.All(p => p.Type == "text")) ext["message_was_string"] = false;
            content.AddRange(parts.Select(Part));
        }
        else
        {
            ext["message_was_string"] = true;
            // v1 made an agent step that only calls tools say "". v2 has no need of it.
            if (!(message.Text is null or "" && v1.Source == "agent" && v1.ToolCalls is { Count: > 0 })) content.Add(ContentPart.OfText(message.Text ?? ""));
        }

        var results = v1.Observation?.Results ?? [];
        if (v1.Observation is not null && results.Count == 0) ext["empty_observation"] = true;
        if (v1.ToolCalls is { Count: 0 }) ext["empty_tool_calls"] = true;

        // A result answers a tool call of this step, or (source_call_id null) nothing: the harness put it in itself.
        var callIds = (v1.ToolCalls ?? []).Select(c => c.ToolCallId).ToHashSet();
        var answers = new Dictionary<string, List<(int Index, V1ObservationResult Result)>>();
        var unasked = new List<(int Index, V1ObservationResult Result)>();
        foreach (var (result, i) in results.Select((r, i) => (r, i)))
        {
            if (result.SourceCallId is { } callId && callIds.Contains(callId))
            {
                if (!answers.TryGetValue(callId, out var list)) answers[callId] = list = [];
                list.Add((i, result));
            }
            else
            {
                // v1 does not allow an answer to a call the step did not make. Kept as unasked, not dropped.
                if (result.SourceCallId is not null)
                    Warn("v1-invalid-tool-or-observation", $"Step {stepId} of '{at.Id}': observation result {i} answers '{result.SourceCallId}', which is not a tool call of the step. It was kept as an observation of its own.");
                unasked.Add((i, result));
            }
        }

        var unaskedHasSubagent = unasked.Any(u => u.Result.SubagentTrajectoryRef is { Count: > 0 });
        // The last step before a continuation file, pointing at a subagent, is where the context was handed over.
        var handoff = lastBeforeSuccessor && unaskedHasSubagent;
        var compacts = contextManagement is not null || handoff;
        var summarizerIsCompaction = compacts && v1.Source == "system" && unaskedHasSubagent;

        var actions = new List<AtifAction>();
        var answered = new List<(AtifAction Action, List<int> Results)>();
        foreach (var call in v1.ToolCalls ?? [])
        {
            var (actionId, renamed) = ActionId(call.ToolCallId, stepId, scope.UsedActionIds);
            content.Add(new() { Type = "action", ActionId = actionId });

            var actionExt = new JsonObject();
            if (renamed) actionExt["original_tool_call_id"] = call.ToolCallId;
            var name = call.FunctionName;
            if (string.IsNullOrEmpty(name))
            {
                name = "unnamed_tool";
                actionExt["original_function_name"] = "";
            }
            if (call.Extra is not null) actionExt["tool_call_extra"] = call.Extra.DeepClone();

            var output = new List<ContentPart>();
            var refs = new List<V1SubagentTrajectoryRef>();
            var matched = call.ToolCallId is { } key && answers.Remove(key, out var found) ? found : [];
            if (matched is [var (_, only)])
            {
                Append(output, only.Content);
                ContentShape(actionExt, only.Content);
                if (only.SubagentTrajectoryRef is { Count: > 0 } subagents)
                {
                    refs.AddRange(subagents);
                    actionExt["subagent_trajectory_ref"] = new JsonArray([.. subagents.Select(Ref)]);
                }
                if (only.Extra is not null) actionExt["observation_extra"] = only.Extra.DeepClone();
                if (only is { Content: null, Extra: null } && only.SubagentTrajectoryRef is not { Count: > 0 }) actionExt["has_empty_observation_result"] = true;
            }
            else if (matched.Count > 1)
            {
                // Several results for one call become one output. Where each began and ended is remembered.
                var boundaries = new JsonArray();
                foreach (var (index, result) in matched)
                {
                    var boundary = new JsonObject
                    {
                        ["result_index"] = index,
                        ["part_count"] = Append(output, result.Content),
                        ["content_kind"] = result.Content switch { null => "none", { Parts: null } => "string", _ => "parts" },
                    };
                    if (result.SubagentTrajectoryRef is { Count: > 0 } subagents)
                    {
                        refs.AddRange(subagents);
                        boundary["subagent_trajectory_ref"] = new JsonArray([.. subagents.Select(Ref)]);
                    }
                    if (result.Extra is not null) boundary["extra"] = result.Extra.DeepClone();
                    boundaries.Add((JsonNode)boundary);
                }
                actionExt["observation_results"] = boundaries;
            }

            var action = new AtifAction
            {
                ActionId = actionId,
                Name = name,
                Arguments = (JsonObject?)call.Arguments?.DeepClone(),
                Output = output.Count > 0 ? output : null,
                Canonical = Canonical(scope, refs, actionId, stepId),
                Extensions = WithV1(actionExt),
            };
            actions.Add(action);
            if (matched.Count > 0) answered.Add((action, [.. matched.Select(m => m.Index)]));
        }

        CompactionInfo? compaction = null;
        if (compacts)
        {
            var compactionExt = new JsonObject();
            var trigger = Text(contextManagement?["type"]) is { Length: > 0 } type ? type : null;
            if (handoff && trigger is null or "compaction") trigger = "subagent_handoff";
            var summary = Text(contextManagement?["summary"]);
            string? summarizer = null;

            if (summarizerIsCompaction)
            {
                var pointers = new JsonArray();
                foreach (var reference in unasked.SelectMany(u => u.Result.SubagentTrajectoryRef ?? []))
                {
                    pointers.Add(Ref(reference));
                    var (resolved, _) = Resolve(scope, reference, "compaction", null, stepId);
                    summarizer ??= resolved ?? (reference.TrajectoryId is { Length: > 0 } named ? named : null);
                }
                summary ??= unasked.Select(u => TextOf(u.Result.Content)).FirstOrDefault();
                if (pointers.Count > 0) compactionExt["subagent_trajectory_ref"] = pointers;
                // More than a bare pointer to the summarizer: kept whole, since compaction has no place for it.
                if (unasked is not [(_, { Content: null, Extra: null })])
                    compactionExt["compaction_observation"] = new JsonArray([.. unasked.Select(u => new JsonObject
                    {
                        ["result_index"] = u.Index,
                        ["result"] = Json(u.Result, AtifJsonContext.Shared.V1ObservationResult),
                    })]);
            }
            summary ??= unasked.Select(u => TextOf(u.Result.Content)).FirstOrDefault(t => t is not null)
                ?? results.Select(r => TextOf(r.Content)).FirstOrDefault(t => t is not null)
                ?? TextOf(message);

            compaction = new()
            {
                Trigger = trigger,
                Boundary = Text(contextManagement?["boundary"]) is { Length: > 0 } boundary ? boundary : handoff ? "replace" : null,
                StepIdStart = handoff && stepId > segmentFirstStep ? segmentFirstStep : null,
                StepIdEnd = handoff && stepId > segmentFirstStep ? stepId - 1 : null,
                Summary = summary,
                TokensBefore = Count(contextManagement?["tokens_before"]),
                TokensAfter = Count(contextManagement?["tokens_after"]),
                CompactionTrajectoryId = summarizer,
                Extensions = WithV1(compactionExt),
            };
        }

        if (!summarizerIsCompaction)
        {
            // v2 has no result without a call, so each unasked result gets an action the harness is taken to have made.
            foreach (var ((index, result), n) in unasked.Select((u, n) => (u, n)))
            {
                var actionId = Unused($"{stepId}-obs-{n}", scope.UsedActionIds);
                var actionExt = new JsonObject { ["synthetic_observation"] = true };
                if (result.SourceCallId is not null) actionExt["unresolved_source_call_id"] = result.SourceCallId;
                var output = new List<ContentPart>();
                Append(output, result.Content);
                ContentShape(actionExt, result.Content);
                var refs = result.SubagentTrajectoryRef ?? [];
                if (refs.Count > 0) actionExt["subagent_trajectory_ref"] = new JsonArray([.. refs.Select(Ref)]);
                if (result.Extra is not null) actionExt["observation_extra"] = result.Extra.DeepClone();

                var action = new AtifAction
                {
                    ActionId = actionId,
                    Type = "internal",
                    Name = "observation",
                    Output = output.Count > 0 ? output : null,
                    Canonical = Canonical(scope, refs, actionId, stepId),
                    Extensions = WithV1(actionExt),
                };
                actions.Add(action);
                answered.Add((action, [index]));
            }
        }

        // Results now follow their actions. Where that is not the order they were written in, each says where it was.
        if (!answered.SelectMany(a => a.Results).SequenceEqual(Enumerable.Range(0, answered.Sum(a => a.Results.Count))))
            foreach (var (action, indexes) in answered.Where(a => a.Results.Count == 1))
            {
                action.Extensions ??= [];
                if (action.Extensions[V1] is not JsonObject own) action.Extensions[V1] = own = [];
                own["observation_result_index"] = indexes[0];
            }

        var copied = v1.IsCopiedContext == true;
        return new()
        {
            StepId = stepId,
            OriginalTrajectoryId = !copied ? null : at.ParentTrajectoryId is { Length: > 0 } parent ? parent : "(unknown)",
            OriginalTrajectoryReason = !copied ? null : at.ParentReason is { Length: > 0 } reason ? reason : "continuation",
            Source = v1.Source,
            StartTime = start,
            EndTime = end,
            Model = model,
            Compaction = compaction,
            Content = content.Count > 0 ? content : null,
            Actions = actions.Count > 0 ? actions : null,
            Metrics = v1.Metrics is null ? null : Metrics(v1.Metrics, at.Id, stepId),
            Extensions = WithV1(ext),
        };
    }

    string Utc(string written, string what)
    {
        var (utc, naive) = V1Timestamp.Normalize(written);
        if (naive) Warn("migration-naive-timestamp", $"{what} '{written}' has no offset. UTC was assumed: {utc}.");
        return utc;
    }

    static ContentPart Part(V1ContentPart part)
    {
        if (part.Type == "text") return ContentPart.OfText(part.Text ?? "");
        if (part.Source is not { Path: { Length: > 0 } path } source)
            throw new AtifFormatException("v1-invalid-content-part", $"A v1 content part of type '{part.Type}' has no source.path.");
        if (source.DurationSec is { } duration && !(duration is >= 0 and < double.PositiveInfinity))
            throw new AtifFormatException("v1-invalid-content-part", $"An audio duration_sec of {duration} is not a length of time.");

        var media = source.MediaType;
        var ext = new JsonObject();
        if (part.Type == "audio" && media is not null)
        {
            // v1.8 let "audio/mp3" and its like stand for the registered types.
            var lowered = media.Trim().ToLowerInvariant();
            var registered = AudioAliases.GetValueOrDefault(lowered, lowered);
            if (media != registered) ext["original_media_type"] = media;
            media = registered;
        }
        // The path is carried as it is. A relative one stays relative to wherever the document is.
        return new()
        {
            Type = part.Type,
            Source = new() { Uri = path, MediaType = media, DurationSec = part.Type == "audio" ? source.DurationSec : null },
            Extensions = WithV1(ext),
        };
    }

    static int Append(List<ContentPart> output, V1Content? content)
    {
        if (content is null) return 0;
        if (content.Parts is not { } parts)
        {
            output.Add(ContentPart.OfText(content.Text ?? ""));
            return 1;
        }
        output.AddRange(parts.Select(Part));
        return parts.Count;
    }

    // Whether a result's content was a string, an empty list, or parts that are all text: what a downgrade cannot tell from the output.
    static void ContentShape(JsonObject ext, V1Content? content)
    {
        if (content is null) return;
        if (content.Parts is not { } parts) ext["observation_content_was_string"] = true;
        else if (parts.Count == 0) ext["observation_content_was_empty_list"] = true;
        else if (parts.All(p => p.Type == "text")) ext["observation_content_was_string"] = false;
    }

    static string? TextOf(V1Content? content) => content?.Parts is { } parts
        ? string.Concat(parts.Where(p => p.Type == "text").Select(p => p.Text)) is { Length: > 0 } joined ? joined : null
        : content?.Text is { Length: > 0 } text ? text : null;

    // ---- ids ----

    // A tool call id is the action's id unless something in the trajectory already has it; then it is prefixed with its step.
    static (string Id, bool Renamed) ActionId(string? preferred, int stepId, HashSet<string> used) =>
        preferred is { Length: > 0 } && used.Add(preferred)
            ? (preferred, false)
            : (Unused(preferred is { Length: > 0 } ? $"{stepId}:{preferred}" : $"{stepId}:call", used), true);

    static string Unused(string wanted, HashSet<string> used)
    {
        var candidate = wanted;
        for (var n = 2; !used.Add(candidate); n++) candidate = $"{wanted}-{n}";
        return candidate;
    }

    (string Id, bool Renamed) ChildId(string? preferred, string parentId, int index) =>
        preferred is not { Length: > 0 } ? (Unused($"{parentId}#sub-{index}", _usedTrajectoryIds), false)
        : _usedTrajectoryIds.Add(preferred) ? (preferred, false)
        : (Unused($"{parentId}:{preferred}", _usedTrajectoryIds), true);

    // ---- subagents ----

    CanonicalAction? Canonical(Scope scope, List<V1SubagentTrajectoryRef> refs, string actionId, int stepId)
    {
        var subagents = refs.Select(r => new CanonicalAction { Type = "subagent", Subagent = Resolve(scope, r, "subagent", actionId, stepId).Canonical }).ToList();
        return subagents.Count switch
        {
            0 => null,
            1 => subagents[0],
            _ => new() { Type = "multi", Multi = new() { Actions = subagents } },
        };
    }

    /// <summary>Finds the trajectory a v1 reference means, queues it as a child of this one, and says what it will be called.</summary>
    (string? Id, CanonicalSubagent Canonical) Resolve(Scope scope, V1SubagentTrajectoryRef reference, string reason, string? actionId, int stepId)
    {
        var at = scope.At;
        string? resolved = null;
        if (reference.TrajectoryId is { Length: > 0 } wanted && scope.Embedded.TryGetValue(wanted, out var embedded))
        {
            if (scope.Consumed.Add(embedded.Index))
            {
                var child = EmbeddedChild(scope, embedded.Index, embedded.Sub, reason, actionId, stepId);
                scope.Children.Add((embedded.Sub, child));
                resolved = child.Id;
            }
            else resolved = scope.Children.FirstOrDefault(c => ReferenceEquals(c.Source, embedded.Sub)).At?.Id;
        }
        else if (reference.TrajectoryPath is { Length: > 0 } path)
        {
            var where = $"Step {stepId} of '{at.Id}': subagent trajectory_path '{path}'";
            var external = scope.Refs.Contains(path) ? null : options.Resolver?.Invoke(path);
            if (scope.Refs.Contains(path) || external is not null && scope.Objects.Contains(external))
                Warn("migration-continuation-cycle", $"{where} is a file already being read. It was not read again.");
            else if (external is null)
                Warn("migration-unresolved-external-ref", $"{where} was not found{(options.Resolver is null ? " (no resolver was given)" : "")}.");
            else
            {
                var preferred = new[] { reference.TrajectoryId, external.TrajectoryId, external.SessionId }.FirstOrDefault(id => id is { Length: > 0 });
                if (!_externalChildren.TryGetValue((path, preferred), out resolved))
                {
                    var (childId, renamed) = ChildId(preferred, at.Id, scope.NextSub++);
                    _externalChildren[(path, preferred)] = resolved = childId;
                    scope.Children.Add((external, new(childId, external.SessionId is { Length: > 0 } own ? own : at.SessionId)
                    {
                        OmittedSessionId = external.SessionId is null,
                        OmittedTrajectoryId = external.TrajectoryId is null,
                        OriginalTrajectoryId = renamed && external.TrajectoryId is { Length: > 0 } was ? was : null,
                        ParentTrajectoryId = at.Id,
                        ParentReason = reason,
                        ParentActionId = actionId,
                        ParentStepId = stepId,
                        ExternalPath = path,
                        ActiveRefs = [.. scope.Refs, path],
                        ActiveObjects = scope.Objects,
                    }));
                }
            }
        }

        return (resolved, new()
        {
            TrajectoryId = resolved ?? (reference.TrajectoryId is { Length: > 0 } named ? named : null),
            Uri = reference.TrajectoryPath is { Length: > 0 } uri ? uri : null,
            AgentName = new[] { "agent_name", "subagent_type" }.Select(k => Text(reference.Extra?[k])).FirstOrDefault(n => n is { Length: > 0 }),
        });
    }

    Placement EmbeddedChild(Scope scope, int index, V1Trajectory sub, string reason, string? actionId, int? stepId)
    {
        var (id, renamed) = ChildId(sub.TrajectoryId, scope.At.Id, scope.NextSub++);
        return new(id, sub.SessionId is { Length: > 0 } own ? own : scope.At.SessionId)
        {
            OmittedSessionId = sub.SessionId is null,
            OmittedTrajectoryId = sub.TrajectoryId is null,
            OriginalTrajectoryId = renamed ? sub.TrajectoryId : null,
            ParentTrajectoryId = scope.At.Id,
            ParentReason = reason,
            ParentActionId = actionId,
            ParentStepId = stepId,
            Embedded = true,
            EmbeddedIndex = index,
            EmbeddedSegment = scope.IsChain ? scope.SegmentIndex : null,
            ActiveRefs = scope.Refs,
            ActiveObjects = scope.Objects,
        };
    }

    static JsonNode Ref(V1SubagentTrajectoryRef reference)
    {
        var written = new JsonObject();
        if (reference.TrajectoryId is not null) written["trajectory_id"] = reference.TrajectoryId;
        if (reference.SessionId is not null) written["session_id"] = reference.SessionId;
        if (reference.TrajectoryPath is not null) written["trajectory_path"] = reference.TrajectoryPath;
        if (reference.Extra is not null) written["extra"] = reference.Extra.DeepClone();
        return written;
    }

    // ---- the agent ----

    static (AgentMetadata Agent, List<EnvironmentDefinition>? Environments) Agent(V1Agent v1)
    {
        var ext = new JsonObject();
        var agent = new AgentMetadata
        {
            Name = v1.Name,
            Version = v1.Version,
            Model = v1.ModelName is null ? null : new() { Name = v1.ModelName },
        };
        if (string.IsNullOrEmpty(agent.Name))
        {
            agent.Name = "unknown";
            ext["original_agent_name"] = "";
        }

        // v1 had nowhere for the system prompt or the working directory but extra. Copied to where v2 has them; extra keeps them too.
        List<EnvironmentDefinition>? environments = null;
        if (v1.Extra is { } extra)
        {
            ext["extra"] = extra.DeepClone();
            agent.SystemInstructions = Text(extra["system_instructions"]) ?? Text(extra["instructions"]);
            var cwd = Text(extra["cwd"]);
            var vcs = extra["git"] is JsonObject git
                ? new VcsMetadata
                {
                    System = "git", RepoUri = Text(git["repo_uri"]), RootDir = Text(git["root_dir"]), Branch = Text(git["branch"]), Commit = Text(git["commit"]),
                    Dirty = git["dirty"]?.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null },
                }
                : null;
            if (cwd is not null || vcs is not null) environments = [new() { Cwd = cwd, Vcs = vcs }];
        }

        if (v1.ToolDefinitions is { Count: 0 }) ext["empty_tool_definitions"] = true;
        else if (v1.ToolDefinitions is { } tools) agent.Tools = [.. tools.Select(Tool)];
        agent.Extensions = WithV1(ext);
        return (agent, environments);
    }

    // A v1 tool definition is whatever the harness sent the model. An OpenAI function is read; anything else is kept whole under a name.
    static ToolDefinition Tool(JsonObject definition, int index)
    {
        var raw = definition.DeepClone();
        if (Text(definition["type"]) == "function" && definition["function"] is JsonObject function && Text(function["name"]) is { Length: > 0 } name)
        {
            var description = function["description"];
            var parameters = function["parameters"];
            var plain = definition.All(p => p.Key is "type" or "function") && function.All(p => p.Key is "name" or "description" or "parameters")
                && (!function.ContainsKey("description") || Text(description) is not null) && (!function.ContainsKey("parameters") || parameters is JsonObject);
            return new()
            {
                Name = name,
                Description = Text(description),
                InputSchema = (JsonObject?)(parameters as JsonObject)?.DeepClone(),
                Extensions = plain ? null : WithV1(new() { ["raw_tool_definition"] = raw }),
            };
        }
        return new()
        {
            Name = Text(definition["name"]) is { Length: > 0 } named ? named : Text(definition["type"]) is { Length: > 0 } type ? type : $"tool-{index}",
            Extensions = WithV1(new() { ["raw_tool_definition"] = raw }),
        };
    }

    // ---- metrics ----

    StepMetrics Metrics(V1Metrics v1, string trajectoryId, int stepId)
    {
        var where = $"Step {stepId} of '{trajectoryId}': metrics";
        Whole(v1.PromptTokens, $"{where}.prompt_tokens");
        Whole(v1.CompletionTokens, $"{where}.completion_tokens");
        Whole(v1.CachedTokens, $"{where}.cached_tokens");
        Cost(v1.CostUsd, $"{where}.cost_usd");

        var ext = new JsonObject();
        var metrics = new StepMetrics
        {
            InputTokens = v1.PromptTokens,
            OutputTokens = v1.CompletionTokens,
            CostUsd = v1.CostUsd,
            PromptTokenIds = v1.PromptTokenIds,
            CompletionTokenIds = v1.CompletionTokenIds,
            Logprobs = v1.Logprobs,
        };
        // v2 counts cached tokens as part of the input. A v1 count that says otherwise is kept, and not made a v2 one.
        if (v1.CachedTokens is { } cached)
        {
            if (Within(cached, metrics.InputTokens, $"{where}.cached_tokens", "cache_read_tokens", "input_tokens")) metrics.CacheReadTokens = cached;
            else ext["unpromoted_cached_tokens"] = cached;
        }
        if (v1.Extra is { } extra)
        {
            ext["extra"] = extra.DeepClone();
            if (Alias(extra, CacheWrite) is var (writeName, write)
                && Within((metrics.CacheReadTokens ?? 0) + write, metrics.InputTokens, $"{where}.extra.{writeName}", "cache_write_tokens", "input_tokens")) metrics.CacheWriteTokens = write;
            if (Alias(extra, Reasoning) is var (reasoningName, reasoning)
                && Within(reasoning, metrics.OutputTokens, $"{where}.extra.{reasoningName}", "reasoning_tokens", "output_tokens")) metrics.ReasoningTokens = reasoning;
            metrics.CostSource = Text(extra["cost_source"]) is { Length: > 0 } source ? source : null;
        }
        metrics.Extensions = WithV1(ext);
        return metrics;
    }

    // A v1 total is carried as it was written: it may count subagents, which a v2 trajectory's total does not, and that is not guessed at.
    FinalMetrics Totals(V1FinalMetrics v1, string trajectoryId)
    {
        var where = $"Trajectory '{trajectoryId}': final_metrics";
        Whole(v1.TotalPromptTokens, $"{where}.total_prompt_tokens");
        Whole(v1.TotalCompletionTokens, $"{where}.total_completion_tokens");
        Whole(v1.TotalCachedTokens, $"{where}.total_cached_tokens");
        Cost(v1.TotalCostUsd, $"{where}.total_cost_usd");

        var ext = new JsonObject();
        var totals = new FinalMetrics
        {
            TotalInputTokens = v1.TotalPromptTokens,
            TotalOutputTokens = v1.TotalCompletionTokens,
            TotalCostUsd = v1.TotalCostUsd,
            TotalSteps = v1.TotalSteps,
        };
        if (v1.TotalCachedTokens is { } cached)
        {
            if (Within(cached, totals.TotalInputTokens, $"{where}.total_cached_tokens", "total_cache_read_tokens", "total_input_tokens")) totals.TotalCacheReadTokens = cached;
            else ext["unpromoted_total_cached_tokens"] = cached;
        }
        if (v1.Extra is { } extra)
        {
            ext["extra"] = extra.DeepClone();
            if (Alias(extra, [.. CacheWrite.Select(a => "total_" + a)]) is var (writeName, write)
                && Within((totals.TotalCacheReadTokens ?? 0) + write, totals.TotalInputTokens, $"{where}.extra.{writeName}", "total_cache_write_tokens", "total_input_tokens")) totals.TotalCacheWriteTokens = write;
            if (Alias(extra, [.. Reasoning.Select(a => "total_" + a)]) is var (reasoningName, reasoning)
                && Within(reasoning, totals.TotalOutputTokens, $"{where}.extra.{reasoningName}", "total_reasoning_tokens", "total_output_tokens")) totals.TotalReasoningTokens = reasoning;
            if (extra["total_duration_ms"] is JsonValue duration && duration.GetValueKind() == JsonValueKind.Number && duration.GetValue<double>() is >= 0 and < double.PositiveInfinity and var ms)
                totals.TotalDurationMs = ms;
            totals.CostSource = Text(extra["cost_source"]) is { Length: > 0 } source ? source : null;
        }
        totals.Extensions = WithV1(ext);
        return totals;
    }

    /// <summary>Whether a part fits inside its whole, as v2's inclusive counts need. Noted when it does not.</summary>
    bool Within(long part, long? whole, string field, string target, string wholeName)
    {
        if (whole is { } total && part <= total) return true;
        Warn("migration-unpromoted-metric-alias", $"{field} was not made {target}: {(whole is null ? $"{wholeName} is not set" : $"{part} is more than {wholeName} ({whole})")}. It is kept under the v1 extension.");
        return false;
    }

    // The first of the names that holds a count. A name holding something else (true, 1.5) is passed over.
    static (string Name, long Value)? Alias(JsonObject extra, string[] names)
    {
        foreach (var name in names)
            if (extra.ContainsKey(name) && Count(extra[name]) is { } value) return (name, value);
        return null;
    }

    static void Whole(long? value, string field)
    {
        if (value < 0) throw new AtifFormatException("v1-invalid-trajectory", $"{field} is {value}; a count cannot be negative.");
    }

    static void Cost(double? value, string field)
    {
        if (value is { } cost && !(cost is >= 0 and < double.PositiveInfinity)) throw new AtifFormatException("v1-invalid-trajectory", $"{field} is {cost}; a cost is a number, zero or more.");
    }

    // ---- JSON ----

    static string? Text(JsonNode? node) => node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    // A whole number, zero or more, written as one: 50, and not 50.0 or "50".
    static long? Count(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && long.TryParse(value.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;

    static JsonNode Json<T>(T value, JsonTypeInfo<T> type) => JsonSerializer.SerializeToNode(value, type)!;

    static JsonObject? WithV1(JsonObject ext) => ext.Count > 0 ? new() { [V1] = ext } : null;

    void Warn(string rule, string message) => _findings.Add(new(rule, Severity.Warning, message));
}
