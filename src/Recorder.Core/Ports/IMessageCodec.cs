using System.Text.Json.Nodes;
using Recorder.Core.Icd;

namespace Recorder.Core.Ports;

/// <summary>Converts the bytes of a message to values. It can be used by several threads.</summary>
public interface IMessageCodec
{
    /// <summary>
    /// Decodes as much as possible. Damaged content gives an error and the fields before the damage. It never throws
    /// because of the content.
    /// </summary>
    /// <param name="typeName">A key of <see cref="IcdCatalog.Types"/>.</param>
    DecodedMessage Decode(IcdCatalog icd, string typeName, ReadOnlyMemory<byte> body);
}

/// <param name="Content">
/// The Protocol Buffers JSON form with the field names of the ICD. Fields with a default value are included.
/// Filters use the same form. Structures can be 100 levels deep, so a JSON serializer needs a higher limit than usual.
/// </param>
/// <param name="Unknown">Fields that are not in the ICD, from all levels.</param>
public sealed record DecodedMessage(JsonObject Content, IReadOnlyList<UnknownField> Unknown, DecodeError? Error);

/// <param name="Path">Path of the structure that contains the field. Empty for the message itself.</param>
/// <param name="Bytes">The value as it is in the message, without its number and length.</param>
public sealed record UnknownField(string Path, int Number, ReadOnlyMemory<byte> Bytes);

/// <param name="Position">Index of the first byte that could not be read, from the start of the message.</param>
public sealed record DecodeError(DecodeErrorCode Code, int Position);

public enum DecodeErrorCode
{
    /// <summary>The message ends in the middle of a value.</summary>
    Truncated,

    /// <summary>The bytes are not Protocol Buffers.</summary>
    Invalid,

    /// <summary>A text is not valid UTF-8. The other fields are complete.</summary>
    InvalidText,

    /// <summary>Structures are inside each other too often.</summary>
    TooDeep,
}
