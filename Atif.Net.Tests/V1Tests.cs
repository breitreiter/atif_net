using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Atif.Net.Tests;

/// <summary>conformance/v1/valid: every v1 document upstream calls valid is read, written back the same, and upgraded.</summary>
public class V1Tests
{
    public static TheoryData<string> Valid => [.. Conformance.Cases("v1/valid").Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Valid))]
    public void Reads_and_writes_back_the_same(string name)
    {
        var path = Path.Combine(Conformance.At(name), "input.json");
        var trajectory = V1Trajectory.Load(path);

        using var written = new MemoryStream();
        trajectory.Save(written);

        // A null is as good as absent in v1, and is not written.
        using var original = JsonDocument.Parse(WithoutNulls(JsonNode.Parse(File.ReadAllText(path)))!.ToJsonString());
        using var again = JsonDocument.Parse(Encoding.UTF8.GetString(written.ToArray()));
        Assert.Null(JsonSame.Difference(original.RootElement, again.RootElement));
        Assert.Empty(Rewritten.Unknown(trajectory));
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public void Upgrades_to_a_document_that_reads_back(string name)
    {
        var directory = Conformance.At(name);
        var document = V1Trajectory.Load(Path.Combine(directory, "input.json")).Upgrade(new() { Resolver = V1UpgradeOptions.FilesIn(directory) });

        var text = HydrationConformanceTests.Text(document);
        var reread = AtifTrajectoriesDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(text)));

        Assert.Empty(reread.Findings);
        Assert.Null(JsonSame.Difference(text, HydrationConformanceTests.Text(reread.Hydrate())));
        Assert.All(document.Trajectories, t => Assert.Equal(Enumerable.Range(1, t.Steps.Count), t.Steps.Select(s => s.StepId!.Value)));
    }

    [Fact]
    public void A_v1_file_loads_as_a_v2_document()
    {
        var document = AtifTrajectoriesDocument.Load(Conformance.At("v2/migration/forward-continuation-chain/input.json"));

        // Its continuation file is beside it, not under refs/, so the reference is left as one and said so.
        Assert.Equal("ATIF-v2.0", document.Meta.SchemaVersion);
        Assert.Equal(3, document.Trajectories.Single().Steps.Count);
        Assert.Contains(document.Findings, f => f.Rule == "migration-unresolved-external-ref");
    }

    [Fact]
    public void A_v1_stream_with_no_id_of_its_own_is_given_one()
    {
        const string json = """{"schema_version":"ATIF-v1.7","agent":{"name":"nb","version":"0.9.0"},"steps":[{"step_id":1,"source":"user","message":"hi"}]}""";

        Assert.Throws<AtifFormatException>(() => V1Trajectory.Parse(json).Upgrade());

        var document = AtifTrajectoriesDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Assert.Equal("trajectory", document.Trajectories.Single().TrajectoryId);
        Assert.Empty(document.Sessions);
        Assert.Contains(document.Findings, f => f.Rule == "reader-assumed-trajectory-id");
    }

    [Fact]
    public void A_reference_outside_the_directory_is_not_followed()
    {
        var resolver = V1UpgradeOptions.FilesIn(Conformance.At("v2/migration/forward-continuation-chain/refs"));

        Assert.NotNull(resolver("summarization-1.json"));
        Assert.Null(resolver("../input.json"));
        Assert.Null(resolver(Conformance.At("v2/migration/forward-continuation-chain/input.json")));
    }

    [Fact]
    public void A_result_for_a_call_the_step_did_not_make_is_kept()
    {
        var trajectory = V1Trajectory.Parse("""
            {"schema_version":"ATIF-v1.4","session_id":"s","agent":{"name":"a","version":"1"},"steps":[
              {"step_id":1,"source":"agent","message":"hi","tool_calls":[{"tool_call_id":"c1","function_name":"f","arguments":{}}],
               "observation":{"results":[{"source_call_id":"c1","content":"one"},{"source_call_id":"nope","content":"two"}]}}]}
            """);

        var document = trajectory.Upgrade();

        var actions = document.Trajectories.Single().Steps.Single().Actions!;
        Assert.Equal(["one", "two"], actions.Select(a => a.OutputText));
        Assert.Contains(document.Findings, f => f.Rule == "v1-invalid-tool-or-observation");
    }

    [Theory]
    [InlineData("2026-10-30", "2026-10-30T00:00:00Z", true)]
    [InlineData("2026-10-30T12:00", "2026-10-30T12:00:00Z", true)]
    [InlineData("2026-10-30T12:00:00.123456789", "2026-10-30T12:00:00.123456789Z", true)]
    [InlineData("2026-10-30T14:05:00+02:00", "2026-10-30T12:05:00Z", false)]
    [InlineData("2026-10-30T12:06:00+0000", "2026-10-30T12:06:00Z", false)]
    [InlineData("2026-10-30T12:00:00.500Z", "2026-10-30T12:00:00.500Z", false)]
    [InlineData("2016-12-31T23:59:60Z", "2016-12-31T23:59:60Z", false)]
    public void A_v1_timestamp_becomes_utc(string written, string utc, bool naive) =>
        Assert.Equal((utc, naive), V1Timestamp.Normalize(written));

    [Fact]
    public void What_is_not_a_timestamp_is_refused() =>
        Assert.Throws<AtifFormatException>(() => V1Timestamp.Normalize("yesterday"));

    static JsonNode? WithoutNulls(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.Where(p => p.Value is not null).Select(p => KeyValuePair.Create(p.Key, WithoutNulls(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(WithoutNulls)]),
        _ => node?.DeepClone(),
    };
}

/// <summary>conformance/v1/invalid: not validated here, but none may fail with anything but the one exception.</summary>
public class V1InvalidTests
{
    public static TheoryData<string> Invalid => [.. Conformance.Cases("v1/invalid").Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Reads_and_upgrades_or_fails_as_a_format_error(string name)
    {
        var path = Directory.GetFiles(Conformance.At(name), "*.json").Single(f => Path.GetFileName(f) != "case.json");
        try { AtifTrajectoriesDocument.Load(path); }
        catch (AtifFormatException e) { Assert.StartsWith("v1-invalid-", e.Rule); }
    }
}
