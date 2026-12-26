using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>
/// What the upgrade from ATIF v1 kept that v2 has no field for, read back from the
/// <c>com.harborframework.v1</c> extension. The extras are null on a document that was written as v2.
/// <see cref="V1CallId"/> and <see cref="HadV1Result"/> fall back to the action's own id and output, so one
/// reader serves both; they answer for a v2 action too, and so do not show that a document came from v1.
/// </summary>
public static class V1Carried
{
    public const string Namespace = "com.harborframework.v1";

    static readonly string[] ResultMarks = ["has_empty_observation_result", "observation_extra", "observation_content_was_string", "observation_content_was_empty_list", "subagent_trajectory_ref", "observation_results"];

    /// <summary>Everything the upgrade kept on this object, under the names the ATIF migration spec gives them.</summary>
    public static JsonObject? V1(this AtifExtensible of) => of.Extensions?[Namespace] as JsonObject;

    /// <summary>The v1 object's own <c>extra</c>: a trajectory's, a step's, an agent's or a metrics object's.</summary>
    public static JsonObject? V1Extra(this AtifExtensible of) => of.V1()?["extra"] as JsonObject;

    /// <summary>The <c>extra</c> of the v1 tool call this action was.</summary>
    public static JsonObject? V1CallExtra(this AtifAction action) => action.V1()?["tool_call_extra"] as JsonObject;

    /// <summary>
    /// The <c>extra</c> of the v1 observation result this action's output was. Null when the call had several
    /// results: each one's is then under <c>observation_results</c> in <see cref="V1"/>.
    /// </summary>
    public static JsonObject? V1ResultExtra(this AtifAction action) => action.V1()?["observation_extra"] as JsonObject;

    /// <summary>
    /// The id v1 knew this action by: the tool call's id (which the upgrade changes only when two calls shared
    /// one), or for a result that answered no call, the id it named, if it named one.
    /// </summary>
    public static string? V1CallId(this AtifAction action) =>
        action.IsV1UnaskedResult() ? action.V1()?["unresolved_source_call_id"]?.ToString()
        : action.V1()?["original_tool_call_id"]?.ToString() ?? action.ActionId;

    /// <summary>
    /// Whether the v1 tool call this action was had an observation result, even one with no content. An action
    /// with no output and none of the upgrade's marks of a result is a call nothing answered. An action made to
    /// hold a result nobody asked for is one, whatever it held.
    /// </summary>
    public static bool HadV1Result(this AtifAction action) =>
        action.Output is not null || action.IsV1UnaskedResult() || action.V1() is { } kept && ResultMarks.Any(kept.ContainsKey);

    /// <summary>True for an action the upgrade made to hold a v1 result that answered no tool call.</summary>
    public static bool IsV1UnaskedResult(this AtifAction action) => action.V1()?["synthetic_observation"] is JsonValue made && made.TryGetValue<bool>(out var yes) && yes;
}
