namespace Atif.Net.Tests;

/// <summary>
/// The reader does not validate, so an invalid document may read. What it may not do is fail with anything but
/// an <see cref="AtifFormatException"/> that names a rule.
/// </summary>
public class InvalidInputTests
{
    public static TheoryData<string> Cases =>
        [.. Conformance.Cases("v2/events/invalid").Concat(Conformance.Cases("v2/trajectories/invalid")).Select(Conformance.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void An_invalid_document_reads_or_is_refused_by_rule(string name)
    {
        var input = Directory.GetFiles(Conformance.At(name), "input.*").Single();
        try { Rewritten.Of(input); }
        catch (AtifFormatException e) { Assert.False(string.IsNullOrEmpty(e.Rule)); }
    }
}
