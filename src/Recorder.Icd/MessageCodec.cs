using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Icd;

/// <summary>
/// Decodes messages from the ICD as data. The generated classes are not needed, so a recording can be opened without
/// running code. See docs/decisions/0002-decode-from-definitions.md.
/// </summary>
public sealed class MessageCodec : IMessageCodec
{
    /// <summary>The same limit as in Google.Protobuf.</summary>
    internal const int MaxDepth = 100;

    public DecodedMessage Decode(IcdCatalog icd, string typeName, ReadOnlyMemory<byte> body)
    {
        var values = new MessageValues(icd.Types[typeName], "", 1);
        var log = new DecodeLog();
        try
        {
            values.Read(new WireReader(body, 0, body.Length), icd, log);
        }
        catch (WireException ex)
        {
            // The rest cannot be read, so this is worse than a damaged text before it.
            log.Error = ex.Error;
        }

        // Creating the content also reads the messages inside google.protobuf.Any, so it comes before the log is used.
        var content = new JsonForm(icd, log).Fields(values);
        return new DecodedMessage(content, log.Unknown, log.Error);
    }
}
