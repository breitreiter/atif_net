# Atif.Net

A community .NET SDK for the [Agent Trajectory Interchange Format](https://atif.harborframework.com) (ATIF) v2.0,
the open format for what an AI agent did: its steps, tool calls, results and costs. Not an official Harbor SDK.

**Status: early.** It reads and writes ATIF v2.0 documents, reads ATIF v1.0–v1.8 and upgrades it to v2.0, and
fills a document's derived fields (hydration). It does not yet consolidate an events stream into trajectories,
downgrade v2 to v1, or validate.

## Install

```bash
dotnet add package Atif.Net --prerelease
```

.NET 10. Trimmable and AOT-safe: JSON goes through `System.Text.Json` source generation, with no reflection.

## Upgrading from 0.1.0-alpha.1

0.1.0-alpha.2 renames `Atif.Net.Action` to `Atif.Net.AtifAction`, since `System.Action` is in scope in every
C# file. Update explicit type references and rebuild every assembly that uses the package, including
libraries that only touch `Step.Actions` or `TrajectoryEvent.Action`: an assembly built against alpha.1 fails
at run time against alpha.2. The ATIF JSON field names are unchanged.

## Read

```csharp
using Atif.Net;

var document = AtifTrajectoriesDocument.Load("run.atif.jsonl");
foreach (var t in document.Trajectories)
{
    Console.WriteLine($"{t.TrajectoryId}: {t.Trajectory.Agent?.Name}, {t.Steps.Count} steps");
    foreach (var step in t.Steps)
    foreach (var action in step.Actions ?? [])
        Console.WriteLine($"  {step.StepId} {action.Name} {action.Canonical?.ShellCommand?.Command}");
}
```

Or a record at a time, for a file too large to hold or a stream still being written:

```csharp
using var reader = AtifReader.Open("run.atif-e.jsonl");
foreach (var record in reader.Records())
    if (record is EventRecord { Event.Step: { } step }) Console.WriteLine(step.MessageText);

foreach (var finding in reader.Findings) Console.WriteLine(finding);
```

The reader is lenient, as the spec asks: it takes an events stream with no header, a last line cut off
mid-write, integers written as strings, and records of a type it does not know, and says what it recovered
from in `Findings`. A field it does not know is kept in `UnknownFields` and written back, whether a document
is read a record at a time or loaded whole. A file can be read while a writer still has it open.

## ATIF v1.x

A v1 `trajectory.json` loads as the v2 document the spec's migration reference says it becomes:

```csharp
var document = AtifTrajectoriesDocument.Load("trajectory.json");   // v1 or v2: told by line 1
foreach (var finding in document.Findings) Console.WriteLine(finding);
```

Each tool call is joined to its result as one action, embedded subagents become trajectories of their own,
and a chain of continuation files in the same directory becomes one trajectory. Whatever v2 has no field for
is kept under `extensions["com.harborframework.v1"]`, in the keys upstream's Python SDK reads, so the result
can be downgraded there. A v1.7 trajectory with neither a `trajectory_id` nor a `session_id` is given its
file's name, and a finding says so.

What v1 kept in an `extra` is read back by name, from the object it was on:

```csharp
var trajectory = document.Trajectories[0];
var result = trajectory.Trajectory.V1Extra()?["result"];           // the trajectory's extra
foreach (var step in trajectory.Steps)
    foreach (var action in step.Actions ?? [])
        Console.WriteLine($"{step.V1Extra()} {action.V1CallExtra()} {action.V1ResultExtra()}");
```

A v1 result that answered no tool call becomes an action of its own; `action.IsV1UnaskedResult()` tells it
from a call. `action.V1CallId()` is the id v1 knew a call by, and `action.HadV1Result()` says whether
anything answered it, even with nothing. Both fall back to the action's own id and output, so they answer
for a document written as v2 too.

ATIF's action is `AtifAction` here, since `System.Action` is in scope in every C# file.

For the v1 document itself, or to choose the id or where references are looked up:

```csharp
var v1 = V1Trajectory.Load("trajectory.json");
var document = v1.Upgrade(new() { TrajectoryId = "run-42", Resolver = V1UpgradeOptions.FilesIn("runs/42") });
```

## Derived fields

`Hydrate()` fills what the spec derives from a document's own steps: step counts, lineage (`parent_step_id`,
ancestors, children, depth), compaction ranges, the manifest, and where absent a trajectory's status, start and
end times and final metrics. `Hydrate(recompute: true)` works those out again whatever is there.

```csharp
document.Hydrate().Save("run.atif.jsonl");
```

## Write

```csharp
using var writer = AtifWriter.Create("run.atif-e.jsonl");
writer.Write(AtifWriter.EventsHeader(DateTimeOffset.UtcNow));
writer.Write(new EventRecord
{
    TrajectoryId = "run-1",
    Event = new()
    {
        EventId = "ev-1",
        Timestamp = DateTimeOffset.UtcNow,
        Step = new() { Source = "user", Content = [ContentPart.OfText("Run the tests.")] },
    },
});
```

## Conformance

The tests run upstream's conformance suite from `vendor/atif`, a git submodule. Of its suites: `v2/reader`,
`v2/valid` (read and written back), `v2/hydration`, `v2/migration` (v1 to v2) and `v1/valid` pass; `v2/invalid`
and `v1/invalid` are only held not to crash, since nothing here validates; `v2/consolidation`, `v2/adapters` and
the downgrade half of `v2/migration` are not attempted yet.

```bash
git submodule update --init
dotnet test
```

## License

Apache-2.0, as ATIF is.
