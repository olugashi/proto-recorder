using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Recording;
using Recorder.Core.Search;

namespace Recorder.Core.Tests;

internal sealed class MemorySettings : ISettingsStore
{
    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _secrets =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();

    public IReadOnlyList<Connection> Connections { get; private set; } = [];

    public IReadOnlyList<SavedPlan> Plans { get; private set; } = [];

    public IReadOnlyList<SavedFilter> Filters { get; private set; } = [];

    public IReadOnlyDictionary<string, string> SecretsOf(string connectionId) =>
        _secrets.GetValueOrDefault(connectionId) ?? new Dictionary<string, string>();

    public void WriteConnections(
        IReadOnlyList<Connection> connections, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> secrets) =>
        (Connections, _secrets) = (connections, secrets);

    public void WritePlans(IReadOnlyList<SavedPlan> plans) => Plans = plans;

    public void WriteFilters(IReadOnlyList<SavedFilter> filters) => Filters = filters;
}

internal sealed class MemoryCatalog(IcdCatalog? icd) : ICatalogStore
{
    public IcdCatalog? Read() => icd;

    public void Write(IcdCatalog icd)
    {
    }
}

internal sealed class NoLoader : IIcdLoader
{
    public Outcome<IcdCatalog> Load(ReadOnlyMemory<byte> file, IcdIdentity? identity) => new Issue("icd-file-invalid");
}

/// <summary>Keeps one recording, and can fail or run out of space.</summary>
internal sealed class MemoryRecordings : IRecordingStore, IRecordingWriter
{
    private readonly List<RecordingEntry> _entries = [];

    public List<RecordingEntry> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public IEnumerable<RecordedMessage> Messages => Entries.OfType<RecordedMessage>();

    public string Id => "1";

    public long FileSize => 5;

    public long FreeSpace { get; set; } = long.MaxValue;

    public string? Error { get; set; }

    public (DateTimeOffset Time, Issue? Problem)? End { get; private set; }

    public bool Disposed { get; private set; }

    public NewRecording? Created { get; private set; }

    public IRecordingWriter Create(NewRecording recording)
    {
        Created = recording;
        return this;
    }

    public void Append(IReadOnlyList<RecordingEntry> entries)
    {
        if (Error is not null)
        {
            throw new IOException(Error);
        }

        lock (_entries)
        {
            _entries.AddRange(entries);
        }
    }

    public void Complete(DateTimeOffset time, Issue? problem) => End = (time, problem);

    public void Dispose() => Disposed = true;

    public IReadOnlyList<RecordingInfo> List() => throw new NotSupportedException();

    public Issue? Update(string id, string name, string description) => throw new NotSupportedException();

    public Issue? Delete(string id) => throw new NotSupportedException();

    public Outcome<IRecordingReader> Open(string id) => throw new NotSupportedException();

    public Outcome<Stream> Export(string id) => throw new NotSupportedException();

    public Task<Outcome<RecordingInfo>> ImportAsync(Stream file, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class MemoryHistory : ISendHistory
{
    public List<SentEntry> Entries { get; } = [];

    public bool Full { get; set; }

    public void Write(SentEntry entry)
    {
        if (Full)
        {
            throw new IOException("The disk is full.");
        }

        Entries.Add(entry);
    }

    public IReadOnlyList<SentEntry> Latest(int count) => Entries;
}
