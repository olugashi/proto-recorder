namespace Recorder.Core.Connections;

/// <summary>A connection that the user defined, without its passwords.</summary>
/// <param name="Kind">The transport.</param>
/// <param name="MarkSent">Every sent message gets a mark. Off only for receivers that do not accept it.</param>
/// <param name="AllowSending">See docs/decisions/0005-sending-is-off-by-default.md.</param>
public sealed record Connection(string Id, string Name, string Kind, bool AllowSending, IReadOnlyDictionary<string, string> Settings, bool MarkSent = true);
