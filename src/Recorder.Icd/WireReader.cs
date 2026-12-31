using System.Buffers.Binary;
using Recorder.Core.Ports;

namespace Recorder.Icd;

internal enum WireType
{
    Varint = 0,
    Fixed64 = 1,
    LengthDelimited = 2,
    StartGroup = 3,
    EndGroup = 4,
    Fixed32 = 5,
}

/// <summary>
/// Reads the parts of a Protocol Buffers message, and knows its position. <c>CodedInputStream</c> does not tell where
/// the damage is.
/// </summary>
internal struct WireReader(ReadOnlyMemory<byte> data, int start, int end)
{
    public int Position { get; private set; } = start;

    public readonly bool AtEnd => Position >= end;

    public ulong Varint()
    {
        var first = Position;
        ulong result = 0;
        for (var shift = 0; shift < 70; shift += 7)
        {
            var next = Take(1).Span[0];
            result |= shift < 64 ? (ulong)(next & 0x7F) << shift : 0;
            if (next < 0x80)
            {
                return result;
            }
        }

        throw new WireException(DecodeErrorCode.Invalid, first);
    }

    public uint Fixed32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4).Span);

    public ulong Fixed64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8).Span);

    public (int Number, WireType Type) Tag()
    {
        var first = Position;
        // The generated classes also use only the lower 32 bits.
        var tag = (uint)Varint();
        var number = tag >> 3;
        if (number == 0 || (tag & 7) > 5)
        {
            throw new WireException(DecodeErrorCode.Invalid, first);
        }

        return ((int)number, (WireType)(tag & 7));
    }

    /// <summary>Reads a length, of which the lower 32 bits count, and returns a reader for that part.</summary>
    public WireReader Part()
    {
        var start = Position;
        var length = (int)Varint();
        if (length < 0)
        {
            throw new WireException(DecodeErrorCode.Invalid, start);
        }

        var first = Position;
        Take(length);
        return new WireReader(data, first, Position);
    }

    public readonly ReadOnlyMemory<byte> Rest() => data[Position..end];

    /// <summary>Skips the value of a field, and returns its bytes. The length of a text or structure is not included.</summary>
    public ReadOnlyMemory<byte> Skip(int number, WireType type, int depth)
    {
        var first = Position;
        switch (type)
        {
            case WireType.Varint:
                Varint();
                break;
            case WireType.Fixed64:
                Take(8);
                break;
            case WireType.Fixed32:
                Take(4);
                break;
            case WireType.LengthDelimited:
                return Part().Rest();
            case WireType.StartGroup:
                return SkipGroup(number, depth);
            default:
                throw new WireException(DecodeErrorCode.Invalid, first);
        }

        return data[first..Position];
    }

    private ReadOnlyMemory<byte> SkipGroup(int number, int depth)
    {
        var first = Position;
        if (depth > MessageCodec.MaxDepth)
        {
            throw new WireException(DecodeErrorCode.TooDeep, first);
        }

        while (true)
        {
            var last = Position;
            var (inner, type) = Tag();
            if (type != WireType.EndGroup)
            {
                Skip(inner, type, depth + 1);
            }
            else if (inner == number)
            {
                return data[first..last];
            }
            else
            {
                throw new WireException(DecodeErrorCode.Invalid, last);
            }
        }
    }

    private ReadOnlyMemory<byte> Take(int length)
    {
        if (length > end - Position)
        {
            throw new WireException(DecodeErrorCode.Truncated, Position);
        }

        var result = data.Slice(Position, length);
        Position += length;
        return result;
    }
}

internal sealed class WireException(DecodeErrorCode code, int position) : Exception
{
    public DecodeError Error { get; } = new(code, position);
}
