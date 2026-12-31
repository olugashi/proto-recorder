using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>
/// Connects a queue to the exchanges. An exchange that does not exist is tried again later: this program never creates one.
/// </summary>
internal sealed class RabbitMqBindings(IReadOnlyList<Address> addresses)
{
    /// <summary>Stays when the connection changes, so that each change is reported only once.</summary>
    private readonly HashSet<Address> _missing = [];

    /// <summary>Tries all addresses that are not in <paramref name="bound"/>, and adds those that work.</summary>
    public async Task<IReadOnlyList<ReceiverEvent>> BindAsync(
        IConnection connection, string queue, HashSet<Address> bound, ArrivalClock clock, CancellationToken ct)
    {
        var events = new List<ReceiverEvent>();
        foreach (var address in addresses.Where(a => !bound.Contains(a)))
        {
            try
            {
                // The broker closes the channel if the exchange does not exist, so each address has its own.
                await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
                foreach (var key in KeysOf(address))
                {
                    await channel.QueueBindAsync(queue, ExchangeOf(address), key, cancellationToken: ct);
                }

                bound.Add(address);
                if (_missing.Remove(address))
                {
                    events.Add(new AddressFound(clock.Now, address));
                }
            }
            catch (OperationInterruptedException ex) when (connection.IsOpen)
            {
                if (_missing.Add(address))
                {
                    events.Add(new AddressMissing(clock.Now, address, RabbitMqTransport.ReasonOf(ex)));
                }
            }
        }

        return events;
    }

    public static async Task UnbindAsync(IChannel channel, string queue, IEnumerable<Address> bound, CancellationToken ct)
    {
        foreach (var address in bound)
        {
            foreach (var key in KeysOf(address))
            {
                await channel.QueueUnbindAsync(queue, ExchangeOf(address), key, cancellationToken: ct);
            }
        }
    }

    private static string ExchangeOf(Address address) => address.Parts.GetValueOrDefault(RabbitMqAddressRules.Exchange, "");

    /// <summary>
    /// Without a key, everything is received. The kind of the exchange is not known: # is for a topic exchange, and the empty
    /// key for a direct one.
    /// </summary>
    private static string[] KeysOf(Address address) =>
        address.Parts.GetValueOrDefault(RabbitMqAddressRules.RoutingKey, "") is var key && key != "" ? [key] : ["#", ""];
}
