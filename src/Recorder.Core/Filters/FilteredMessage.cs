using System.Text.Json.Nodes;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Filters;

/// <summary>All levels of one message. The content is decoded only when it is needed.</summary>
/// <param name="size">Bytes of the content, also if the content was not read.</param>
internal sealed class FilteredMessage(RecordedMessage recorded, IcdMessage? message, int size, IcdCatalog icd, IMessageCodec codec) : IFilterFields
{
    private DecodedMessage? _decoded;

    /// <summary>Null if the message is not in the ICD.</summary>
    public DecodedMessage? Decoded => message is null ? null : _decoded ??= codec.Decode(icd, message.TypeName, recorded.Message.Body);

    public static long Microseconds(DateTimeOffset time) => (time - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond;

    public bool TryGet(FieldPath path, out JsonNode? value)
    {
        switch (path.Level)
        {
            case null:
                value = null;
                return Decoded is { } decoded && path.TryGet(decoded.Content, out value);
            case MessageLevel.Property:
                return path.TryGet(recorded.Message.Properties, out value);
            case MessageLevel.Address:
                value = recorded.Message.Address.Parts.GetValueOrDefault(path.First ?? "");
                return value is not null;
            default:
                value = path.Level switch
                {
                    MessageLevel.Module => message?.Module,
                    MessageLevel.Message => message?.Name,
                    MessageLevel.Sender => message?.Sender,
                    MessageLevel.Receiver => message?.Receiver,
                    MessageLevel.Time => Microseconds(recorded.Time),
                    MessageLevel.Size => size,
                    MessageLevel.Hint => recorded.Message.TypeHint,
                    MessageLevel.Recognized => message is not null,
                    MessageLevel.Damaged => Decoded?.Error is not null,
                    _ => null,
                };
                return value is not null;
        }
    }
}
