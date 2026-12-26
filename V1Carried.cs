using System.Text.Json.Nodes;

namespace Atif.Net;

/// <summary>
/// What the upgrade from ATIF v1 kept that v2 has no field for, read back from the
/// <c>com.harborframework.v1</c> extension. All of it is null on a document that was written as v2.
/// </summary>
public static class V1Carried
{
    public const string Namespace = "com.harborframework.v1";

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

    /// <summary>True for an action the upgrade made to hold a v1 result that answered no tool call.</summary>
    public static bool IsV1UnaskedResult(this AtifAction action) => action.V1()?["synthetic_observation"] is JsonValue made && made.TryGetValue<bool>(out var yes) && yes;
}
