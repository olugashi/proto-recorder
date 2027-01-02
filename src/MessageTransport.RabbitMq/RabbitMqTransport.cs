using System.Net.Sockets;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>Receives and sends with RabbitMQ.</summary>
public sealed class RabbitMqTransport : ITransport
{
    public const string Kind = "rabbitmq";
    public const string Host = "host";
    public const string Port = "port";
    public const string VirtualHost = "virtual_host";
    public const string User = "user";
    public const string Password = "password";
    public const string Tls = "tls";

    /// <summary>A broker that needs longer is treated as not reachable.</summary>
    internal static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(10);

    public TransportDescription Description { get; } = new(
        Kind,
        "RabbitMQ",
        [
            new(Host, "Host", SettingType.Text, true, "localhost"),
            new(Port, "Port", SettingType.Number, true, "5672"),
            new(VirtualHost, "Virtual host", SettingType.Text, true, "/"),
            new(User, "User", SettingType.Text, true, "guest"),
            new(Password, "Password", SettingType.Secret, false),
            new(Tls, "Encrypted (TLS)", SettingType.YesNo, false, "false"),
        ],
        [
            new(RabbitMqAddressRules.Exchange, "Exchange", true),
            new(RabbitMqAddressRules.RoutingKey, "Routing key", false, "* is one word, # is any number of words, and empty is all. A direct exchange needs the exact key."),
        ],
        [TransportFeature.ConfirmsSending, TransportFeature.KnowsReceivers, TransportFeature.ReadsAddresses]);

    public IAddressRules AddressRules { get; } = new RabbitMqAddressRules();

    public TransportMessage WithLabel(TransportMessage message, string name, string? text) =>
        message with { Properties = AmqpProperties.WithHeader(message.Properties, name, text) };

    public string? LabelOf(TransportMessage message, string name) => AmqpProperties.HeaderOf(message.Properties, name);

    public IReadOnlyDictionary<string, Address> ReadAddresses(ReadOnlyMemory<byte> file) => RabbitMqAddressFile.Read(file);

    public async Task TestAsync(ConnectionSettings settings, CancellationToken ct)
    {
        await using var connection = await ConnectAsync(settings, "test", ct);
        await connection.CloseAsync(ct);
    }

    public async Task<IMessageReceiver> OpenReceiverAsync(
        ConnectionSettings settings, IReadOnlyList<Address> addresses, ArrivalClock clock, CancellationToken ct) =>
        await RabbitMqReceiver.OpenAsync(settings, addresses, clock, ct);

    public async Task<IMessageSender> OpenSenderAsync(ConnectionSettings settings, CancellationToken ct) =>
        await RabbitMqSender.OpenAsync(settings, ct);

    /// <param name="opened">Is called with each socket that the client opens, or null.</param>
    internal static async Task<IConnection> ConnectAsync(
        ConnectionSettings settings, string purpose, CancellationToken ct, Action<Socket>? opened = null)
    {
        try
        {
            var factory = new ConnectionFactory
            {
                HostName = settings[Host],
                Port = int.Parse(settings[Port], System.Globalization.CultureInfo.InvariantCulture),
                VirtualHost = settings[VirtualHost],
                UserName = settings[User],
                Password = settings[Password],
                ClientProvidedName = $"{AppDomain.CurrentDomain.FriendlyName} ({purpose})",

                // The receiver must know when messages can be missing, so it connects again itself.
                AutomaticRecoveryEnabled = false,
                RequestedHeartbeat = TimeSpan.FromSeconds(10),
                RequestedConnectionTimeout = AnswerTime,
                HandshakeContinuationTimeout = AnswerTime,
                ContinuationTimeout = AnswerTime,
                Ssl = new SslOption(settings[Host], enabled: settings[Tls] == "true"),
            };
            if (opened is not null)
            {
                factory.SocketFactory = family =>
                {
                    var client = ConnectionFactoryBase.DefaultSocketFactory(family);
                    opened(client.Client);
                    return client;
                };
            }

            return await factory.CreateConnectionAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new TransportException(ReasonOf(ex), ex);
        }
    }

    /// <summary>The most useful text. The outer exception usually says only that no address was reachable.</summary>
    internal static string ReasonOf(Exception ex) => ex switch
    {
        // The client cancels when the broker does not answer in time.
        OperationCanceledException or TimeoutException => "The broker does not answer.",
        AuthenticationFailureException => "The user or the password is wrong.",
        OperationInterruptedException { ShutdownReason: { } reason } => reason.ReplyText,
        { InnerException: { } inner } => ReasonOf(inner),
        _ => ex.Message,
    };
}
