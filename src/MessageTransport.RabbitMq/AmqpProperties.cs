using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using RabbitMQ.Client;

namespace MessageTransport.RabbitMq;

/// <summary>
/// Converts the AMQP properties to JSON and back. Text, yes or no, and 32-bit numbers are simple values. Every other type
/// is an object with the type and the value, such as <c>{"long": "5"}</c>, so that exactly the same header can be sent
/// again.
/// </summary>
internal static class AmqpProperties
{
    private const string Headers = "headers";

    public static JsonObject ToJson(IReadOnlyBasicProperties source)
    {
        var result = new JsonObject();
        Add(source.IsContentTypePresent(), "content_type", source.ContentType);
        Add(source.IsContentEncodingPresent(), "content_encoding", source.ContentEncoding);
        Add(source.IsDeliveryModePresent(), "delivery_mode", (int)source.DeliveryMode);
        Add(source.IsPriorityPresent(), "priority", (int)source.Priority);
        Add(source.IsCorrelationIdPresent(), "correlation_id", source.CorrelationId);
        Add(source.IsReplyToPresent(), "reply_to", source.ReplyTo);
        Add(source.IsExpirationPresent(), "expiration", source.Expiration);
        Add(source.IsMessageIdPresent(), "message_id", source.MessageId);
        Add(source.IsTimestampPresent(), "timestamp", source.Timestamp.UnixTime);
        Add(source.IsUserIdPresent(), "user_id", source.UserId);
        Add(source.IsAppIdPresent(), "app_id", source.AppId);
        Add(source.IsHeadersPresent(), Headers, source.Headers is null ? null : Table(source.Headers));
        return result;

        void Add(bool present, string name, JsonNode? value)
        {
            if (present)
            {
                result[name] = value;
            }
        }
    }

    /// <summary>
    /// The user ID is left out: the broker refuses a message if it is not the user of the connection.
    /// </summary>
    public static BasicProperties FromJson(JsonObject source, string? type)
    {
        var result = new BasicProperties();
        if (type is not null)
        {
            result.Type = type;
        }

        foreach (var (name, value) in source)
        {
            if (value is null)
            {
                continue;
            }

            switch (name)
            {
                case "content_type":
                    result.ContentType = (string?)value;
                    break;
                case "content_encoding":
                    result.ContentEncoding = (string?)value;
                    break;
                case "delivery_mode":
                    result.DeliveryMode = (DeliveryModes)(int)value;
                    break;
                case "priority":
                    result.Priority = (byte)(int)value;
                    break;
                case "correlation_id":
                    result.CorrelationId = (string?)value;
                    break;
                case "reply_to":
                    result.ReplyTo = (string?)value;
                    break;
                case "expiration":
                    result.Expiration = (string?)value;
                    break;
                case "message_id":
                    result.MessageId = (string?)value;
                    break;
                case "timestamp":
                    result.Timestamp = new AmqpTimestamp((long)value);
                    break;
                case "app_id":
                    result.AppId = (string?)value;
                    break;
                case Headers:
                    result.Headers = Table(value.AsObject());
                    break;
            }
        }

        return result;
    }

    public static JsonObject WithHeader(JsonObject properties, string name, string? text)
    {
        var result = properties.DeepClone().AsObject();
        if (result[Headers] is not JsonObject headers)
        {
            result[Headers] = headers = [];
        }

        headers.Remove(name);
        if (text is not null)
        {
            headers[name] = text;
        }
        else if (headers.Count == 0)
        {
            result.Remove(Headers);
        }

        return result;
    }

    public static string? HeaderOf(JsonObject properties, string name) =>
        properties[Headers] is JsonObject headers && headers[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject Table(IEnumerable<KeyValuePair<string, object?>> table)
    {
        var result = new JsonObject();
        foreach (var (name, value) in table)
        {
            result[name] = Value(value);
        }

        return result;
    }

    private static Dictionary<string, object?> Table(JsonObject table) => table.ToDictionary(p => p.Key, p => Value(p.Value));

    private static JsonNode? Value(object? value) => value switch
    {
        null => null,
        bool flag => flag,
        int number => number,

        // The client gives a text as bytes.
        byte[] text => Utf8.IsValid(text) ? Encoding.UTF8.GetString(text) : Typed("text_bytes", Convert.ToBase64String(text)),
        string text => text,
        BinaryTableValue binary => Typed("bytes", Convert.ToBase64String(binary.Bytes)),
        AmqpTimestamp time => Typed("timestamp", Text(time.UnixTime)),
        IDictionary<string, object?> table => new JsonObject { ["table"] = Table(table) },
        System.Collections.IList list => new JsonArray([.. list.Cast<object?>().Select(Value)]),
        double number => Typed("double", number.ToString("R", CultureInfo.InvariantCulture)),
        float number => Typed("float", number.ToString("R", CultureInfo.InvariantCulture)),
        long number => Typed("long", Text(number)),
        uint number => Typed("uint", Text(number)),
        short number => Typed("short", Text(number)),
        ushort number => Typed("ushort", Text(number)),
        byte number => Typed("byte", Text(number)),
        sbyte number => Typed("sbyte", Text(number)),
        decimal number => Typed("decimal", Text(number)),
        _ => Typed("unknown", value.ToString() ?? ""),
    };

    private static object? Value(JsonNode? value)
    {
        switch (value)
        {
            case null:
                return null;
            case JsonArray list:
                return list.Select(Value).ToList();
            case JsonObject typed:
                var (type, content) = typed.Single();
                return type == "table" ? Table(content!.AsObject()) : Value(type, (string)content!);
            default:
                var simple = value.AsValue();
                return simple.TryGetValue<bool>(out var flag) ? flag
                    : simple.TryGetValue<int>(out var number) ? number
                    : simple.GetValue<string>();
        }
    }

    private static object Value(string type, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return type switch
        {
            "text_bytes" => Convert.FromBase64String(text),
            "bytes" => new BinaryTableValue(Convert.FromBase64String(text)),
            "timestamp" => new AmqpTimestamp(long.Parse(text, culture)),
            "double" => double.Parse(text, culture),
            "float" => float.Parse(text, culture),
            "long" => long.Parse(text, culture),
            "uint" => uint.Parse(text, culture),
            "short" => short.Parse(text, culture),
            "ushort" => ushort.Parse(text, culture),
            "byte" => byte.Parse(text, culture),
            "sbyte" => sbyte.Parse(text, culture),
            "decimal" => decimal.Parse(text, culture),
            _ => text,
        };
    }

    private static JsonObject Typed(string type, string value) => new() { [type] = value };

    private static string Text(IFormattable number) => number.ToString(null, CultureInfo.InvariantCulture);
}
