using System.Text.Json.Nodes;
using MessageTransport;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Search;

/// <param name="Types">The names of the ICD messages that occur.</param>
public sealed record OpenedRecording(RecordingInfo Recording, IcdCatalog Icd, IReadOnlyList<string> Types, IReadOnlyList<GapMark> Gaps);

/// <param name="AfterMessage">The number of the message before the gap, or 0.</param>
public sealed record GapMark(DateTimeOffset Time, DateTimeOffset From, GapKind Kind, long Lost, string Reason, long AfterMessage);

/// <param name="Matches">The number of matches so far.</param>
public sealed record SearchStatus(string Id, long Total, long Scanned, long Matches, bool Done, Issue? Problem);

public sealed record RowPage(long From, IReadOnlyList<Row> Rows);

/// <param name="Index">Position in the matches, from 0.</param>
/// <param name="Values">One value for each requested column. Null if the message does not have it.</param>
public sealed record Row(
    long Index, long Number, DateTimeOffset Time, string? TypeName, Address Address, string? Hint, int Size, bool Damaged, bool UnknownFields,
    IReadOnlyList<JsonNode?> Values);

/// <summary>Counts for parts of the time that have the same length.</summary>
public sealed record Timeline(DateTimeOffset From, DateTimeOffset To, IReadOnlyList<long> All, IReadOnlyList<long> Matches);

/// <summary>The index of a match. The number of matches if there is none.</summary>
public sealed record Position(long Index);

/// <param name="Content">Null if the message is not in the ICD.</param>
/// <param name="Body">At most the first 65,536 bytes.</param>
public sealed record MessageContent(
    long Number, DateTimeOffset Time, string? TypeName, Address Address, string? Hint, int Size, JsonObject Properties, JsonObject? Content,
    IReadOnlyList<UnknownField> Unknown, DecodeError? Error, ReadOnlyMemory<byte> Body);
