using System.Text;

namespace Atif.Net.Tests;

public class WriterTests
{
    [Fact]
    public void A_document_starts_with_its_meta_record()
    {
        using var writer = new AtifWriter(new MemoryStream());
        Assert.Throws<InvalidOperationException>(() => writer.Write(new StepRecord { TrajectoryId = "t", Step = new() { Source = "user" } }));
    }

    [Fact]
    public void An_event_is_one_line_in_the_spec_s_names_with_unset_fields_left_out()
    {
        var stream = new MemoryStream();
        using (var writer = new AtifWriter(stream, leaveOpen: true))
        {
            writer.Write(AtifWriter.EventsHeader());
            writer.Write(new EventRecord
            {
                TrajectoryId = "run-1",
                Event = new()
                {
                    EventId = "ev-1",
                    Timestamp = new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.FromHours(-5)),
                    Step = new() { Source = "user", Content = [ContentPart.OfText("Run the tests — <now>, s'il vous plaît.")] },
                },
            });
        }

        Assert.Equal(
            """
            {"type":"meta","meta":{"schema_version":"ATIF-v2.0","document_type":"events"}}
            {"type":"event","trajectory_id":"run-1","event":{"event_id":"ev-1","timestamp":"2026-12-26T14:00:00Z","step":{"source":"user","content":[{"type":"text","text":"Run the tests — <now>, s'il vous plaît."}]}}}

            """.ReplaceLineEndings("\n"),
            Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Theory]
    [InlineData("2026-10-30T10:00:00.500Z")]
    [InlineData("2026-10-30T12:00:00+02:00")]
    public void A_timestamp_is_written_as_it_was_read(string text)
    {
        var timestamp = new Timestamp(text);
        Assert.Equal(text, timestamp.Text);
        Assert.Equal(new DateTimeOffset(2026, 10, 30, 10, 0, 0, TimeSpan.Zero).Date, timestamp.Value.UtcDateTime.Date);
    }

    [Fact]
    public void A_trajectories_document_loads_with_each_step_under_its_trajectory()
    {
        var document = AtifTrajectoriesDocument.Load(Path.Combine(Conformance.At("v2/consolidation/subagent-parent-action-id"), "expected.atif.jsonl"));

        Assert.Equal(["traj-root", "traj-sub-1"], document.Trajectories.Select(t => t.TrajectoryId));
        Assert.Equal([3, 1], document.Trajectories.Select(t => t.Steps.Count));
        Assert.Equal("traj-root", Assert.Single(document.Roots).TrajectoryId);
        var spawn = document.Find("traj-root")!.Steps[1].Actions![0];
        Assert.Equal("traj-sub-1", spawn.Canonical!.Subagent!.TrajectoryId);
        Assert.Equal("No issues found.", spawn.OutputText);
    }
}
