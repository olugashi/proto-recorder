using System.Collections.Concurrent;
using System.Threading.Channels;

namespace MessageTransport.Tests;

/// <summary>
/// A transport without a network. It proves that the interfaces do not depend on RabbitMQ: its addresses have one part.
/// </summary>
public sealed class InMemoryTransport : ITransport
{
    private readonly ConcurrentDictionary<string, bool> _topics = new();
    private readonly List<Receiver> _receivers = [];
    private int _generation;
    private volatile TaskCompletionSource? _stalled;

    public TransportDescription Description { get; } = new("memory", "Memory",
        [new("password", "Password", SettingType.Secret, false)], [new("topic", "Topic", true)],
        [TransportFeature.ConfirmsSending, TransportFeature.KnowsReceivers, TransportFeature.ReadsAddresses]);

    public IAddressRules AddressRules { get; } = new Rules();

    public TransportMessage WithLabel(TransportMessage message, string name, string? text)
    {
        var properties = message.Properties.DeepClone().AsObject();
        properties.Remove(name);
        if (text is not null)
        {
            properties[name] = text;
        }

        return message with { Properties = properties };
    }

    public string? LabelOf(TransportMessage message, string name) => (string?)message.Properties[name];

    /// <summary>The file looks like <c>{"oven.v1.Reading": "oven"}</c>.</summary>
    public IReadOnlyDictionary<string, Address> ReadAddresses(ReadOnlyMemory<byte> file)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(file.Span)!
                .ToDictionary(m => m.Key, m => new Address(new Dictionary<string, string> { ["topic"] = m.Value }));
        }
        catch (System.Text.Json.JsonException)
        {
            throw new TransportException("It is not valid.");
        }
    }

    public void Create(Address address)
    {
        lock (_receivers)
        {
            if (_topics.TryAdd(address.Parts["topic"], true))
            {
                _receivers.ForEach(r => r.Created(address));
            }
        }
    }

    public int OpenSenders { get; private set; }

    /// <summary>Connections are not opened and messages do not arrive, until <see cref="Resume"/>.</summary>
    public void Stall() => _stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Resume()
    {
        var stalled = _stalled;
        _stalled = null;
        stalled?.TrySetResult();
    }

    public void Break()
    {
        lock (_receivers)
        {
            _generation++;
            _receivers.ForEach(r => r.Break());
        }
    }

    public Task TestAsync(ConnectionSettings settings, CancellationToken ct) => settings["password"] == "wrong"
        ? throw new TransportException("The password is wrong.")
        : Task.CompletedTask;

    public async Task<IMessageReceiver> OpenReceiverAsync(
        ConnectionSettings settings, IReadOnlyList<Address> addresses, ArrivalClock clock, CancellationToken ct)
    {
        await TestAsync(settings, ct);
        lock (_receivers)
        {
            var receiver = new Receiver(this, addresses, clock);
            _receivers.Add(receiver);
            return receiver;
        }
    }

    public async Task<IMessageSender> OpenSenderAsync(ConnectionSettings settings, CancellationToken ct)
    {
        await TestAsync(settings, ct);
        if (_stalled is { } stalled)
        {
            await stalled.Task.WaitAsync(ct);
        }

        OpenSenders++;
        return new Sender(this, _generation);
    }

    private sealed class Rules : IAddressRules
    {
        public int Match(Address pattern, Address received) => pattern.Equals(received) ? 1 : 0;

        public string? MessageName(Address received) => null;
    }

    private sealed class Sender(InMemoryTransport transport, int generation) : IMessageSender
    {
        public bool IsOpen => transport._generation == generation;

        /// <summary>A stall ignores the token, as a bad transport does.</summary>
        public async Task<SendResult> SendAsync(TransportMessage message, CancellationToken ct)
        {
            if (transport._stalled is { } stalled)
            {
                await stalled.Task;
            }

            lock (transport._receivers)
            {
                if (transport._generation != generation)
                {
                    throw new TransportException("The connection is broken.");
                }

                if (!transport._topics.ContainsKey(message.Address.Parts["topic"]))
                {
                    return new SendResult(SendStatus.Refused, "The topic does not exist.");
                }

                var count = transport._receivers.Count(r => r.Receive(message));
                return new SendResult(count > 0 ? SendStatus.Accepted : SendStatus.NoReceiver);
            }
        }

        public ValueTask DisposeAsync()
        {
            transport.OpenSenders--;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Receiver : IMessageReceiver
    {
        private readonly Channel<ReceiverEvent> _events = Channel.CreateUnbounded<ReceiverEvent>();
        private readonly InMemoryTransport _transport;
        private readonly IReadOnlyList<Address> _addresses;
        private readonly ArrivalClock _clock;

        public Receiver(InMemoryTransport transport, IReadOnlyList<Address> addresses, ArrivalClock clock)
        {
            (_transport, _addresses, _clock) = (transport, addresses, clock);
            foreach (var address in addresses.Where(a => !transport._topics.ContainsKey(a.Parts["topic"])))
            {
                _events.Writer.TryWrite(new AddressMissing(clock.Now, address, "The topic does not exist."));
            }
        }

        public IAsyncEnumerable<ReceiverEvent> ReadAsync(CancellationToken ct) => _events.Reader.ReadAllAsync(ct);

        public bool Receive(TransportMessage message) =>
            _addresses.Contains(message.Address) && _events.Writer.TryWrite(new MessageReceived(_clock.Now, message));

        public void Created(Address address)
        {
            if (_addresses.Contains(address))
            {
                var now = _clock.Now;
                _events.Writer.TryWrite(new AddressFound(now, now, address));
            }
        }

        public void Break()
        {
            var now = _clock.Now;
            _events.Writer.TryWrite(new ConnectionLost(now, now, "The connection is broken."));
            Thread.Sleep(1);
            _events.Writer.TryWrite(new ConnectionRestored(_clock.Now));
        }

        public Task StopAsync()
        {
            lock (_transport._receivers)
            {
                _transport._receivers.Remove(this);
            }

            _events.Writer.TryComplete();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => new(StopAsync());
    }
}
