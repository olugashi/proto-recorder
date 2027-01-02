namespace Recorder.Core.Ports;

/// <summary>Keeps what this program sent. Several threads can use it.</summary>
public interface ISendHistory
{
    /// <summary>Stores an entry. A later one with the same ID replaces it.</summary>
    /// <exception cref="IOException">The entry was not stored.</exception>
    void Write(SentEntry entry);

    /// <summary>Newest first.</summary>
    IReadOnlyList<SentEntry> Latest(int count);
}

/// <param name="Source">The name of the recording.</param>
/// <param name="Connection">The name of the connection.</param>
/// <param name="Planned">The number of messages that the user confirmed.</param>
/// <param name="Ended">Null while it runs, and after a crash.</param>
public sealed record SentEntry(
    string Id, DateTimeOffset Started, DateTimeOffset? Ended, string Source, string Connection, long Planned, SendCounts Counts);

/// <param name="Accepted">The transport accepted them, and somebody receives them.</param>
/// <param name="NoReceiver">Nobody receives their address.</param>
/// <param name="Refused">They did not arrive.</param>
/// <param name="NotConfirmed">It is not known whether they arrived.</param>
public sealed record SendCounts(long Accepted, long NoReceiver, long Refused, long NotConfirmed)
{
    public static SendCounts None { get; } = new(0, 0, 0, 0);
}
