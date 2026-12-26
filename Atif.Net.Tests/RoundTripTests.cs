namespace Atif.Net.Tests;

/// <summary>
/// Every valid v2 document in upstream's suite, read and written again, says what it said, and the models have a
/// property for every field in it. This is how the hand-written models are held to the schema.
/// </summary>
public class RoundTripTests
{
    public static TheoryData<string> Documents
    {
        get
        {
            var files = new List<string>();
            foreach (var suite in new[] { "v2/events/valid", "v2/trajectories/valid", "v2/consolidation", "v2/hydration", "v2/migration" })
                foreach (var directory in Conformance.Cases(suite))
                    files.AddRange(Directory.GetFiles(directory, "*.jsonl").Order(StringComparer.Ordinal));
            files.AddRange(Directory.GetFiles(Path.Combine(Conformance.Root, "..", "spec", "v2.0", "examples"), "*.jsonl").Order(StringComparer.Ordinal));
            return [.. files.Select(f => Path.GetRelativePath(Path.Combine(Conformance.Root, ".."), f).Replace('\\', '/'))];
        }
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void A_valid_document_survives_reading_and_writing(string file)
    {
        var path = Path.Combine(Conformance.Root, "..", file);

        var rewritten = Rewritten.Of(path);

        // A later minor's records are skipped, as the spec has a reader do, and its fields are kept and not modelled:
        // that case is what UnknownFields is for.
        var later = file.Contains("forward-compat");
        var original = later ? string.Join('\n', File.ReadLines(path).Where(KnownRecord)) : File.ReadAllText(path);

        Assert.Null(JsonSame.Difference(original, rewritten.Text));
        if (later) Assert.NotEmpty(rewritten.UnknownFields());
        else Assert.Empty(rewritten.UnknownFields());
    }

    static bool KnownRecord(string line)
    {
        using var json = System.Text.Json.JsonDocument.Parse(line);
        return json.RootElement.GetProperty("type").GetString() is "meta" or "event" or "session" or "trajectory" or "step" or "extension";
    }
}
