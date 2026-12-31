using System.Globalization;
using System.Text.Json.Nodes;
using Recorder.Core.Icd;

namespace Recorder.Icd;

/// <summary>
/// Converts values to the Protocol Buffers JSON form, as proto-monitor shows it: with the field names of the ICD, and
/// with the fields that have their default value. The standard Google types have a short form, such as a date.
/// </summary>
internal sealed class JsonForm(IcdCatalog icd, DecodeLog log)
{
    private const string Google = "google.protobuf.";

    // The years 1 to 9999, which is the range of the standard type.
    private const long FirstSecond = -62135596800;
    private const long LastSecond = 253402300799;
    private const long LongestDuration = 315576000000;

    public JsonObject Fields(MessageValues message)
    {
        var result = new JsonObject();
        foreach (var field in message.Type.Fields.OrderBy(f => f.Number))
        {
            var value = message[field.Number];
            if (field.Map)
            {
                result[field.Name] = Map(message.List(field.Number));
            }
            else if (field.Repeated)
            {
                result[field.Name] = new JsonArray([.. message.List(field.Number).Select(v => Value(field, v))]);
            }
            else if (value is not null || !field.Optional)
            {
                result[field.Name] = Value(field, value);
            }
        }

        return result;
    }

    private JsonObject Map(IReadOnlyList<object> entries)
    {
        var result = new JsonObject();
        foreach (var entry in entries.Cast<MessageValues>())
        {
            var key = entry.Type.Fields.First(f => f.Number == 1);
            var value = entry.Type.Fields.First(f => f.Number == 2);
            // The last entry with the same key counts.
            result[Value(key, entry[1])!.ToString()] = entry[2] is null && value.Kind == FieldKind.Message
                ? Structure(new MessageValues(icd.Types[value.TypeName!], "", entry.Depth + 1))
                : Value(value, entry[2]);
        }

        return result;
    }

    /// <param name="value">Null for the default value.</param>
    private JsonNode? Value(IcdField field, object? value) => field.Kind switch
    {
        FieldKind.Message => Structure((MessageValues)value!),
        FieldKind.Enum => Enum(field.TypeName!, value is int number ? number : 0),
        FieldKind.String => (string?)value ?? "",
        FieldKind.Bytes => value is WireReader bytes ? Convert.ToBase64String(bytes.Rest().Span) : "",
        FieldKind.Bool => value is true,
        FieldKind.Double => value is double number ? Number(number) : 0,
        FieldKind.Float => value is not float number ? 0 : float.IsFinite(number) ? number : Number(number),

        // JavaScript cannot represent every number with 64 bits, so the standard form is a text.
        FieldKind.Int64 or FieldKind.UInt64 or FieldKind.SInt64 or FieldKind.Fixed64 or FieldKind.SFixed64 =>
            Convert.ToString(value ?? 0, CultureInfo.InvariantCulture),
        FieldKind.UInt32 or FieldKind.Fixed32 => value is uint number ? number : 0,
        _ => value is int number ? number : 0,
    };

    private static JsonNode Number(double number) =>
        double.IsNaN(number) ? "NaN"
        : double.IsPositiveInfinity(number) ? "Infinity"
        : double.IsNegativeInfinity(number) ? "-Infinity"
        : number;

    private JsonNode? Enum(string typeName, int number)
    {
        if (typeName == Google + "NullValue")
        {
            return null;
        }

        var name = icd.Enums[typeName].Values.FirstOrDefault(v => v.Number == number)?.Name;
        return name is null ? number : name;
    }

    private JsonNode? Structure(MessageValues message)
    {
        var name = message.Type.FullName;
        if (!name.StartsWith(Google, StringComparison.Ordinal))
        {
            return Fields(message);
        }

        return name[Google.Length..] switch
        {
            "Timestamp" => Timestamp(message.Get(1, 0L), message.Get(2, 0)) ?? Fields(message),
            "Duration" => Duration(message.Get(1, 0L), message.Get(2, 0)) ?? Fields(message),
            "FieldMask" => string.Join(',', message.List(1).Select(p => CamelCase((string)p))),
            "Struct" => Map(message.List(1)),
            "ListValue" => new JsonArray([.. message.List(1).Select(v => Structure((MessageValues)v))]),
            "Value" => message.Type.Fields.FirstOrDefault(f => message[f.Number] is not null) is { } set
                ? Value(set, message[set.Number])
                : null,
            "Any" => Any(message),
            "DoubleValue" or "FloatValue" or "Int64Value" or "UInt64Value" or "Int32Value" or "UInt32Value"
                or "BoolValue" or "StringValue" or "BytesValue" => Value(message.Type.Fields[0], message[1]),
            _ => Fields(message),
        };
    }

    /// <summary>Shows the content of the message inside, if the ICD contains its type.</summary>
    private JsonObject Any(MessageValues message)
    {
        var url = message.Get(1, "");
        var result = new JsonObject { ["@type"] = url };
        if (!icd.Types.TryGetValue(url[(url.LastIndexOf('/') + 1)..], out var type))
        {
            result["value"] = message[2] is WireReader bytes ? Convert.ToBase64String(bytes.Rest().Span) : "";
            return result;
        }

        var content = new MessageValues(type, message.Path, message.Depth + 1);
        try
        {
            if (message[2] is WireReader body)
            {
                content.Read(body, icd, log);
            }
        }
        catch (WireException ex)
        {
            log.Error ??= ex.Error;
        }

        var json = Structure(content);
        if (json is not JsonObject fields || type.FullName.StartsWith(Google, StringComparison.Ordinal))
        {
            result["value"] = json;
            return result;
        }

        fields.Insert(0, "@type", url);
        return fields;
    }

    /// <summary>Returns null if the value is outside the range of the standard type.</summary>
    private static JsonNode? Timestamp(long seconds, int nanos) =>
        seconds is < FirstSecond or > LastSecond || nanos is < 0 or > 999_999_999
            ? null
            : DateTime.UnixEpoch.AddSeconds(seconds).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
              + Fraction(nanos) + "Z";

    private static JsonNode? Duration(long seconds, int nanos) =>
        seconds is < -LongestDuration or > LongestDuration || nanos is < -999_999_999 or > 999_999_999
        || (long.Sign(seconds) * int.Sign(nanos)) < 0
            ? null
            : (seconds < 0 || nanos < 0 ? "-" : "") + Math.Abs(seconds).ToString(CultureInfo.InvariantCulture)
              + Fraction(Math.Abs(nanos)) + "s";

    /// <summary>Uses 0, 3, 6 or 9 digits.</summary>
    private static string Fraction(int nanos)
    {
        var digits = nanos.ToString("000000000", CultureInfo.InvariantCulture);
        return nanos == 0 ? ""
            : nanos % 1_000_000 == 0 ? $".{digits[..3]}"
            : nanos % 1_000 == 0 ? $".{digits[..6]}"
            : $".{digits}";
    }

    private static string CamelCase(string path) =>
        string.Join('.', path.Split('.').Select(part =>
        {
            var words = part.Split('_');
            return words[0] + string.Concat(words.Skip(1).Select(w => w == "" ? "" : char.ToUpperInvariant(w[0]) + w[1..]));
        }));
}
