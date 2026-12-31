using System.Text.Unicode;
using System.Text;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Icd;

/// <summary>
/// The values of one message while it is read. A structure can occur more than once in the bytes, and its parts then
/// belong together, so the values are collected first and converted later.
/// </summary>
internal sealed class MessageValues(IcdType type, string path, int depth)
{
    private readonly Dictionary<int, object> _values = [];

    public IcdType Type => type;

    public string Path => path;

    /// <summary>1 for the message itself, and one more for each structure around this one.</summary>
    public int Depth => depth;

    /// <summary>
    /// A simple value, the <see cref="WireReader"/> of a field with bytes, a <see cref="MessageValues"/>, a list of them, or null if the field is not in the bytes.
    /// </summary>
    public object? this[int number] => _values.GetValueOrDefault(number);

    public T Get<T>(int number, T missing) => _values.GetValueOrDefault(number) is T value ? value : missing;

    public IReadOnlyList<object> List(int number) => Get<List<object>>(number, []);

    public void Read(WireReader reader, IcdCatalog icd, DecodeLog log)
    {
        if (depth > MessageCodec.MaxDepth)
        {
            throw new WireException(DecodeErrorCode.TooDeep, reader.Position);
        }

        while (!reader.AtEnd)
        {
            var (number, wire) = reader.Tag();
            var field = type.Fields.FirstOrDefault(f => f.Number == number);
            var expected = field is null ? wire : WireTypeOf(field.Kind);
            if (field is null || (wire != expected && !(field.Repeated && wire == WireType.LengthDelimited)))
            {
                log.Unknown.Add(new UnknownField(path, number, reader.Skip(number, wire, depth)));
                continue;
            }

            if (field.OneOf is not null)
            {
                // Only the last field of the group counts.
                foreach (var other in type.Fields.Where(f => f.OneOf == field.OneOf && f.Number != number))
                {
                    _values.Remove(other.Number);
                }
            }

            if (field.Kind == FieldKind.Message)
            {
                Structure(field, icd).Read(reader.Part(), icd, log);
            }
            else if (!field.Repeated)
            {
                _values[number] = Simple(field.Kind, ref reader, log);
            }
            else if (wire == expected)
            {
                ListOf(number).Add(Simple(field.Kind, ref reader, log));
            }
            else
            {
                // A packed list: all values without their number.
                var part = reader.Part();
                while (!part.AtEnd)
                {
                    ListOf(number).Add(Simple(field.Kind, ref part, log));
                }
            }
        }
    }

    private List<object> ListOf(int number)
    {
        if (_values.GetValueOrDefault(number) is not List<object> list)
        {
            _values[number] = list = [];
        }

        return list;
    }

    private MessageValues Structure(IcdField field, IcdCatalog icd)
    {
        var fieldPath = path == "" ? field.Name : $"{path}.{field.Name}";
        if (field.Repeated)
        {
            var list = ListOf(field.Number);
            var item = new MessageValues(icd.Types[field.TypeName!], $"{fieldPath}[{list.Count}]", depth + 1);
            list.Add(item);
            return item;
        }

        if (_values.GetValueOrDefault(field.Number) is not MessageValues value)
        {
            _values[field.Number] = value = new MessageValues(icd.Types[field.TypeName!], fieldPath, depth + 1);
        }

        return value;
    }

    private static WireType WireTypeOf(FieldKind kind) => kind switch
    {
        FieldKind.Double or FieldKind.Fixed64 or FieldKind.SFixed64 => WireType.Fixed64,
        FieldKind.Float or FieldKind.Fixed32 or FieldKind.SFixed32 => WireType.Fixed32,
        FieldKind.String or FieldKind.Bytes or FieldKind.Message => WireType.LengthDelimited,
        _ => WireType.Varint,
    };

    private static object Simple(FieldKind kind, ref WireReader reader, DecodeLog log) => kind switch
    {
        FieldKind.Double => BitConverter.UInt64BitsToDouble(reader.Fixed64()),
        FieldKind.Float => BitConverter.UInt32BitsToSingle(reader.Fixed32()),
        FieldKind.Int32 or FieldKind.Enum => (int)reader.Varint(),
        FieldKind.Int64 => (long)reader.Varint(),
        FieldKind.UInt32 => (uint)reader.Varint(),
        FieldKind.UInt64 => reader.Varint(),
        FieldKind.SInt32 => ZigZag((uint)reader.Varint()),
        FieldKind.SInt64 => ZigZag(reader.Varint()),
        FieldKind.Fixed32 => reader.Fixed32(),
        FieldKind.Fixed64 => reader.Fixed64(),
        FieldKind.SFixed32 => (int)reader.Fixed32(),
        FieldKind.SFixed64 => (long)reader.Fixed64(),
        FieldKind.Bool => reader.Varint() != 0,
        FieldKind.String => Text(reader.Part(), log),
        FieldKind.Bytes => reader.Part(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Damaged text does not hide the other fields. Its bad characters are replaced, and the error is kept.</summary>
    private static string Text(WireReader reader, DecodeLog log)
    {
        var bytes = reader.Rest().Span;
        if (!Utf8.IsValid(bytes))
        {
            log.Error ??= new DecodeError(DecodeErrorCode.InvalidText, reader.Position);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static int ZigZag(uint value) => (int)(value >> 1) ^ -(int)(value & 1);

    private static long ZigZag(ulong value) => (long)(value >> 1) ^ -(long)(value & 1);
}

/// <summary>What is noticed while a message is read.</summary>
internal sealed class DecodeLog
{
    public List<UnknownField> Unknown { get; } = [];

    public DecodeError? Error { get; set; }
}
