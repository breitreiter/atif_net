# Atif.Net — developer notes

A community .NET SDK for ATIF (the Agent Trajectory Interchange Format) v2.0. Its reason and research are in
`../keaton/project/` (`brief.md`, `learnings/`); it is the first piece of keaton, an ATIF viewer.

## Decided (the user, 2026-12-26)

- Its own repository. Package id and root namespace `Atif.Net`. Apache-2.0, as upstream is.
- Models are written by hand, on `System.Text.Json` with source generation: no reflection, AOT-safe.
- The first release is v2 read and write. Not yet: v1.x and upgrading it, hydration, consolidation, validation.
- Bugs found in projects we do not own are written down, not reported, unless one blocks us.

## Build and test

```bash
git submodule update --init      # vendor/atif: upstream's spec, schemas and conformance suite, pinned
dotnet build
dotnet test
ATIF_CORPUS=../keaton/corpus dotnet test --filter CorpusTests   # real sessions, where there are some
```

## Structure

Flat: the library at the root, one file a responsibility, tests in `Atif.Net.Tests/`.

- `AtifReader.cs`: a document a record at a time, leniently; what it recovered from is in `Findings`.
- `AtifFormat.cs`: the spec's four-step detection, on line 1 alone.
- `AtifWriter.cs`: a record a line, the meta record first.
- `AtifDocument.cs`: a whole document in memory, in the shape of the spec's Appendix B.
- `AtifJson.cs`: the one place JSON options are set, and the dispatch on a record's `type`.
- `Records.cs`: the six record types. The rest are the models, a file a group: `Trajectory`, `Step`,
  `Action`, `ContentPart`, `CanonicalAction` (28 kinds), `Metrics`, `AgentMetadata`,
  `EnvironmentDefinition`, `FieldModification`, `Session`, `TrajectoryEvent`.
- `Timestamp.cs`: a timestamp that keeps its text. `Finding.cs`: a finding, and the one exception.

## Conventions and gotchas

- **One set of types for events and trajectories.** The schema pairs a loose type with a strict one
  (`StepEvent` and `Step`); the spec's own model uses one type for both, and so do we. Every field is
  nullable: absent means unknown, never zero or false.
- **Names come from the naming policy** (`SnakeCaseLower`), so a property is named for its field and has no
  attribute. Check a new one against the schema: `OsVersion` is `os_version`.
- **`[JsonPropertyOrder]` is not inherited by an override.** `Type` carries it on every record.
- **Every model derives from `AtifObject`**, whose `UnknownFields` keeps what a later minor adds. A test
  fails if a valid v2.0 document leaves anything there: that is how the models are held to the schema.
- **Opaque JSON is `JsonObject`** (`arguments`, `data`, `extensions`, schemas), so an explicit null inside
  one survives.
- **A timestamp is its text.** `DateTimeOffset` would turn `.500Z` into `.5+00:00`.
- **Tests compare by meaning** (`JsonSame`): key order ignored, `5000` equal to `5000.0`, `true` never `1`.
  `WriterTests` holds the exact bytes of one line, which is what caught `type` not being written first.
- **Upstream's rule slugs are our error names** (`conformance/rules.json`): a `Finding.Rule` and an
  `AtifFormatException.Rule` are always one of them.
- The reader does not validate. An invalid document may read; it may fail only with `AtifFormatException`.
- gzip is told by its first bytes, on a stream that can seek. `.zst` is not read (no codec in the BCL).

## Checked against the Python SDK

`atif` 2.0.0 (PyPI) is a second witness, never the definition (`../keaton/project/brief.md`, "How the SDK
is tested"). On 2026-12-26, 35 documents read and written by Atif.Net (upstream's valid cases and examples,
and twelve real sessions up to 6 MB) were each given to `atif diff` against the original (no differences)
and to `atif validate` (the same findings as the original). Run by hand; not yet a test.
