using Recorder.Core.Messages;
using Recorder.Core.Ports;

namespace Recorder.Core.Icd;

/// <summary>
/// Finds the ICD message of received traffic. The bytes of a Protocol Buffers message do not contain its type, so it
/// must come from outside. The order is the same as in proto-monitor:
/// the type that the sender wrote, the address in the ICD, the name in the address.
/// </summary>
public sealed class MessageRecognizer
{
    private readonly IAddressRules _rules;
    private readonly List<(IcdMessage Message, Address Address)> _addresses;
    private readonly Dictionary<string, IcdMessage> _byName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _structures;

    public MessageRecognizer(IcdCatalog icd, IAddressRules rules)
    {
        _rules = rules;
        _addresses = [.. icd.Messages.Where(m => m.Address is not null).Select(m => (m, m.Address!))];
        foreach (var message in icd.Messages)
        {
            _byName[message.Name] = message;
            _byName[message.TypeName] = message;
        }

        var sent = icd.Messages.Select(m => m.TypeName).ToHashSet(StringComparer.Ordinal);
        _structures = icd.Types.Keys.Where(name => !sent.Contains(name))
            .SelectMany(name => new[] { name, name[(name.LastIndexOf('.') + 1)..] })
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <param name="typeHint">The type that the sender wrote next to the message, or null.</param>
    public Recognition Recognize(Address address, string? typeHint)
    {
        // Also accepts the form type.googleapis.com/oven.v1.OvenReading.
        var typeName = typeHint?[(typeHint.LastIndexOf('/') + 1)..];
        if (Find(typeName) is { } byType)
        {
            return new Recognition(byType, null, []);
        }

        var byAddress = _addresses
            .Select(a => (a.Message, Rank: _rules.Match(a.Address, address)))
            .Where(a => a.Rank > 0)
            .GroupBy(a => a.Rank, a => a.Message)
            .MaxBy(g => g.Key)?.ToList() ?? [];
        if (byAddress.Count == 1)
        {
            return new Recognition(byAddress[0], null, []);
        }

        if (Find(_rules.MessageName(address)) is { } byAddressName)
        {
            return new Recognition(byAddressName, null, []);
        }

        return byAddress.Count > 1
            ? new Recognition(null, UnrecognizedReason.SeveralMessages, [.. byAddress.Select(m => m.Name)])
            : typeName is not null && _structures.Contains(typeName)
                ? new Recognition(null, UnrecognizedReason.Structure, [typeName])
                : new Recognition(null, UnrecognizedReason.UnknownAddress, []);
    }

    private IcdMessage? Find(string? name) => name is null ? null : _byName.GetValueOrDefault(name);
}

/// <param name="Reason">Null if the message was recognized.</param>
/// <param name="Names">The messages or the structure that the reason refers to.</param>
public sealed record Recognition(IcdMessage? Message, UnrecognizedReason? Reason, IReadOnlyList<string> Names);

public enum UnrecognizedReason
{
    /// <summary>No message of the ICD has this address.</summary>
    UnknownAddress,

    /// <summary>Several messages of the ICD have this address, and the sender did not write the type.</summary>
    SeveralMessages,

    /// <summary>The type that the sender wrote is only a part of other messages.</summary>
    Structure,
}
