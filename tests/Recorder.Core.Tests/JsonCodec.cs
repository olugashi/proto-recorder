using System.Text.Json.Nodes;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Tests;

/// <summary>The bytes are JSON. Anything else is damaged.</summary>
internal sealed class JsonCodec : IMessageCodec
{
    public DecodedMessage Decode(IcdCatalog icd, string typeName, ReadOnlyMemory<byte> body)
    {
        try
        {
            return new DecodedMessage(JsonNode.Parse(body.Span)!.AsObject(), [], null);
        }
        catch (System.Text.Json.JsonException)
        {
            return new DecodedMessage([], [], new DecodeError(DecodeErrorCode.Invalid, 0));
        }
    }
}
