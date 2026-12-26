using System.Text.Json;

namespace Atif.Net;

/// <summary>Writes an ATIF v2 document a record at a time: one line each, UTF-8, the meta record first.</summary>
public sealed class AtifWriter(Stream stream, bool leaveOpen = false) : IDisposable
{
    static readonly byte[] NewLine = "\n"u8.ToArray();
    static readonly JsonWriterOptions Options = new() { Encoder = AtifJson.Encoder };

    bool _started;

    /// <summary>Creates the file, or empties it. A reader may open it while it is being written.</summary>
    public static AtifWriter Create(string path) => new(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read));

    /// <summary>Starts an events stream: the header a writer must give before anything else.</summary>
    public static MetaRecord EventsHeader(DateTimeOffset? createTime = null) => Header("events", createTime);

    public static MetaRecord TrajectoriesHeader(DateTimeOffset? createTime = null) => Header("trajectories", createTime);

    public void Write(AtifRecord record)
    {
        if (!_started && record is not MetaRecord)
            throw new InvalidOperationException("An ATIF v2 document starts with its meta record.");
        _started = true;

        using (var json = new Utf8JsonWriter(stream, Options)) AtifJson.Write(json, record);
        stream.Write(NewLine);
    }

    public void Write(IEnumerable<AtifRecord> records)
    {
        foreach (var record in records) Write(record);
    }

    /// <summary>For a live events stream: what was written is on disk for whoever is reading along.</summary>
    public void Flush() => stream.Flush();

    public void Dispose()
    {
        if (leaveOpen) stream.Flush();
        else stream.Dispose();
    }

    static MetaRecord Header(string documentType, DateTimeOffset? createTime) => new()
    {
        Meta = new() { SchemaVersion = "ATIF-v2.0", DocumentType = documentType, CreateTime = createTime is { } at ? Timestamp.From(at) : null },
    };
}
