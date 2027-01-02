using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using MessageTransport.RabbitMq;
using RabbitMQ.Client;

namespace MessageTransport.Tests;

/// <summary>
/// Uses the broker in the environment variable RECORDER_TEST_RABBITMQ, or localhost:5672, with the user guest. Without a
/// broker, these tests fail. To leave them out: <c>dotnet test --filter Category!=RabbitMq</c>.
/// </summary>
[Trait("Category", "RabbitMq")]
public class RabbitMqTransportTests : TransportContractTests
{
    protected override async Task<IEnvironment> StartAsync() => await RabbitMqEnvironment.StartAsync();

    [Fact]
    public async Task Every_kind_of_property_is_the_same_after_sending_it_again()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        var properties = new BasicProperties
        {
            ContentType = "a", ContentEncoding = "b", DeliveryMode = DeliveryModes.Persistent, Priority = 3, CorrelationId = "c",
            ReplyTo = "d", Expiration = "60000", MessageId = "e", Timestamp = new AmqpTimestamp(1_700_000_000), Type = "f", AppId = "g",
            Headers = new Dictionary<string, object?>
            {
                ["text"] = "שלום", ["not text"] = new byte[] { 255, 0 }, ["int"] = 5, ["long"] = 5L, ["bool"] = true, ["double"] = 0.1,
                ["float"] = 0.1f, ["short"] = (short)-3, ["byte"] = (byte)200, ["sbyte"] = (sbyte)-3, ["decimal"] = 1.25m, ["null"] = null,
                ["time"] = new AmqpTimestamp(5), ["binary"] = new BinaryTableValue([1, 2]),
                ["list"] = new List<object?> { 1, "x", 2L }, ["table"] = new Dictionary<string, object?> { ["long"] = "a", ["b"] = 1L },
            },
        };
        await environment.Channel.BasicPublishAsync(address.Parts["exchange"], address.Parts["routing_key"], true, properties, new byte[] { 1 });

        await using var events = receiver.ReadAsync(default).GetAsyncEnumerator();
        await events.MoveNextAsync();
        var first = Assert.IsType<MessageReceived>(events.Current).Message;
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);
        await sender.SendAsync(first with { Properties = JsonNode.Parse(first.Properties.ToJsonString())!.AsObject() }, default);
        await events.MoveNextAsync();
        var second = Assert.IsType<MessageReceived>(events.Current).Message;

        Assert.Equal(first.Properties.ToJsonString(), second.Properties.ToJsonString());
        Assert.Equal("f", second.TypeHint);
        var headers = first.Properties["headers"]!;
        Assert.Equal("שלום", (string?)headers["text"]);
        Assert.Equal("""{"long":"5"}""", headers["long"]!.ToJsonString());
        Assert.Equal(16, headers.AsObject().Count);
        await receiver.StopAsync();
    }

    /// <summary>REC-012: messages are never lost silently.</summary>
    [Fact]
    public async Task Messages_that_do_not_fit_into_the_queue_are_counted()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);

        // Nobody reads: some messages are on the way, 256 MB fit into the queue, and the rest is lost.
        const int count = 900;
        var body = new byte[1024 * 1024];
        for (var i = 0; i < count; i++)
        {
            await sender.SendAsync(new TransportMessage(address, null, [], body), default);
        }

        var events = await StopAndRead(receiver);
        var received = events.OfType<MessageReceived>().Count();
        var lost = events.OfType<MessagesLost>().Sum(l => l.Count);
        Assert.True(lost > 0);
        Assert.Equal(count, received + lost);
    }

    /// <summary>The network is silent, without an error. The gap must start before the messages that are missing.</summary>
    [Fact]
    public async Task A_silent_connection_is_noticed_and_the_loss_starts_in_time()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        await using var events = receiver.ReadAsync(default).GetAsyncEnumerator();
        await environment.Channel.BasicPublishAsync(address.Parts["exchange"], "a.b", new byte[] { 1 });
        Assert.IsType<MessageReceived>(await Next(events));

        environment.Proxy.Stall(true);
        var silent = DateTimeOffset.UtcNow;
        var lost = Assert.IsType<ConnectionLost>(await Next(events));
        Assert.True(lost.Since <= silent);
        Assert.InRange(lost.Time - silent, TimeSpan.Zero, TimeSpan.FromSeconds(15));

        // The next attempt reaches a broker that does not answer.
        await Task.Delay(TimeSpan.FromSeconds(3));
        environment.Proxy.Stall(false);
        Assert.IsType<ConnectionRestored>(await Next(events));
        await receiver.StopAsync();
    }

    [Fact]
    public async Task An_exchange_that_is_created_again_is_received_again()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        await using var events = receiver.ReadAsync(default).GetAsyncEnumerator();

        await environment.Channel.ExchangeDeleteAsync(address.Parts["exchange"]);
        Assert.Equal(address, Assert.IsType<AddressMissing>(await Next(events)).Address);
        await environment.CreateAsync(address);
        Assert.IsType<AddressFound>(await Next(events));
        await environment.Channel.BasicPublishAsync(address.Parts["exchange"], "a.b", new byte[] { 1 });
        Assert.IsType<MessageReceived>(await Next(events));
        await receiver.StopAsync();
    }

    [Fact]
    public async Task Concurrent_messages_get_their_own_result()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address, ExchangeType.Headers);
        await environment.Channel.QueueDeclareAsync(address.Parts["exchange"], false, true, true);
        await environment.Channel.QueueBindAsync(address.Parts["exchange"], address.Parts["exchange"], "",
            new Dictionary<string, object?> { ["x-match"] = "all", ["wanted"] = true });
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);

        var results = await Task.WhenAll(Enumerable.Range(0, 400).Select(i => sender.SendAsync(
            new TransportMessage(address, null, new JsonObject { ["headers"] = new JsonObject { ["wanted"] = i % 3 == 0 } }, new byte[] { 1 }), default)));

        Assert.All(results.Index(), r => Assert.Equal(r.Index % 3 == 0 ? SendStatus.Accepted : SendStatus.NoReceiver, r.Item.Status));
    }

    /// <summary>The messages behind the one that closed the channel may have arrived or not.</summary>
    [Fact]
    public async Task A_message_whose_fate_is_not_known_is_not_called_refused()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var (used, deleted) = (environment.NewAddress(), environment.NewAddress());
        await environment.CreateAsync(used);
        await environment.CreateAsync(deleted);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [used], Clock(), default);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);
        await sender.SendAsync(Message(deleted, 0), default);
        await environment.Channel.ExchangeDeleteAsync(deleted.Parts["exchange"]);

        var results = await Task.WhenAll(Enumerable.Range(0, 3000).Select(i => sender.SendAsync(Message(i == 1500 ? deleted : used, i), default)));

        Assert.DoesNotContain(results.Index(), r => r.Index != 1500 && r.Item.Status == SendStatus.Refused);
        var received = (await StopAndRead(receiver)).OfType<MessageReceived>().Count();
        Assert.InRange(received, results.Count(r => r.Status == SendStatus.Accepted), 3000);
        Assert.Contains(results, r => r.Status == SendStatus.NotConfirmed);
    }

    [Fact]
    public async Task A_message_that_is_not_valid_is_refused_and_the_next_one_is_sent()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);
        var valid = Message(address, 1);
        var longKey = new Address(new Dictionary<string, string> { ["exchange"] = address.Parts["exchange"], ["routing_key"] = new string('x', 300) });

        Assert.Equal(SendStatus.Refused, (await sender.SendAsync(valid with { Address = longKey }, default)).Status);
        Assert.Equal(SendStatus.Refused, (await sender.SendAsync(valid with { Properties = new JsonObject { ["priority"] = "x" } }, default)).Status);
        Assert.Equal(SendStatus.Accepted, (await sender.SendAsync(valid, default)).Status);
        Assert.Single(await StopAndRead(receiver));
    }

    /// <summary>A replay that was stopped must not go on when a slow broker reads again.</summary>
    [Fact]
    public async Task A_closed_sender_sends_nothing_more()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        var queue = (await environment.Channel.QueueDeclareAsync()).QueueName;
        await environment.Channel.QueueBindAsync(queue, address.Parts["exchange"], "#");
        var sender = await environment.Transport.OpenSenderAsync(environment.Settings, default);
        await sender.SendAsync(Message(address, 0), default);

        environment.Proxy.Stall(true);
        var sending = Enumerable.Range(0, 100).Select(_ => sender.SendAsync(new TransportMessage(address, null, [], new byte[500_000]), default)).ToList();
        await Task.Delay(200);
        await sender.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        environment.Proxy.Stall(false);

        await Assert.ThrowsAnyAsync<Exception>(() => Task.WhenAll(sending).WaitAsync(TimeSpan.FromSeconds(10)));
        await Task.Delay(1000);

        // Only what was already in the buffers of the network.
        Assert.InRange(await environment.Channel.MessageCountAsync(queue), 1u, 40u);
    }

    [Fact]
    public async Task Nothing_remains_on_the_broker()
    {
        await using var environment = await RabbitMqEnvironment.StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        var receiver = await environment.Transport.OpenReceiverAsync(environment.Settings, [address], Clock(), default);
        await StopAndRead(receiver);
        await receiver.DisposeAsync();

        // An exchange that is in use cannot be deleted.
        await environment.Channel.ExchangeDeleteAsync(address.Parts["exchange"], ifUnused: true);
    }

    private sealed class RabbitMqEnvironment : IEnvironment
    {
        private readonly List<string> _exchanges = [];
        private IConnection _connection = null!;

        public Proxy Proxy { get; private init; } = null!;

        public ITransport Transport { get; } = new RabbitMqTransport();

        public ConnectionSettings Settings { get; private set; } = null!;

        public ConnectionSettings WrongSettings { get; private set; } = null!;

        /// <summary>The connection of another program in the system.</summary>
        public IChannel Channel { get; private set; } = null!;

        public static async Task<RabbitMqEnvironment> StartAsync()
        {
            var broker = (System.Environment.GetEnvironmentVariable("RECORDER_TEST_RABBITMQ") ?? "localhost:5672").Split(':');
            var environment = new RabbitMqEnvironment { Proxy = new Proxy(broker[0], int.Parse(broker[1])) };
            environment._connection = await new ConnectionFactory { HostName = broker[0], Port = int.Parse(broker[1]) }.CreateConnectionAsync();
            environment.Channel = await environment._connection.CreateChannelAsync();
            environment.Settings = environment.With("guest");
            environment.WrongSettings = environment.With("wrong");
            return environment;
        }

        public Address NewAddress() => new(new Dictionary<string, string>
        {
            ["exchange"] = $"recorder-test-{Guid.NewGuid():N}",
            ["routing_key"] = "a.b",
        });

        public Task CreateAsync(Address address) => CreateAsync(address, ExchangeType.Topic);

        public async Task CreateAsync(Address address, string type)
        {
            _exchanges.Add(address.Parts["exchange"]);
            await Channel.ExchangeDeclareAsync(address.Parts["exchange"], type);
        }

        public Task BreakConnectionsAsync()
        {
            Proxy.Break();
            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var exchange in _exchanges)
            {
                await Channel.ExchangeDeleteAsync(exchange);
            }

            await _connection.DisposeAsync();
            Proxy.Dispose();
        }

        private ConnectionSettings With(string password) => new(new Dictionary<string, string>
        {
            ["host"] = "127.0.0.1", ["port"] = $"{Proxy.Port}", ["virtual_host"] = "/", ["user"] = "guest", ["password"] = password,
        });
    }

    /// <summary>Forwards connections to the broker, and can break them.</summary>
    private sealed class Proxy : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];
        private volatile bool _stalled;

        public Proxy(string host, int port)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    var broker = new TcpClient();
                    await broker.ConnectAsync(host, port);
                    lock (_clients)
                    {
                        _clients.AddRange([client, broker]);
                    }

                    _ = ForwardAsync(client, broker);
                    _ = ForwardAsync(broker, client);
                }
            });
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>Keeps the connections, but forwards nothing.</summary>
        public void Stall(bool stalled) => _stalled = stalled;

        private async Task ForwardAsync(TcpClient from, TcpClient to)
        {
            try
            {
                var buffer = new byte[65536];
                for (int count; (count = await from.GetStream().ReadAsync(buffer)) > 0;)
                {
                    while (_stalled)
                    {
                        await Task.Delay(50);
                    }

                    await to.GetStream().WriteAsync(buffer.AsMemory(0, count));
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // One side is closed.
            }

            to.Close();
        }

        public void Break()
        {
            lock (_clients)
            {
                _clients.ForEach(c => c.Close());
                _clients.Clear();
            }
        }

        public void Dispose()
        {
            Break();
            _listener.Stop();
        }
    }
}
