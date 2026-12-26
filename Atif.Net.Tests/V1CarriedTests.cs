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
