using System.Text;
using System.Text.Json;

namespace Atif.Net.Tests;

/// <summary>conformance/v2/hydration: a trajectories document, and the same with its derived fields filled.</summary>
public class HydrationConformanceTests
{
    public static TheoryData<string> Cases => [.. Conformance.Cases("v2/hydration").Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Derives_what_upstream_expects(string name)
    {
        var directory = Conformance.At(name);
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "case.json")));
        var recompute = settings.RootElement.TryGetProperty("recompute", out var r) && r.GetBoolean();

        var document = AtifTrajectoriesDocument.Load(Path.Combine(directory, "input.atif.jsonl")).Hydrate(recompute);

        Assert.Null(SemanticSame.Difference(File.ReadAllText(Path.Combine(directory, "expected.atif.jsonl")), Text(document)));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Changes_nothing_the_second_time(string name)
    {
        var document = AtifTrajectoriesDocument.Load(Path.Combine(Conformance.At(name), "input.atif.jsonl")).Hydrate();
        var once = Text(document);

        Assert.Null(JsonSame.Difference(once, Text(document.Hydrate())));
    }

    internal static string Text(AtifTrajectoriesDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
