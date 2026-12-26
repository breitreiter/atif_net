# Atif.Net

A community .NET SDK for the [Agent Trajectory Interchange Format](https://atif.harborframework.com) (ATIF) v2.0,
the open format for what an AI agent did: its steps, tool calls, results and costs. Not an official Harbor SDK.

**Status: early.** It reads and writes ATIF v2.0 documents. It does not yet read v1.x, consolidate an events
stream into trajectories, or validate.

## Install

```bash
dotnet add package Atif.Net --prerelease
```

.NET 10. Trimmable and AOT-safe: JSON goes through `System.Text.Json` source generation, with no reflection.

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
from in `Findings`. A field it does not know is kept in `UnknownFields` and written back.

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

The tests run upstream's conformance suite from `vendor/atif`, a git submodule:

```bash
git submodule update --init
dotnet test
```

## License

Apache-2.0, as ATIF is.
