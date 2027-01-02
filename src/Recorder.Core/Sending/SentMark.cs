using MessageTransport;

namespace Recorder.Core.Sending;

/// <summary>The label of each message that this program sends, so that it is not taken for a real one.</summary>
internal static class SentMark
{
    private const string Name = "x-proto-recorder";

    public static TransportMessage Add(TransportMessage message, ITransport transport) => transport.WithLabel(message, Name, "sent");

    /// <summary>A recorded message can have the mark of an earlier replay.</summary>
    public static TransportMessage Remove(TransportMessage message, ITransport transport) =>
        IsOn(message, transport) ? transport.WithLabel(message, Name, null) : message;

    public static bool IsOn(TransportMessage message, ITransport transport) => transport.LabelOf(message, Name) is not null;
}
