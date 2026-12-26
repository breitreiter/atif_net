using System.Text.Json;

namespace Atif.Net.Tests;

/// <summary>conformance/v2/migration: an ATIF v1.x trajectory, and the v2 document upstream says it becomes.</summary>
public class MigrationConformanceTests
{
    public static TheoryData<string> Cases => [.. Conformance.Cases("v2/migration").Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Upgrades_to_what_upstream_expects(string name)
    {
        var directory = Conformance.At(name);
        var document = Upgraded(directory);

        Assert.Null(SemanticSame.Difference(File.ReadAllText(Path.Combine(directory, "expected.atif.jsonl")), HydrationConformanceTests.Text(document), privateV1Keys: false));
        Assert.Equal(Conformance.Rules(directory).Order(), document.Findings.Select(f => f.Rule).Distinct().Order());
    }

    /// <summary>
    /// Past what the suite asks: the keys upstream's SDK keeps for itself under the v1 extension, which its
    /// downgrade reads. Agreeing on them is what lets a document upgraded here be downgraded there.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Agrees_with_upstream_on_its_own_round_trip_keys(string name)
    {
        var directory = Conformance.At(name);
        var difference = SemanticSame.Difference(File.ReadAllText(Path.Combine(directory, "expected.atif.jsonl")), HydrationConformanceTests.Text(Upgraded(directory)));

        // Upstream's v1 model rewrites "audio/mp3" as it parses, so its upgrade never sees the alias. Ours does, and says so.
        if (name.EndsWith("/v1.8-audio")) Assert.Contains("original_media_type", difference);
        else Assert.Null(difference);
    }

    static AtifTrajectoriesDocument Upgraded(string directory)
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "case.json")));
        string? Setting(string key) => settings.RootElement.TryGetProperty(key, out var value) ? value.GetString() : null;
        var refs = Path.Combine(directory, "refs");

        return V1Trajectory.Load(Path.Combine(directory, "input.json")).Upgrade(new()
        {
            TrajectoryId = Setting("trajectory_id"),
            ParentTrajectoryId = Setting("parent_trajectory_id"),
            Resolver = Directory.Exists(refs) ? V1UpgradeOptions.FilesIn(refs) : null,
        });
    }
}
