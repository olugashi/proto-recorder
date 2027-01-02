using MessageTransport;

namespace Recorder.Core.Replay;

/// <summary>What to replay: all messages of a recording that match the conditions, or a single one.</summary>
/// <param name="Number">The number of a single message, or null.</param>
public sealed record ReplaySource(string RecordingId, IReadOnlyList<string> Conditions, long? Number = null);

/// <summary>What the user sees before the start. The replay uses exactly these messages.</summary>
/// <param name="TransportKind">Only a connection of this kind can send them.</param>
public sealed record ReplaySummary(string Id, string RecordingId, string RecordingName, string TransportKind, IReadOnlyList<ReplayGroup> Types);

/// <param name="TypeName">Null for the messages that are not in the ICD.</param>
/// <param name="Addresses">The most frequent ones.</param>
/// <param name="AddressCount">The number of all different addresses.</param>
public sealed record ReplayGroup(
    string? TypeName, long Messages, DateTimeOffset First, DateTimeOffset Last, IReadOnlyList<AddressGroup> Addresses, int AddressCount);

public sealed record AddressGroup(Address Address, long Messages);

/// <param name="SummaryId">The summary that the user saw.</param>
/// <param name="ConnectionName">The name that the user confirmed.</param>
/// <param name="ConnectionSettings">The settings of the connection at that time.</param>
/// <param name="Messages">The number of messages that the user confirmed.</param>
/// <param name="IncludeUnrecognized">Also sends messages that are not in the ICD.</param>
public sealed record ReplayRequest(
    string SummaryId, string ConnectionId, string ConnectionName, IReadOnlyDictionary<string, string> ConnectionSettings, long Messages,
    bool IncludeUnrecognized, ReplayTiming Timing, IReadOnlyList<Replacement> Replacements);

/// <summary>Sends to another address.</summary>
/// <param name="TypeName">Null for all messages. A replacement for one type is stronger.</param>
/// <param name="Address">Only the parts that change. The others stay as they were recorded.</param>
public sealed record Replacement(string? TypeName, Address Address);
