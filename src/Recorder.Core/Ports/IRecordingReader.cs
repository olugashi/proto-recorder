using Recorder.Core.Icd;

namespace Recorder.Core.Ports;

/// <summary>
/// Reads one recording. The messages have the numbers 1 to <see cref="RecordingInfo.Messages"/>, in the order of their
/// time. Several threads can use it. It keeps nothing open between the calls.
/// </summary>
/// <remarks>Every method throws <see cref="IOException"/> if the recording cannot be read.</remarks>
public interface IRecordingReader
{
    RecordingInfo Info { get; }

    /// <summary>The ICD at the time of the recording.</summary>
    IcdCatalog Icd { get; }

    /// <summary>The names of the ICD messages that occur.</summary>
    IReadOnlyList<string> Types { get; }

    /// <summary>The first gaps, in their order.</summary>
    IReadOnlyList<StoredGap> Gaps(int count);

    /// <summary>Reads consecutive messages, one at a time.</summary>
    /// <param name="parts">What is needed. The other parts are empty.</param>
    IEnumerable<StoredMessage> Read(long from, long count, MessageParts parts);

    /// <summary>Reads single messages, in the given order. A number that does not exist is left out.</summary>
    IEnumerable<StoredMessage> Read(IReadOnlyList<long> numbers, MessageParts parts);

    /// <summary>For each time, the number of the first message at or after it. One more than the last number if there is none.</summary>
    IReadOnlyList<long> FirstAt(IReadOnlyList<DateTimeOffset> times);
}

[Flags]
public enum MessageParts
{
    None = 0,
    Properties = 1,
    Body = 2,
    All = Properties | Body,
}

/// <param name="Size">Bytes of the content, also if it was not read.</param>
public sealed record StoredMessage(long Number, RecordedMessage Recorded, int Size);

/// <param name="AfterMessage">The number of the message before the gap. Zero if it is before the first message.</param>
public sealed record StoredGap(long AfterMessage, RecordedGap Gap);
