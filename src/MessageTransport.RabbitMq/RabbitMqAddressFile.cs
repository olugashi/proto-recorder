using System.Text.Json;

namespace MessageTransport.RabbitMq;

/// <summary>
/// Reads the addresses of the messages from a configuration file in JSON: the list <c>Messages</c> in
/// <c>RabbitMQComponentsDefinition</c>. Everything else, such as the user and the password, is ignored.
/// </summary>
internal static class RabbitMqAddressFile
{
    private const string Components = "RabbitMQComponentsDefinition";
    private const string Messages = "Messages";

    private static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static IReadOnlyDictionary<string, Address> Read(ReadOnlyMemory<byte> file)
    {
        if (file.Span.StartsWith("\uFEFF"u8))
        {
            file = file[3..];
        }

        try
        {
            using var document = JsonDocument.Parse(file, Options);
            if (Property(document.RootElement, Components) is not { } components || Property(components, Messages) is not { ValueKind: JsonValueKind.Array } messages)
            {
                throw new TransportException($"It has no list \"{Messages}\" in \"{Components}\".");
            }

            var addresses = new Dictionary<string, Address>(StringComparer.Ordinal);
            foreach (var message in messages.EnumerateArray())
            {
                var type = Text(message, "Type", required: true);
                var address = new Address(new Dictionary<string, string>
                {
                    [RabbitMqAddressRules.Exchange] = Text(message, "ExchangeName", required: true),
                    [RabbitMqAddressRules.RoutingKey] = Text(message, "RoutingKey", required: false),
                });
                if (!addresses.TryAdd(type, address))
                {
                    throw new TransportException($"The message {type} has more than one address.");
                }
            }

            return addresses.Count > 0 ? addresses : throw new TransportException($"The list \"{Messages}\" is empty.");
        }
        catch (JsonException ex)
        {
            // The text of the exception can contain a part of the file, such as of the password.
            throw new TransportException($"It is not valid JSON. Look at line {ex.LineNumber + 1}.");
        }
        catch (InvalidOperationException)
        {
            // A text with a broken escape sequence.
            throw new TransportException("It contains a text that is not valid.");
        }
    }

    private static string Text(JsonElement message, string name, bool required) => Property(message, name) switch
    {
        { ValueKind: JsonValueKind.String } value when !required || value.GetString() != "" => value.GetString()!,
        null when !required => "",
        _ => throw new TransportException($"An entry of \"{Messages}\" has no valid \"{name}\"."),
    };

    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;
}
