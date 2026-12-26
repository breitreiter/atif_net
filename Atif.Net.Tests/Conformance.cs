using System.Text.Json;

namespace Atif.Net.Tests;

/// <summary>Upstream's conformance suite (vendor/atif, a submodule), as folders of cases.</summary>
static class Conformance
{
    public static readonly string Root = Find();

    public static IEnumerable<string> Cases(string suite) =>
        Directory.GetDirectories(Path.Combine(Root, suite)).Order(StringComparer.Ordinal);

    public static string Name(string caseDirectory) => Path.GetRelativePath(Root, caseDirectory).Replace('\\', '/');

    public static string At(string name) => Path.Combine(Root, name);

    /// <summary>The rule slugs a case expects, from its case.json; none when it has no such file.</summary>
    public static string[] Rules(string caseDirectory)
    {
        var file = Path.Combine(caseDirectory, "case.json");
        if (!File.Exists(file)) return [];
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        return json.RootElement.TryGetProperty("rules", out var rules) ? [.. rules.EnumerateArray().Select(r => r.GetString()!)] : [];
    }

    static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "vendor", "atif", "conformance");
            if (File.Exists(Path.Combine(candidate, "rules.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("vendor/atif/conformance is not here. Run: git submodule update --init");
    }
}
