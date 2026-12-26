using System.Collections;
using System.Reflection;
using System.Text;

namespace Atif.Net.Tests;

/// <summary>A document read with <see cref="AtifReader"/> and written again with <see cref="AtifWriter"/>.</summary>
sealed class Rewritten
{
    public required string Text { get; init; }
    public required IReadOnlyList<Finding> Findings { get; init; }
    public required List<AtifRecord> Records { get; init; }

    public static Rewritten Of(string path)
    {
        using var reader = AtifReader.Open(path);
        var records = new List<AtifRecord> { new MetaRecord { Meta = reader.Meta } };
        records.AddRange(reader.Records());

        using var stream = new MemoryStream();
        using (var writer = new AtifWriter(stream, leaveOpen: true)) writer.Write(records);
        return new() { Text = Encoding.UTF8.GetString(stream.ToArray()), Findings = reader.Findings, Records = records };
    }

    /// <summary>Every field the models had no property for, as "Type.field". Empty when the models cover the document.</summary>
    public IEnumerable<string> UnknownFields() => Records.SelectMany(r => Unknown(r)).Distinct();

    internal static IEnumerable<string> Unknown(object? value)
    {
        switch (value)
        {
            case null or string or System.Text.Json.Nodes.JsonNode: yield break;
            case AtifObject o:
                foreach (var name in o.UnknownFields?.Keys ?? Enumerable.Empty<string>()) yield return $"{o.GetType().Name}.{name}";
                foreach (var property in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.Name != nameof(AtifObject.UnknownFields)))
                    foreach (var found in Unknown(property.GetValue(o))) yield return found;
                break;
            case V1Content c:
                foreach (var found in Unknown(c.Parts)) yield return found;
                break;
            case IDictionary d:
                foreach (var item in d.Values) foreach (var found in Unknown(item)) yield return found;
                break;
            case IEnumerable e:
                foreach (var item in e) foreach (var found in Unknown(item)) yield return found;
                break;
        }
    }
}
