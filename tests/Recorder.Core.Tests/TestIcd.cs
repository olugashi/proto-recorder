using MessageTransport;
using Recorder.Core.Icd;

namespace Recorder.Core.Tests;

internal static class TestIcd
{
    public static IcdCatalog Create(params IcdMessage[] messages) => new("Test", "1.0.0", messages,
        messages.Select(m => m.TypeName).Append("common.v1.Dough").ToDictionary(n => n, n => new IcdType(n, "", [])),
        new Dictionary<string, IcdEnum>());

    /// <summary>One message <c>oven.v1.Reading</c> with fields of every shape, at the topic "oven".</summary>
    public static IcdCatalog WithFields(params IcdMessage[] others)
    {
        var reading = new IcdMessage("oven.v1.Reading", "Reading", "oven", "", "", null, Topic("oven"));
        var icd = Create([reading, .. others]);
        var types = icd.Types.ToDictionary();
        types[reading.TypeName] = new IcdType(reading.TypeName, "", [
            Field(1, "temperature", FieldKind.Double), Field(2, "names", FieldKind.String, repeated: true),
            Field(3, "tray", FieldKind.Message, "oven.v1.Tray"), Field(4, "trays", FieldKind.Message, "oven.v1.Tray", repeated: true),
            Field(5, "by_name", FieldKind.Message, "oven.v1.Entry", repeated: true, map: true),
            Field(6, "time", FieldKind.Message, "google.protobuf.Timestamp")]);
        types["oven.v1.Tray"] = new IcdType("oven.v1.Tray", "", [Field(1, "id", FieldKind.Int32)]);
        return icd with { Types = types };
    }

    public static Address Topic(string topic) => new(new Dictionary<string, string> { ["topic"] = topic });

    public static IcdMessage Message(string typeName, string? exchange, string? key) =>
        new(typeName, typeName[(typeName.LastIndexOf('.') + 1)..], typeName.Split('.')[0], "", "", null,
            exchange is null ? null : Address(exchange, key!));

    public static Address Address(string exchange, string key) =>
        new(new Dictionary<string, string> { ["exchange"] = exchange, ["routing_key"] = key });

    private static IcdField Field(int number, string name, FieldKind kind, string? type = null, bool repeated = false, bool map = false) =>
        new(number, name, kind, type, repeated, map, false, null, "", null, null, null);
}
