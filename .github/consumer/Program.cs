// What CI runs against the packed package, installed the way a user installs it, before anything is published.
// It uses only the public API. A failure exits non-zero.
using System.Text;
using Atif.Net;

const string header = """{"type":"meta","meta":{"schema_version":"ATIF-v2.1","document_type":"trajectories"}}""";
const string body = """
    {"type":"trajectory","trajectory_id":"t","trajectory":{}}
    {"type":"step","trajectory_id":"t","step":{"step_id":1,"source":"user","content":[{"type":"text","text":"hello"}]}}
    """;
const string v1 = """{"schema_version":"ATIF-v1.7","session_id":"s","agent":{"name":"a","version":"1"},"extra":{"k":"v"},"steps":[{"step_id":1,"source":"user","message":"hello"}]}""";

var failed = 0;
void Check(string name, bool held)
{
    Console.WriteLine($"{(held ? "ok  " : "FAIL")} {name}");
    if (!held) failed++;
}

var document = AtifTrajectoriesDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(header + "\n" + body)));
Check("a v2 document loads", document.Trajectories is [{ Steps: [{ MessageText: "hello" }] }]);

using var saved = new MemoryStream();
document.Save(saved);
saved.Position = 0;
Check("and is read back after a save", AtifTrajectoriesDocument.Load(saved).Trajectories.Single().Steps.Count == 1);

Check("hydration runs", document.Hydrate().Trajectories.Count == 1);

var upgraded = V1Trajectory.Parse(v1).Upgrade();
Check("a v1 trajectory upgrades", upgraded.Trajectories is [{ Steps: [{ MessageText: "hello" }] }]);
Check("and its extra is carried", upgraded.Trajectories[0].Trajectory.V1Extra()?["k"]?.ToString() == "v");

var refused = false;
try { V1Trajectory.Parse("[]"); } catch (AtifFormatException) { refused = true; }
Check("what is not ATIF is refused with AtifFormatException", refused);

return failed;
