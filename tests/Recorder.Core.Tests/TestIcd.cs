using Recorder.Core.Icd;
using Recorder.Core.Messages;

namespace Recorder.Core.Tests;

internal static class TestIcd
{
    public static IcdCatalog Create(params IcdMessage[] messages) => new("Test", "1.0.0", messages,
        messages.Select(m => m.TypeName).Append("common.v1.Dough").ToDictionary(n => n, n => new IcdType(n, "", [])),
        new Dictionary<string, IcdEnum>());

    public static IcdMessage Message(string typeName, string? exchange, string? key) =>
        new(typeName, typeName[(typeName.LastIndexOf('.') + 1)..], typeName.Split('.')[0], "", "", null,
            exchange is null ? null : Address(exchange, key!));

    public static Address Address(string exchange, string key) =>
        new(new Dictionary<string, string> { ["exchange"] = exchange, ["routing_key"] = key });
}
