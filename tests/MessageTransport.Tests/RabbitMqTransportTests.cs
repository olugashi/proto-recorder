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

        // Nobody reads: 500 messages are on the way, 256 MB fit into the queue, and the rest is lost.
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
        private Proxy _proxy = null!;
        private IConnection _connection = null!;

        public ITransport Transport { get; } = new RabbitMqTransport();

        public ConnectionSettings Settings { get; private set; } = null!;

        public ConnectionSettings WrongSettings { get; private set; } = null!;

        /// <summary>The connection of another program in the system.</summary>
        public IChannel Channel { get; private set; } = null!;

        public static async Task<RabbitMqEnvironment> StartAsync()
        {
            var broker = (System.Environment.GetEnvironmentVariable("RECORDER_TEST_RABBITMQ") ?? "localhost:5672").Split(':');
            var environment = new RabbitMqEnvironment { _proxy = new Proxy(broker[0], int.Parse(broker[1])) };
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

        public async Task CreateAsync(Address address)
        {
            _exchanges.Add(address.Parts["exchange"]);
            await Channel.ExchangeDeclareAsync(address.Parts["exchange"], ExchangeType.Topic);
        }

        public Task BreakConnectionsAsync()
        {
            _proxy.Break();
            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var exchange in _exchanges)
            {
                await Channel.ExchangeDeleteAsync(exchange);
            }

            await _connection.DisposeAsync();
            _proxy.Dispose();
        }

        private ConnectionSettings With(string password) => new(new Dictionary<string, string>
        {
            ["host"] = "127.0.0.1", ["port"] = $"{_proxy.Port}", ["virtual_host"] = "/", ["user"] = "guest", ["password"] = password,
        });
    }

    /// <summary>Forwards connections to the broker, and can break them.</summary>
    private sealed class Proxy : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];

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

                    _ = client.GetStream().CopyToAsync(broker.GetStream()).ContinueWith(_ => broker.Close());
                    _ = broker.GetStream().CopyToAsync(client.GetStream()).ContinueWith(_ => client.Close());
                }
            });
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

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
