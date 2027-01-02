using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Tests;

/// <summary>Has only the given recording.</summary>
internal sealed class OneRecording(IRecordingReader reader) : IRecordingStore
{
    public Outcome<IRecordingReader> Open(string id) => Outcome<IRecordingReader>.Of(reader);

    public IReadOnlyList<RecordingInfo> List() => throw new NotSupportedException();

    public IRecordingWriter Create(NewRecording recording) => throw new NotSupportedException();

    public Issue? Update(string id, string name, string description) => throw new NotSupportedException();

    public Issue? Delete(string id) => throw new NotSupportedException();

    public Outcome<Stream> Export(string id) => throw new NotSupportedException();

    public Task<Outcome<RecordingInfo>> ImportAsync(Stream file, CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>Returns only the parts that were asked for, so that a wrong request is noticed.</summary>
internal sealed class MemoryReader(RecordedMessage[] messages) : IRecordingReader
{
    public string? Error { get; set; }

    public RecordingInfo Info { get; } = new(
        "1", "Morning", "", "", "memory", "", "", messages[0].Time, messages[^1].Time, messages.Length, 0, 0, true, null, false);

    public IcdCatalog Icd { get; } = Create();

    public IReadOnlyList<string> Types => [];

    public IReadOnlyList<StoredGap> Gaps(int count) => [];

    public IEnumerable<StoredMessage> Read(long from, long count, MessageParts parts) =>
        Read([.. Enumerable.Range((int)from, (int)count).Select(n => (long)n)], parts);

    public IEnumerable<StoredMessage> Read(IReadOnlyList<long> numbers, MessageParts parts) =>
        Error is not null ? throw new IOException(Error) : numbers.Where(n => n <= messages.Length).Select(n =>
        {
            var recorded = messages[n - 1];
            return new StoredMessage(n, recorded with
            {
                Message = recorded.Message with
                {
                    Properties = parts.HasFlag(MessageParts.Properties) ? recorded.Message.Properties : [],
                    Body = parts.HasFlag(MessageParts.Body) ? recorded.Message.Body : default,
                },
            }, recorded.Message.Body.Length);
        });

    public IReadOnlyList<long> FirstAt(IReadOnlyList<DateTimeOffset> times) =>
        [.. times.Select(t => (long)messages.TakeWhile(m => m.Time < t).Count() + 1)];

    private static IcdCatalog Create()
    {
        var icd = TestIcd.WithFields(TestIcd.Message("shop.v1.Order", null, null));
        return icd with { Messages = [icd.Messages[0] with { Sender = "kitchen", Receiver = "display" }, .. icd.Messages.Skip(1)] };
    }
}
