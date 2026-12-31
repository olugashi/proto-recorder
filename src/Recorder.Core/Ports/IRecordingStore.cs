using System.Text.Json.Nodes;
using MessageTransport;
using Recorder.Core.Icd;

namespace Recorder.Core.Ports;

/// <summary>
/// All recordings. Several threads can use it. An operation on a recording that does not exist returns the issue
/// <c>recording-missing</c>, and one that is being written returns <c>recording-in-use</c>.
/// </summary>
public interface IRecordingStore
{
    /// <summary>Newest first. A recording that cannot be read is in the list, with <see cref="RecordingInfo.Damaged"/>.</summary>
    IReadOnlyList<RecordingInfo> List();

    /// <exception cref="IOException">The recording cannot be created.</exception>
    IRecordingWriter Create(NewRecording recording);

    /// <summary>Opens a recording to read it. It can be deleted while a reader exists.</summary>
    Outcome<IRecordingReader> Open(string id);

    Issue? Update(string id, string name, string description);

    Issue? Delete(string id);

    /// <summary>The recording as one file, which <see cref="ImportAsync"/> accepts. The caller disposes the stream.</summary>
    Outcome<Stream> Export(string id);

    /// <summary>Checks and adds a file. It can come from another person, so nothing in it is trusted.</summary>
    Task<Outcome<RecordingInfo>> ImportAsync(Stream file, CancellationToken ct);
}

/// <summary>Writes one recording. One thread at a time.</summary>
public interface IRecordingWriter : IDisposable
{
    string Id { get; }

    long FileSize { get; }

    /// <summary>Free space where the recording is stored.</summary>
    long FreeSpace { get; }

    /// <summary>Adds the entries, which are safe when this returns, also if the computer stops.</summary>
    /// <exception cref="IOException">The entries were not stored. The earlier ones are safe.</exception>
    void Append(IReadOnlyList<RecordingEntry> entries);

    /// <summary>Ends the recording.</summary>
    /// <param name="problem">Why it ended, if the user did not stop it.</param>
    void Complete(DateTimeOffset time, Issue? problem);
}

/// <param name="Connection">Name of the connection, without its settings.</param>
public sealed record NewRecording(string Name, string Connection, string TransportKind, DateTimeOffset Started, IcdCatalog Icd);

public abstract record RecordingEntry(DateTimeOffset Time);

/// <param name="TypeName">The type in the ICD, or null if the message was not recognized.</param>
public sealed record RecordedMessage(DateTimeOffset Time, string? TypeName, TransportMessage Message) : RecordingEntry(Time);

/// <summary>Messages are missing here.</summary>
/// <param name="Time">The end of the gap, which is also its position between the messages.</param>
/// <param name="Lost">At least so many. Zero if the number is not known.</param>
public sealed record RecordedGap(DateTimeOffset Time, DateTimeOffset From, GapKind Kind, long Lost, string Reason) : RecordingEntry(Time);

public enum GapKind
{
    Disconnected,

    /// <summary>The messages came faster than they could be stored.</summary>
    Overload,

    /// <summary>An address appeared, and the first messages came before it could be received.</summary>
    AddressAppeared,
}

/// <param name="Ended">Time of the last change, if the recording was not completed.</param>
/// <param name="Completed">False while it is recorded, and after a crash.</param>
/// <param name="Damaged">The file cannot be read. Only the ID and the file size are known.</param>
public sealed record RecordingInfo(
    string Id, string Name, string Description, string Connection, string TransportKind, string IcdName, string IcdVersion,
    DateTimeOffset Started, DateTimeOffset Ended, long Messages, long Gaps, long FileSize, bool Completed, Issue? Problem, bool Damaged);
