using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>
/// Connects a queue to the exchanges, and does it again and again: an exchange can appear later, or be deleted and created
/// again. This program never creates one.
/// </summary>
internal sealed class RabbitMqBindings(IReadOnlyList<Address> addresses)
{
    private readonly List<Source> _sources =
        [.. addresses.GroupBy(a => a.Parts.GetValueOrDefault(RabbitMqAddressRules.Exchange, "")).Select(g => new Source(g.Key, [.. g]))];

    private IConnection? _connection;

    /// <summary>Binds all addresses that exist, and returns what changed.</summary>
    public async Task<IReadOnlyList<ReceiverEvent>> BindAsync(IConnection connection, string queue, ArrivalClock clock, CancellationToken ct)
    {
        if (_connection != connection)
        {
            _connection = connection;
            _sources.ForEach(s => s.Restart());
        }

        var events = new List<ReceiverEvent>();
        foreach (var source in _sources)
        {
            events.AddRange(await source.BindAsync(connection, queue, clock, ct));
        }

        return events;
    }

    public async Task UnbindAsync(IChannel channel, string queue, CancellationToken ct)
    {
        foreach (var source in _sources.Where(s => !s.IsMissing))
        {
            foreach (var key in source.Keys)
            {
                await channel.QueueUnbindAsync(queue, source.Exchange, key, cancellationToken: ct);
            }
        }
    }

    /// <summary>One exchange with all its addresses.</summary>
    private sealed class Source(string exchange, IReadOnlyList<Address> addresses)
    {
        private const int MaxPause = 5;

        /// <summary>The time of the last attempt that failed, or null if the exchange exists.</summary>
        private DateTimeOffset? _missing;
        private IChannel? _channel;
        private int _pause;
        private int _skip;

        public string Exchange => exchange;

        public bool IsMissing => _missing is not null;

        /// <summary>
        /// Without a key, everything is received. The kind of the exchange is not known: # is for a topic exchange, and the
        /// empty key for the others.
        /// </summary>
        public IReadOnlyList<string> Keys { get; } =
        [
            .. addresses.Select(a => a.Parts.GetValueOrDefault(RabbitMqAddressRules.RoutingKey, ""))
                .SelectMany(key => key != "" ? [key] : new[] { "#", "" }).Distinct(),
        ];

        /// <summary>The connection is a new one. The exchange is tried immediately.</summary>
        public void Restart() => (_channel, _pause, _skip) = (null, 0, 0);

        public async Task<IEnumerable<ReceiverEvent>> BindAsync(IConnection connection, string queue, ArrivalClock clock, CancellationToken ct)
        {
            // Every failed attempt is an error in the log of the broker, so there are fewer with time.
            if (_skip > 0)
            {
                _skip--;
                return [];
            }

            try
            {
                _channel ??= await connection.CreateChannelAsync(cancellationToken: ct);
                foreach (var key in Keys)
                {
                    await _channel.QueueBindAsync(queue, exchange, key, noWait: true, cancellationToken: ct);
                }

                // The answer shows that all of them worked.
                await _channel.QueueDeclarePassiveAsync(queue, ct);
            }
            catch (Exception ex) when (ex is AlreadyClosedException or OperationInterruptedException && connection.IsOpen)
            {
                if (_channel is not null)
                {
                    await _channel.DisposeAsync();
                    _channel = null;
                }

                var isNew = _missing is null;
                _missing = clock.Now;
                _skip = _pause = Math.Min(_pause + 1, MaxPause);
                return isNew ? addresses.Select(a => new AddressMissing(_missing.Value, a, RabbitMqTransport.ReasonOf(ex))) : [];
            }

            _pause = 0;
            if (_missing is not { } since)
            {
                return [];
            }

            _missing = null;
            var now = clock.Now;
            return addresses.Select(a => new AddressFound(now, since, a));
        }
    }
}
