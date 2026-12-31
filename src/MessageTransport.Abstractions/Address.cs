namespace MessageTransport;

/// <summary>
/// Where a message is sent to. The names of the parts belong to the transport. Other code can compare and
/// show the parts, but does not interpret them.
/// </summary>
public sealed record Address(IReadOnlyDictionary<string, string> Parts)
{
    public bool Equals(Address? other) =>
        other is not null && Parts.Count == other.Parts.Count
        && Parts.All(p => other.Parts.TryGetValue(p.Key, out var value) && value == p.Value);

    public override int GetHashCode() =>
        Parts.Aggregate(0, (hash, part) => hash ^ HashCode.Combine(part.Key, part.Value));
}
