namespace Atif.Net.Tests;

/// <summary>
/// Real documents, where there are some: every *.jsonl under the directory ATIF_CORPUS names is read and written
/// again. Off unless that is set, since a corpus is someone's sessions and is not in this repository.
/// </summary>
public class CorpusTests
{
    [Fact]
    public void Every_document_in_the_corpus_survives_reading_and_writing()
    {
        if (Environment.GetEnvironmentVariable("ATIF_CORPUS") is not { Length: > 0 } corpus) return;

        var files = Directory.GetFiles(corpus, "*.jsonl", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var rewritten = Rewritten.Of(file);
            var difference = JsonSame.Difference(File.ReadAllText(file), rewritten.Text);
            Assert.True(difference is null, $"{file}: {difference}");
            Assert.Empty(rewritten.UnknownFields());
            Assert.Empty(rewritten.Findings);
        }
    }
}
