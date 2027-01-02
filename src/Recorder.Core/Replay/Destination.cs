using MessageTransport;

namespace Recorder.Core.Replay;

/// <summary>Calculates the address to which a message is sent.</summary>
internal sealed class Destination(IReadOnlyList<Replacement> replacements)
{
    private readonly Address[] _all = [.. replacements.Where(r => r.TypeName is null).Select(r => r.Address)];
    private readonly ILookup<string, Address> _byType = replacements.Where(r => r.TypeName is not null).ToLookup(r => r.TypeName!, r => r.Address);

    public Address Of(string? typeName, Address recorded)
    {
        var changes = typeName is null ? _all : _all.Concat(_byType[typeName]);
        Dictionary<string, string>? parts = null;
        foreach (var (name, value) in changes.SelectMany(a => a.Parts))
        {
            (parts ??= recorded.Parts.ToDictionary())[name] = value;
        }

        return parts is null ? recorded : new Address(parts);
    }
}
