namespace Atif.Net.Tests;

/// <summary>conformance/v2/reader: a damaged or forward-compatible input, and what a lenient reader writes back.</summary>
public class ReaderConformanceTests
{
    public static TheoryData<string> Cases => [.. Conformance.Cases("v2/reader").Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reads_and_writes_back_what_upstream_expects(string name)
    {
        var directory = Conformance.At(name);
        var input = Directory.GetFiles(directory, "input.*").Single();
        var expected = Directory.GetFiles(directory, "expected.*").Single();

        var rewritten = Rewritten.Of(input);

        Assert.Null(JsonSame.Difference(File.ReadAllText(expected), rewritten.Text));
        Assert.Equal(Conformance.Rules(directory).Order(), rewritten.Findings.Select(f => f.Rule).Distinct().Order());
    }
}
