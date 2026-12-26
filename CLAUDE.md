# Atif.Net — developer notes

A community .NET SDK for ATIF (the Agent Trajectory Interchange Format) v2.0. Its reason and research are in
`../keaton/project/` (`brief.md`, `learnings/`); it is the first piece of keaton, an ATIF viewer.

## Decided (the user, 2026-12-26)

- Its own repository. Package id and root namespace `Atif.Net`. Apache-2.0, as upstream is.
- Models are written by hand, on `System.Text.Json` with source generation: no reflection, AOT-safe.
- The first release is v2 read and write. Then v1 models and upgrade (asked for 2026-12-26; done, with the
  hydration it needs). Not yet: downgrade to v1, consolidation, validation, adapters.
- Bugs found in projects we do not own are written down, not reported, unless one blocks us.

## Build and test

```bash
git submodule update --init      # vendor/atif: upstream's spec, schemas and conformance suite, pinned
dotnet build
dotnet test
ATIF_CORPUS=../keaton/corpus dotnet test --filter CorpusTests   # real sessions, where there are some
```

## CI and releasing

- `.github/workflows/ci.yml`: every push to `main` and every pull request builds (warnings are errors), runs
  the tests against the submodule, packs, and runs the install check; the package is an artifact of the run.
- `.github/consumer/check.sh <feed> <version>` is the install check: a new console app that takes the packed
  package from that folder alone and runs `.github/consumer/Program.cs`, which uses only the public API. It
  runs locally too. A dot-folder is outside the csproj's globs, so the library does not compile it.
- `.github/workflows/publish.yml`: pushing a tag `v<version>` (`v0.1.0-alpha.1`) on a commit that is on
  `main` builds, tests, packs that version, runs the install check on it, and pushes it and its symbols to
  nuget.org. A tag elsewhere, or one that is not a version, publishes nothing. The tag is the version; `<Version>` in the csproj is
  only what a local pack is called.
- It signs in by nuget.org Trusted Publishing (OIDC), so no API key is stored. That needs, once: a policy on
  nuget.org (owner `breitreiter`, repository `atif_net`, workflow file `publish.yml`, no environment), and a
  repository secret `NUGET_USER` holding the nuget.org profile name. A new policy lapses if nothing is
  published within 7 days, and can be restarted.
- A version on nuget.org cannot be replaced or truly deleted, only unlisted. Tag with that in mind.
- To try a change in a project that uses the package, without publishing: swap its package reference for a
  project reference (`dotnet remove <proj> package Atif.Net`, `dotnet add <proj> reference
  <here>/Atif.Net.csproj`), and swap back before that project is committed. auspex's worktree
  `atif-net-reader` is set up so (2026-12-26).

## Structure

Flat: the library at the root, one file a responsibility, tests in `Atif.Net.Tests/`.

- `AtifReader.cs`: a document a record at a time, leniently; what it recovered from is in `Findings`.
- `AtifFormat.cs`: the spec's four-step detection, on line 1 alone.
- `AtifWriter.cs`: a record a line, the meta record first.
- `AtifDocument.cs`: a whole document in memory, in the shape of the spec's Appendix B.
- `AtifJson.cs`: the one place JSON options are set, and the dispatch on a record's `type`.
- `Records.cs`: the six record types. The rest are the models, a file a group: `Trajectory`, `Step`,
  `AtifAction` (ATIF's action; not `Action`, which collides with `System.Action` in every consumer's file),
  `ContentPart`, `CanonicalAction` (28 kinds), `Metrics`, `AgentMetadata`,
  `EnvironmentDefinition`, `FieldModification`, `Session`, `TrajectoryEvent`.
- `Timestamp.cs`: a timestamp that keeps its text. `Finding.cs`: a finding, and the one exception.
- `AtifHydration.cs`: the spec's Phase 3 (derived fields), and `Lineage`, the parent and child index it needs.
- `V1Trajectory.cs`, `V1Step.cs`, `V1Content.cs`: the v1.0–v1.8 models, prefixed `V1` since v2 has the same
  names. `V1Upgrade.cs`: v1 to v2. `V1Timestamp.cs`: v1's loose ISO 8601 to RFC 3339 UTC. `V1Carried.cs`: what the
  upgrade kept under the `com.harborframework.v1` extension, read back by name.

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
  `AtifFormatException.Rule` are always one of them. One exception, ours: `reader-assumed-trajectory-id`,
  when `AtifTrajectoriesDocument.Load` names a v1 trajectory that has no id (below).
- **Hydration and the upgrade follow upstream's Python** (`hydration.py`, `migration.py`) where the spec
  leaves a choice, and are held by `v2/hydration` and `v2/migration`. `SemanticSame` in the tests is the
  suite's comparator: records matched by id, an absent array equal to an empty one outside opaque subtrees,
  numbers within a tolerance, `meta.create_time` ignored.
- **The v1 extension keys are upstream's, all of them**, not only the ten the spec defines: its downgrade
  reads the rest (`observation_results`, `continuation_segments`, …). A test holds us to its goldens on those
  too. Where we differ from the reference, on purpose:
  - `original_media_type` is written for a v1.8 audio alias (`audio/mp3`). Python's v1 model rewrites the
    alias as it parses, so its upgrade never sees one.
  - A result whose `source_call_id` names no tool call of its step (invalid v1) is kept as an observation of
    its own, with `unresolved_source_call_id` and a `v1-invalid-tool-or-observation` warning. Python drops it
    without a word. Noted here, not reported.
  - `media_root` (digests of media files) and the action `normalizer` are not ported.
- **A v1 trajectory with neither id cannot be upgraded by the spec's rule**: the caller must name it.
  `V1Trajectory.Upgrade()` throws; `AtifTrajectoriesDocument.Load` is the caller, and uses the file's name.
  nb 0.9.0 writes such files: 2,940 of the 3,759 in auspex's bank.
- **v1 types are records, so `==` compares by value.** Cycle detection in the upgrade needs identity:
  `ReferenceEqualityComparer`, and a resolver must hand back the same object for the same file
  (`V1UpgradeOptions.FilesIn` does).
- **`JsonArray.Add(new JsonObject …)` binds to the generic `Add<T>`**, which is not trim-safe (IL2026). Cast
  to `JsonNode`.
- The v1 reader does not validate either: `v1/invalid` cases may read and upgrade.
- The reader does not validate. An invalid document may read; it may fail only with `AtifFormatException`.
  What makes that true for nulls: `AtifReader.Record` and `V1Trajectory.Parse` refuse a null payload and a
  null item in a list or map the models have (`AtifJson.NullItem`), before anything dereferences one. The
  check walks the JSON beside the source-generated type metadata, so a field the models do not know is never
  looked into: the spec has a reader ignore those, and we keep them (review finding R7). A type with its own
  converter is invisible to it, which is why `V1ContentConverter` checks its parts itself.
- **A record's own unknown fields live beside its payload in a document**: `MetaEnvelopeUnknownFields`,
  `TrajectoryWithSteps.EnvelopeUnknownFields`, and `Step.EnvelopeUnknownFields` (`[JsonIgnore]`, on the step
  so it moves with it). `Records()` puts them back. The round-trip tests go through the streaming reader and
  never saw this path; `ReviewRegressionTests` does.
- **Files are opened to be shared**: the writer lets readers in (`FileShare.Read`), and `AtifReader.Open` and
  the documents' `Load(path)` let a writer go on (`FileShare.ReadWrite`). A reader whose constructor throws
  closes what it owns.
- `review/` is another agent's workspace (an adversarial review, 2026-12-26). Not ours to edit, stage or
  ignore; it is excluded from the build. Its findings R1 to R6 are fixed and held by `ReviewRegressionTests`.
- gzip is told by its first bytes, on a stream that can seek. `.zst` is not read (no codec in the BCL).

## Checked against the Python SDK

`atif` 2.0.0 (PyPI) is a second witness, never the definition (`../keaton/project/brief.md`, "How the SDK
is tested"). On 2026-12-26, 35 documents read and written by Atif.Net (upstream's valid cases and examples,
and twelve real sessions up to 6 MB) were each given to `atif diff` against the original (no differences)
and to `atif validate` (the same findings as the original). Run by hand; not yet a test.

The upgrade, the same day: every `trajectory.json` in `../auspex/bank` (3,759, all v1.7) upgrades with no
finding but the assumed id, in about two seconds. Of a sample of 94 (every 40th): `atif validate` passes all
94; `atif migrate --to v2` on the 19 that have an id gives a document `atif diff` finds no different from
ours (it refuses the other 75, which have none); and `atif migrate --to v1` on all 94 of ours gives back the
original v1 file, nulls aside. So a file upgraded here downgrades there.
