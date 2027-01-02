using Recorder.Core.Ports;
using Recorder.Core.Search;

namespace Recorder.Core.Replay;

/// <summary>The messages that the user chose, in the order of the recording.</summary>
internal sealed class MessageSelection
{
    private readonly Func<long, int, MessageParts, IEnumerable<StoredMessage>> _read;

    private MessageSelection(IRecordingReader reader, long count, Func<long, int, MessageParts, IEnumerable<StoredMessage>> read) =>
        (Reader, Count, _read) = (reader, count, read);

    public IRecordingReader Reader { get; }

    public long Count { get; }

    public static MessageSelection Of(RecordingSearch search) => new(search.Reader, search.Status.Matches, search.Read);

    public static MessageSelection Of(IRecordingReader reader, long number) =>
        new(reader, 1, (from, _, parts) => from == 0 ? reader.Read([number], parts) : []);

    /// <summary>Reads some messages and keeps nothing open. Empty only after the last one.</summary>
    /// <param name="from">Is moved behind the messages that were read.</param>
    /// <param name="maxBytes">Stops after the message that reaches this size.</param>
    /// <exception cref="IOException">The recording cannot be read, or messages are missing.</exception>
    public List<StoredMessage> Read(ref long from, int count, long maxBytes, MessageParts parts)
    {
        var result = new List<StoredMessage>();
        long bytes = 0;
        foreach (var message in _read(from, count, parts))
        {
            result.Add(message);
            bytes += message.Size;
            if (bytes >= maxBytes)
            {
                break;
            }
        }

        if (result.Count == 0 && from < Count)
        {
            throw new IOException("Messages are missing.");
        }

        from += result.Count;
        return result;
    }
}
