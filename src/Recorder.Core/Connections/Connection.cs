using MessageTransport;
using Recorder.Core.Icd;

namespace Recorder.Core.Connections;

/// <summary>A connection that the user defined, without its passwords.</summary>
/// <param name="Kind">The transport.</param>
/// <param name="MarkSent">Every sent message gets a mark. Off only for receivers that do not accept it.</param>
/// <param name="AllowSending">See docs/decisions/0005-sending-is-off-by-default.md.</param>
/// <param name="Addresses">Where the messages are sent to in this system, by full name, from a file of the user. They replace those of the ICD.</param>
public sealed record Connection(string Id, string Name, string Kind, bool AllowSending, IReadOnlyDictionary<string, string> Settings, bool MarkSent = true,
    IReadOnlyDictionary<string, Address>? Addresses = null)
{
    /// <summary>The ICD with the addresses of this connection.</summary>
    internal IcdCatalog Complete(IcdCatalog icd) => Addresses is null
        ? icd
        : icd with { Messages = [.. icd.Messages.Select(m => m with { Address = Addresses.GetValueOrDefault(m.TypeName) ?? m.Address })] };
}
