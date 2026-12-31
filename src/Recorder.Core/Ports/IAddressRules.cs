using Recorder.Core.Messages;

namespace Recorder.Core.Ports;

/// <summary>
/// What the parts of an address mean on one kind of transport. The functions depend only on their parameters, and
/// several threads can use them.
/// </summary>
public interface IAddressRules
{
    /// <summary>
    /// Says how well a received address fits an address of the ICD, which can contain wildcards. Zero means that it
    /// does not fit. A higher number is a better match.
    /// </summary>
    int Match(Address pattern, Address received);

    /// <summary>The part of an address that can be the name of the message, or null.</summary>
    string? MessageName(Address received);
}
