using Recorder.Core.Messages;
using Recorder.Core.Ports;

namespace Recorder.Transports.RabbitMq;

/// <summary>The rules of an address with an exchange and a routing key. The key in the ICD can contain * and #.</summary>
public sealed class RabbitMqAddressRules : IAddressRules
{
    public const string Exchange = "exchange";
    public const string RoutingKey = "routing_key";

    public int Match(Address pattern, Address received)
    {
        var (exchange, key) = Read(pattern);
        var (receivedExchange, receivedKey) = Read(received);
        if ((exchange == "" && key == "") || (exchange != "" && exchange != receivedExchange))
        {
            return 0;
        }

        var rank = key == receivedKey ? 3
            : key == "" ? 1
            : TopicMatches(key.Split('.'), receivedKey.Split('.')) ? 2
            : 0;

        // An ICD address that names the exchange is better than one that does not.
        return rank == 0 ? 0 : (rank * 2) + (exchange != "" ? 1 : 0);
    }

    public string? MessageName(Address received)
    {
        var (_, key) = Read(received);
        return key == "" ? null : key[(key.LastIndexOf('.') + 1)..];
    }

    private static (string Exchange, string Key) Read(Address address) =>
        (address.Parts.GetValueOrDefault(Exchange, ""), address.Parts.GetValueOrDefault(RoutingKey, ""));

    /// <summary>
    /// The rules of a topic exchange: * is exactly one word, # is any number of words. The time grows with the
    /// product of the lengths, also with many #, because each word is compared once with each part.
    /// </summary>
    private static bool TopicMatches(string[] pattern, string[] key)
    {
        // reached[k]: the parts of the pattern so far can match the first k words.
        var reached = new bool[key.Length + 1];
        reached[0] = true;
        foreach (var part in pattern)
        {
            var next = new bool[key.Length + 1];
            for (var k = 0; k <= key.Length; k++)
            {
                next[k] = part == "#"
                    ? reached[k] || (k > 0 && next[k - 1])
                    : k > 0 && reached[k - 1] && (part == "*" || part == key[k - 1]);
            }

            reached = next;
        }

        return reached[key.Length];
    }
}
