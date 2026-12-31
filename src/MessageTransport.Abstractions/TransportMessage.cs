using System.Text.Json.Nodes;

namespace MessageTransport;

/// <summary>A message as the transport delivers it.</summary>
/// <param name="TypeHint">The type that the sender wrote next to the message, or null.</param>
/// <param name="Properties">
/// Everything else that the transport delivers with a message. Only the transport knows the meaning. It must be able to
/// create the same properties again from this form.
/// </param>
/// <param name="Body">The original bytes. The receiver never changes or reuses them.</param>
public sealed record TransportMessage(Address Address, string? TypeHint, JsonObject Properties, ReadOnlyMemory<byte> Body);
