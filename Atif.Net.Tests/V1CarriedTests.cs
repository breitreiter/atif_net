using Atif.Net;

namespace Atif.Net.Tests;

public class V1CarriedTests
{
    const string V1 = """
        {"schema_version": "ATIF-v1.7", "session_id": "s", "agent": {"name": "a", "version": "1", "extra": {"where": "agent"}},
         "extra": {"where": "trajectory"},
         "steps": [
           {"step_id": 1, "source": "user", "message": "go", "extra": {"where": "step"}},
           {"step_id": 2, "source": "agent", "message": "",
            "tool_calls": [{"tool_call_id": "c1", "function_name": "run", "arguments": {}, "extra": {"where": "call"}},
                           {"tool_call_id": "c2", "function_name": "wait", "arguments": {}},
                           {"tool_call_id": "c3", "function_name": "noop", "arguments": {}}],
            "observation": {"results": [{"source_call_id": "c1", "content": "ok", "extra": {"where": "result"}},
                                        {"source_call_id": "c3"},
                                        {"source_call_id": "gone", "content": "nobody asked", "extra": {"where": "unasked"}}]}}]}
        """;

    static readonly TrajectoryWithSteps Upgraded = V1Trajectory.Parse(V1).Upgrade().Trajectories.Single();

    static string? Where(System.Text.Json.Nodes.JsonObject? extra) => extra?["where"]?.ToString();

    [Fact]
    public void Each_v1_extra_is_read_from_the_object_it_was_on()
    {
        Assert.Equal("trajectory", Where(Upgraded.Trajectory.V1Extra()));
        Assert.Equal("agent", Where(Upgraded.Trajectory.Agent!.V1Extra()));
        Assert.Equal("step", Where(Upgraded.Steps[0].V1Extra()));
        var call = Upgraded.Steps[1].Actions![0];
        Assert.Equal("call", Where(call.V1CallExtra()));
        Assert.Equal("result", Where(call.V1ResultExtra()));
    }

    [Fact]
    public void A_result_no_call_asked_for_is_told_apart_and_keeps_its_extra()
    {
        var unasked = Upgraded.Steps[1].Actions!.Single(a => a.IsV1UnaskedResult());
        Assert.Equal("unasked", Where(unasked.V1ResultExtra()));
        Assert.Null(unasked.V1CallExtra());
    }

    [Fact]
    public void A_call_says_whether_v1_had_a_result_for_it_and_what_id_it_went_by()
    {
        var actions = Upgraded.Steps[1].Actions!;
        Assert.Equal(["c1", "c2", "c3", "gone"], actions.Select(a => a.V1CallId()));
        // Answered, never answered, answered with a result that held nothing, and a result nobody asked for.
        Assert.Equal([true, false, true, true], actions.Select(a => a.HadV1Result()));
    }

    // Review finding R9: a result nobody asked for that held nothing was told apart from no result at all.
    [Theory]
    [InlineData("{}", null)]
    [InlineData("""{"source_call_id": "gone"}""", "gone")]
    [InlineData("""{"content": ""}""", null)]
    public void An_empty_result_nobody_asked_for_is_still_a_result_before_and_after_a_save(string result, string? named)
    {
        var document = V1Trajectory.Parse("""
            {"schema_version": "ATIF-v1.7", "session_id": "s", "agent": {"name": "a", "version": "1"}, "steps": [
              {"step_id": 1, "source": "agent", "message": "", "observation": {"results": [RESULT]}}]}
            """.Replace("RESULT", result)).Upgrade();
        using var saved = new MemoryStream();
        document.Save(saved);
        saved.Position = 0;

        foreach (var read in new[] { document, AtifTrajectoriesDocument.Load(saved) })
        {
            var action = Assert.Single(read.Trajectories.Single().Steps.Single().Actions!);
            Assert.True(action.IsV1UnaskedResult());
            Assert.True(action.HadV1Result());
            Assert.Equal(named, action.V1CallId());
        }
    }

    [Fact]
    public void An_action_that_says_it_was_not_made_for_a_result_is_an_unanswered_call()
    {
        var action = new AtifAction
        {
            ActionId = "c",
            Extensions = new() { [V1Carried.Namespace] = new System.Text.Json.Nodes.JsonObject { ["synthetic_observation"] = false } },
        };

        Assert.False(action.IsV1UnaskedResult());
        Assert.False(action.HadV1Result());
        Assert.Equal("c", action.V1CallId());
    }

    // Review finding R11: the id and the result fall back to the action's own, so they answer for v2 as well.
    [Fact]
    public void An_action_written_as_v2_answers_with_its_own_id_and_output()
    {
        var action = new AtifAction { ActionId = "v2", Output = [ContentPart.OfText("ok")] };

        Assert.Equal("v2", action.V1CallId());
        Assert.True(action.HadV1Result());
        Assert.Null(action.V1());
        Assert.Null(action.V1ResultExtra());
        Assert.False(new AtifAction { ActionId = "v2" }.HadV1Result());
    }

    [Fact]
    public void A_document_written_as_v2_carries_nothing()
    {
        var step = new Step { StepId = 1, Source = "agent", Actions = [new AtifAction { Name = "run" }] };
        Assert.Null(step.V1());
        Assert.Null(step.V1Extra());
        Assert.Null(step.Actions[0].V1CallExtra());
        Assert.False(step.Actions[0].IsV1UnaskedResult());
    }
}
