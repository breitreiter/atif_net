using System.Text;

namespace Atif.Net.Tests;

/// <summary>What the prepublication review of 2026-12-26 found (R1 to R6), each held here.</summary>
public class ReviewRegressionTests
{
    const string Header = """{"type":"meta","future":1,"meta":{"schema_version":"ATIF-v2.1","document_type":"trajectories"}}""";
    const string Trajectory = """{"type":"trajectory","trajectory_id":"t","future":7,"trajectory":{"nested_future":8}}""";
    const string StepOne = """{"type":"step","trajectory_id":"t","future":"one","step":{"step_id":1,"source":"user","content":[{"type":"text","text":"hello"}]}}""";
    const string StepTwo = """{"type":"step","trajectory_id":"t","future":"two","step":{"step_id":2,"source":"agent","content":[{"type":"text","text":"hi"}]}}""";

    static MemoryStream Data(params string[] lines) => new(Encoding.UTF8.GetBytes(string.Join('\n', lines)));

    // Read a record at a time and written straight back, as against loaded whole.
    static string Streamed(string text)
    {
        using var reader = new AtifReader(Data(text));
        using var stream = new MemoryStream();
        using (var writer = new AtifWriter(stream, leaveOpen: true)) writer.Write([new MetaRecord { Meta = reader.Meta, UnknownFields = reader.MetaEnvelopeUnknownFields }, .. reader.Records()]);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- R1: a document loaded and saved keeps the fields it does not know, on the records as well as in them ----

    [Fact]
    public void A_document_saved_keeps_unknown_fields_on_its_records()
    {
        var text = string.Join('\n', Header, Trajectory, StepOne, StepTwo);
        var document = AtifTrajectoriesDocument.Load(Data(text));

        Assert.Null(JsonSame.Difference(text, HydrationConformanceTests.Text(document)));
    }

    [Fact]
    public void Hydrating_drops_none_of_them()
    {
        var document = AtifTrajectoriesDocument.Load(Data(Header, Trajectory, StepOne, StepTwo)).Hydrate(recompute: true);
        var saved = HydrationConformanceTests.Text(document).Split('\n');

        Assert.Contains("\"future\":1", saved[0]);
        Assert.Contains("\"future\":7", saved[1]);
        Assert.Contains("\"nested_future\":8", saved[1]);
        Assert.Contains("\"future\":\"one\"", saved[2]);
        Assert.Contains("\"future\":\"two\"", saved[3]);
    }

    [Fact]
    public void A_step_moved_takes_its_record_fields_with_it()
    {
        var document = AtifTrajectoriesDocument.Load(Data(Header, Trajectory, StepOne, StepTwo));
        document.Trajectories[0].Steps.Reverse();

        var saved = HydrationConformanceTests.Text(document).Split('\n');
        Assert.Contains("\"future\":\"two\"", saved[2]);
        Assert.Contains("\"step_id\":2", saved[2]);
        Assert.Contains("\"future\":\"one\"", saved[3]);
    }

    // ---- R2: a null where an object or a list item must be is a format error, never a null reference ----

    [Theory]
    [InlineData("""{"type":"step","trajectory_id":"t","step":null}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"content":[null]}}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"actions":[null]}}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"actions":[{"action_id":"a","output":[null]}]}}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"actions":[{"action_id":"a","canonical":{"multi":{"actions":[null]}}}]}}""")]
    [InlineData("""{"type":"extension","extension":null}""")]
    public void A_null_in_a_trajectories_document_is_refused_on_its_line(string line)
    {
        var e = Assert.Throws<AtifFormatException>(() => AtifTrajectoriesDocument.Load(Data(Header, Trajectory, line)).Hydrate());

        Assert.Equal("schema-violation", e.Rule);
        Assert.Equal(3, e.Line);
    }

    [Theory]
    [InlineData("""{"type":"meta","meta":null}""")]
    [InlineData("""{"type":"event","trajectory_id":"t","event":null}""")]
    [InlineData("""{"type":"event","trajectory_id":"t","event":{"event_id":"e","step":{"content":[null]}}}""")]
    public void A_null_in_an_events_document_is_refused_on_its_line(string line)
    {
        var header = Header.Replace("trajectories", "events");
        var e = Assert.Throws<AtifFormatException>(() => AtifEventsDocument.Load(Data(header, line, header)));

        Assert.Equal("schema-violation", e.Rule);
        Assert.Equal(2, e.Line);
    }

    [Fact]
    public void A_null_inside_the_producers_own_json_is_kept()
    {
        const string step = """{"type":"step","trajectory_id":"t","step":{"step_id":1,"actions":[{"action_id":"a","arguments":{"items":[null,1]}}]}}""";
        var document = AtifTrajectoriesDocument.Load(Data(Header, Trajectory, step));

        Assert.Contains("\"items\":[null,1]", HydrationConformanceTests.Text(document));
    }

    [Theory]
    [InlineData("\"tool_calls\":[null]")]
    [InlineData("\"observation\":{\"results\":[null]}")]
    [InlineData("\"message\":[null]")]
    [InlineData("\"observation\":{\"results\":[{\"subagent_trajectory_ref\":[null]}]}")]
    public void A_null_in_a_v1_trajectory_is_refused(string field)
    {
        var json = """{"schema_version":"ATIF-v1.7","session_id":"s","agent":{"name":"a","version":"1"},"steps":[{"step_id":1,"source":"agent","message":"hello"}]}"""
            .Replace("\"step_id\"", field.StartsWith("\"message\"") ? "\"step_id\"" : field + ",\"step_id\"")
            .Replace("\"message\":\"hello\"", field.StartsWith("\"message\"") ? field : "\"message\":\"hello\"");

        var e = Assert.Throws<AtifFormatException>(() => V1Trajectory.Parse(json).Upgrade());
        Assert.StartsWith("v1-invalid-", e.Rule);
    }

    [Fact]
    public void A_null_step_or_subagent_in_a_v1_trajectory_is_refused()
    {
        Assert.Throws<AtifFormatException>(() => V1Trajectory.Parse("""{"schema_version":"ATIF-v1.7","session_id":"s","agent":{"name":"a","version":"1"},"steps":[null]}"""));
        Assert.Throws<AtifFormatException>(() => V1Trajectory.Parse("""{"schema_version":"ATIF-v1.7","session_id":"s","agent":{"name":"a","version":"1"},"steps":[],"subagent_trajectories":[null]}"""));
    }

    // ---- R7: the null check follows the models. What they do not know is not theirs to refuse ----

    [Fact]
    public void A_null_in_a_list_the_models_do_not_know_is_read_and_written_back()
    {
        var text = string.Join('\n',
            """{"type":"meta","future":[null],"meta":{"future":[null],"schema_version":"ATIF-v2.1","document_type":"trajectories","manifest":{"future":[null]}}}""",
            """{"type":"session","session_id":"s","future":[null],"session":{"future":[null,{"deeper":[null]}]}}""",
            """{"type":"trajectory","session_id":"s","trajectory_id":"t","future":[null],"trajectory":{"future":[[null]],"agent":{"name":"a","future":[null]}}}""",
            """{"type":"step","session_id":"s","trajectory_id":"t","future":[null],"step":{"step_id":1,"future":[null],"content":[{"type":"text","text":"x","future":[null]}],"actions":[{"action_id":"a","future":[null],"canonical":{"future":{"items":[null]}}}]}}""",
            """{"type":"extension","future":[null],"extension":{"namespace":"com.example","future":[null],"data":{"items":[null]}}}""");

        Assert.Null(JsonSame.Difference(text, Streamed(text)));
        Assert.Null(JsonSame.Difference(text, HydrationConformanceTests.Text(AtifTrajectoriesDocument.Load(Data(text)))));
    }

    [Fact]
    public void And_in_an_events_stream()
    {
        var text = string.Join('\n',
            """{"type":"meta","meta":{"schema_version":"ATIF-v2.1","document_type":"events","future":[null]}}""",
            """{"type":"event","trajectory_id":"t","future":[null],"event":{"event_id":"e","future":[null],"step":{"future":[null]}}}""");

        Assert.Null(JsonSame.Difference(text, Streamed(text)));
    }

    [Fact]
    public void And_in_a_v1_trajectory()
    {
        var trajectory = V1Trajectory.Parse("""{"schema_version":"ATIF-v1.7","session_id":"s","future":[null],"agent":{"name":"a","version":"1","future":[null],"extra":{"items":[null]}},"steps":[{"step_id":1,"source":"user","message":"hello","future":[null]}]}""");

        Assert.Single(trajectory.Upgrade().Trajectories);
    }

    [Theory]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"event_ids":[null]}}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"modified_fields":{"content":null}}}""")]
    [InlineData("""{"type":"step","trajectory_id":"t","step":{"step_id":1,"content":[{"type":"text","text":"x","modified_fields":{"text":{"redactions":[null]}}}]}}""")]
    public void A_null_deep_in_what_the_models_do_know_is_still_refused(string line) =>
        Assert.Equal("schema-violation", Assert.Throws<AtifFormatException>(() => AtifTrajectoriesDocument.Load(Data(Header, Trajectory, line))).Rule);

    // ---- R3: a reader that fails to start closes what it was given to own ----

    sealed class Tracked(byte[] bytes) : MemoryStream(bytes)
    {
        public bool Closed { get; private set; }
        protected override void Dispose(bool disposing) { Closed = true; base.Dispose(disposing); }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_reader_that_fails_on_line_one_closes_a_stream_it_owns_and_no_other(bool leaveOpen, bool closed)
    {
        var stream = new Tracked("[]"u8.ToArray());

        Assert.Throws<AtifFormatException>(() => new AtifReader(stream, leaveOpen));
        Assert.Equal(closed, stream.Closed);
    }

    [Fact]
    public void A_file_that_fails_to_open_as_atif_is_not_left_open()
    {
        var path = Path.Combine(Path.GetTempPath(), $"atif-{Guid.NewGuid():N}.jsonl");
        File.WriteAllText(path, "[]");
        try
        {
            Assert.Throws<AtifFormatException>(() => AtifReader.Open(path));
            // Nothing holds it: it can be opened for the writer's exclusive use.
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
        finally { File.Delete(path); }
    }

    // ---- R8: a gzip stream the caller made is the caller's; one the reader made is the reader's ----

    static byte[] Gzipped(string text)
    {
        using var bytes = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(bytes, System.IO.Compression.CompressionMode.Compress)) gzip.Write(Encoding.UTF8.GetBytes(text));
        return bytes.ToArray();
    }

    [Theory]
    [InlineData(Header + "\n" + Trajectory, false, false)]
    [InlineData(Header + "\n" + Trajectory, true, true)]
    [InlineData("[]", false, false)]
    [InlineData("[]", true, true)]
    public void A_gzip_stream_the_caller_made_is_closed_only_if_the_reader_owns_it(string text, bool leaveOpen, bool readable)
    {
        var under = new Tracked(Gzipped(text));
        using var mine = new System.IO.Compression.GZipStream(under, System.IO.Compression.CompressionMode.Decompress);

        try { using (var reader = new AtifReader(mine, leaveOpen)) _ = reader.Records().Count(); }
        catch (AtifFormatException) { }

        Assert.Equal(readable, mine.CanRead);
        Assert.Equal(!readable, under.Closed);
    }

    [Theory]
    [InlineData(Header + "\n" + Trajectory, false, true)]
    [InlineData(Header + "\n" + Trajectory, true, false)]
    [InlineData("[]", false, true)]
    [InlineData("[]", true, false)]
    public void A_gzipped_stream_the_reader_unwraps_is_closed_only_if_the_reader_owns_it(string text, bool leaveOpen, bool closed)
    {
        var stream = new Tracked(Gzipped(text));

        try { using (var reader = new AtifReader(stream, leaveOpen)) _ = reader.Records().Count(); }
        catch (AtifFormatException) { }

        Assert.Equal(closed, stream.Closed);
    }

    [Fact]
    public void Loading_a_document_from_a_callers_gzip_stream_leaves_it_open()
    {
        using var mine = new System.IO.Compression.GZipStream(new MemoryStream(Gzipped(Header + "\n" + Trajectory)), System.IO.Compression.CompressionMode.Decompress);

        Assert.Single(AtifTrajectoriesDocument.Load(mine).Trajectories);
        Assert.True(mine.CanRead);
    }

    // ---- R4: what a writer has flushed can be read while it is still writing ----

    [Fact]
    public void A_flushed_event_is_read_while_the_writer_is_open()
    {
        var path = Path.Combine(Path.GetTempPath(), $"atif-{Guid.NewGuid():N}.atif-e.jsonl");
        try
        {
            using var writer = AtifWriter.Create(path);
            writer.Write(AtifWriter.EventsHeader());
            writer.Write(new EventRecord { TrajectoryId = "t", Event = new() { EventId = "ev-1", Step = new() { Source = "user", Content = [ContentPart.OfText("hello")] } } });
            writer.Flush();

            using (var reader = AtifReader.Open(path))
                Assert.Equal("ev-1", Assert.IsType<EventRecord>(Assert.Single(reader.Records())).Event.EventId);
            Assert.Single(AtifEventsDocument.Load(path).Events);

            // And the writer goes on.
            writer.Write(new EventRecord { TrajectoryId = "t", Event = new() { EventId = "ev-2" } });
            writer.Flush();
            Assert.Equal(2, AtifEventsDocument.Load(path).Events.Count);
        }
        finally { File.Delete(path); }
    }

    // ---- R5: a directory is the same directory with a separator after it ----

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    public void A_v1_chain_resolves_whichever_way_its_directory_is_spelled(string suffix)
    {
        var directory = Conformance.At("v2/migration/forward-continuation-chain");
        var upgraded = V1Trajectory.Load(Path.Combine(directory, "input.json"))
            .Upgrade(new() { Resolver = V1UpgradeOptions.FilesIn(Path.Combine(directory, "refs") + suffix) });

        Assert.Empty(upgraded.Findings);
        Assert.Equal(4, upgraded.Trajectories[0].Steps.Count);
        Assert.Null(V1UpgradeOptions.FilesIn(Path.Combine(directory, "refs") + suffix)("../input.json"));
    }

    // ---- R6: the comparator the conformance tests lean on does not let a duplicate pass ----

    [Theory]
    [InlineData(Header)]
    [InlineData(Trajectory)]
    [InlineData(StepOne)]
    public void A_record_twice_is_not_the_same_as_once(string repeated)
    {
        var once = string.Join('\n', Header, Trajectory, StepOne);
        var twice = once + "\n" + repeated;

        Assert.Null(SemanticSame.Difference(once, once));
        Assert.Contains("more than once", SemanticSame.Difference(once, twice));
        Assert.Contains("more than once", SemanticSame.Difference(twice, once));
    }

    [Fact]
    public void Extension_records_of_one_namespace_may_repeat()
    {
        const string extension = """{"type":"extension","extension":{"namespace":"com.example","data":{"n":1}}}""";
        var text = string.Join('\n', Header, Trajectory, extension, extension);

        Assert.Null(SemanticSame.Difference(text, text));
    }
}
