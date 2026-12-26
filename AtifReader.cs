using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Atif.Net;

/// <summary>
/// Reads an ATIF v2 document a record at a time, leniently: what the spec lets a reader recover from is recovered
/// and noted in <see cref="Findings"/>; anything else is an <see cref="AtifFormatException"/>.
/// </summary>
public sealed class AtifReader : IDisposable
{
    const string CurrentVersion = "ATIF-v2.0";

    readonly StreamReader _reader;
    readonly List<Finding> _findings = [];
    string? _line;
    int _lineNumber;

    public AtifFormat Format { get; }

    /// <summary>The document's header. Made up, as the spec allows, for an events stream that has none.</summary>
    public DocumentMeta Meta { get; }

    public IReadOnlyList<Finding> Findings => _findings;

    public AtifReader(Stream stream, bool leaveOpen = false)
    {
        _reader = new StreamReader(Unzipped(stream), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: false, leaveOpen: leaveOpen);

        var first = NextLine() ?? throw new AtifFormatException("invalid-document-framing", "The document is empty.");
        if (first.StartsWith('\uFEFF'))
        {
            first = first[1..];
            _findings.Add(new("reader-stripped-bom", Severity.Info, "A byte order mark at the start was dropped.", 1));
        }

        Format = AtifFormatDetection.Detect(first, out var parsed);
        using (parsed)
        {
            if (Format == AtifFormat.V1) { Meta = new(); _line = first; return; }

            if (parsed!.RootElement.GetProperty("type").GetString() == "meta")
            {
                Meta = ((MetaRecord)Record(parsed.RootElement, "meta", 1)!).Meta;
                _line = NextLine();
            }
            else
            {
                Meta = new() { SchemaVersion = CurrentVersion, DocumentType = "events" };
                _findings.Add(new("reader-headerless-stream", Severity.Info, "The events stream has no meta record; one was assumed.", 1));
                _line = first;
            }
        }
    }

    public static AtifReader Open(string path) => new(File.OpenRead(path));

    /// <summary>Everything from line 1 on, unread: a v1 document is not read by the line.</summary>
    internal string RestOfText() => _line + "\n" + _reader.ReadToEnd();

    /// <summary>Every record after the header, in the order written.</summary>
    public IEnumerable<AtifRecord> Records()
    {
        if (Format == AtifFormat.V1)
            throw new NotSupportedException("This is an ATIF v1.x document, which is one JSON value and has no records. Read it with V1Trajectory.Load, or with AtifTrajectoriesDocument.Load, which upgrades it to v2.");

        while (_line is { } line)
        {
            var number = _lineNumber;
            var next = NextLine();
            _line = next;
            if (string.IsNullOrWhiteSpace(line)) continue;

            if (Parse(line, number, last: next is null) is not { } parsed) yield break;

            using (parsed)
            {
                var root = parsed.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new AtifFormatException("invalid-document-framing", "The line is not a JSON object.", number);
                var type = root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";

                if (type == "meta")
                {
                    var again = ((MetaRecord)Record(root, type, number)!).Meta;
                    if (Format != AtifFormat.V2Events || again.SchemaVersion != Meta.SchemaVersion || again.DocumentType != Meta.DocumentType)
                        throw new AtifFormatException("invalid-meta-header", "A second meta record that does not agree with the first.", number);
                    _findings.Add(new("reader-repeated-meta", Severity.Info, "A repeated meta record was left out: two streams joined.", number));
                    continue;
                }

                if (Record(root, type, number) is { } record) yield return record;
                else _findings.Add(new("reader-skipped-unknown-record", Severity.Info, $"A record of type '{type}' is not one this reader knows, and was left out.", number));
            }
        }
    }

    public void Dispose() => _reader.Dispose();

    JsonDocument? Parse(string line, int number, bool last)
    {
        try { return JsonDocument.Parse(line); }
        catch (JsonException) when (last && Format == AtifFormat.V2Events)
        {
            _findings.Add(new("reader-truncated-tail", Severity.Warning, "The last line is not whole JSON and was left out: a writer was cut off.", number));
            return null;
        }
        catch (JsonException e) { throw new AtifFormatException("invalid-json", "The line is not JSON.", number, e); }
    }

    static AtifRecord? Record(JsonElement root, string type, int number)
    {
        try { return AtifJson.Read(root, type); }
        catch (JsonException e) { throw new AtifFormatException("schema-violation", $"The {type} record is not of the shape ATIF gives it: {e.Message}", number, e); }
    }

    string? NextLine()
    {
        var line = _reader.ReadLine();
        if (line is not null) _lineNumber++;
        return line;
    }

    // gzip is told by its first two bytes, which needs a stream that can go back: a pipe is read as it is.
    static Stream Unzipped(Stream stream)
    {
        if (!stream.CanSeek) return stream;
        var start = stream.Position;
        int a = stream.ReadByte(), b = stream.ReadByte();
        stream.Position = start;
        return a == 0x1f && b == 0x8b ? new GZipStream(stream, CompressionMode.Decompress) : stream;
    }
}
