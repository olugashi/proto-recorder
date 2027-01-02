using System.Net.Sockets;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>
/// Sends with a confirmation of the broker for each message. The confirmations are matched here and not by the client,
/// because the client adds a header to every message for that purpose, and a message must arrive exactly as it is given.
/// </summary>
internal sealed class RabbitMqSender : IMessageSender
{
    private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(3);

    private readonly IConnection _connection;
    private readonly IReadOnlyList<Socket> _sockets;

    /// <summary>One message is published at a time, so the order and the sequence numbers are right.</summary>
    private readonly SemaphoreSlim _publishing = new(1);

    private readonly HashSet<string> _existing = [""];
    private readonly object _lock = new();
    private readonly SortedDictionary<ulong, Pending> _pending = [];
    private IChannel? _channel;

    private RabbitMqSender(IConnection connection, IReadOnlyList<Socket> sockets) => (_connection, _sockets) = (connection, sockets);

    public bool IsOpen => _connection.IsOpen;

    public static async Task<RabbitMqSender> OpenAsync(ConnectionSettings settings, CancellationToken ct)
    {
        var sockets = new List<Socket>();
        var sender = new RabbitMqSender(await RabbitMqTransport.ConnectAsync(settings, "send", ct, sockets.Add), sockets);
        try
        {
            await sender.OpenChannelAsync(ct);
            return sender;
        }
        catch (Exception ex)
        {
            await sender.DisposeAsync();
            ct.ThrowIfCancellationRequested();
            throw new TransportException(RabbitMqTransport.ReasonOf(ex), ex);
        }
    }

    public async Task<SendResult> SendAsync(TransportMessage message, CancellationToken ct)
    {
        Pending pending;
        try
        {
            pending = new Pending(message);
        }
        catch (Exception ex)
        {
            return new SendResult(SendStatus.Refused, $"The properties are not valid: {ex.Message}");
        }

        try
        {
            await _publishing.WaitAsync(ct);
            try
            {
                if (await FindProblemAsync(pending.Exchange, ct) is { } problem)
                {
                    return new SendResult(SendStatus.Refused, problem);
                }

                await PublishAsync(pending, ct);
            }
            catch (Exception ex) when (_connection.IsOpen && _channel is { IsOpen: true } && !ct.IsCancellationRequested && ex is not (OperationCanceledException or TimeoutException))
            {
                // Such as a text that is too long for the protocol. Nothing was sent.
                return new SendResult(SendStatus.Refused, ex.Message);
            }
            finally
            {
                _publishing.Release();
            }

            return await pending.Result.Task.WaitAsync(ct);
        }
        catch (OperationInterruptedException ex) when (_connection.IsOpen)
        {
            // An earlier message closed the channel at the same moment. The next message opens it again.
            return new SendResult(SendStatus.NotConfirmed, RabbitMqTransport.ReasonOf(ex));
        }
        catch (Exception ex) when (ex is not TransportException && !ct.IsCancellationRequested)
        {
            throw new TransportException(RabbitMqTransport.ReasonOf(ex), ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _connection.CloseAsync(CloseTime);
        }
        catch (Exception)
        {
            // A broker that reads nothing does not let it close, and the client would still send what it has in its queue.
            foreach (var socket in _sockets)
            {
                Cut(socket);
            }
        }

        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        await _connection.DisposeAsync();
    }

    private static void Cut(Socket socket)
    {
        try
        {
            socket.LingerState = new LingerOption(true, 0);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // It is closed already.
        }

        socket.Dispose();
    }

    /// <summary>
    /// After a message to an exchange that does not exist, the broker closes the channel and drops the messages behind it.
    /// So the exchange is checked before its first message, on another channel.
    /// </summary>
    private async Task<string?> FindProblemAsync(string exchange, CancellationToken ct)
    {
        if (_existing.Contains(exchange))
        {
            return null;
        }

        try
        {
            await using var channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            await channel.ExchangeDeclarePassiveAsync(exchange, ct);
        }
        catch (OperationInterruptedException ex) when (_connection.IsOpen)
        {
            return RabbitMqTransport.ReasonOf(ex);
        }

        _existing.Add(exchange);
        return null;
    }

    private async Task PublishAsync(Pending pending, CancellationToken ct)
    {
        if (_channel is not { IsOpen: true })
        {
            await OpenChannelAsync(ct);
        }

        var number = await _channel!.GetNextPublishSequenceNumberAsync(ct);
        lock (_lock)
        {
            _pending[number] = pending;
        }

        // Not cancelled in the middle: the number would then not be right for the next message.
        try
        {
            await _channel.BasicPublishAsync(
                pending.Exchange, pending.RoutingKey, mandatory: true, pending.Properties, pending.Message.Body, CancellationToken.None);
        }
        catch
        {
            lock (_lock)
            {
                _pending.Remove(number);
            }

            throw;
        }
    }

    private async Task OpenChannelAsync(CancellationToken ct)
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();

            // The channel was closed because of a message, so the exchanges may have changed.
            _existing.RemoveWhere(e => e != "");
        }

        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: false), ct);
        _channel.BasicReturnAsync += (_, e) => Handle(() => Return(e));
        _channel.BasicAcksAsync += (_, e) => Handle(() => Confirm(e.DeliveryTag, e.Multiple, null));
        _channel.BasicNacksAsync += (_, e) => Handle(() => Confirm(e.DeliveryTag, e.Multiple, "The broker did not accept the message."));
        _channel.ChannelShutdownAsync += (_, e) => Handle(() => Close(e));
    }

    private Task Handle(Action action)
    {
        lock (_lock)
        {
            action();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// A returned message has no number, so it is found by its content. The broker returns in the order of sending, and before
    /// the confirmation.
    /// </summary>
    private void Return(BasicReturnEventArgs e)
    {
        var candidates = _pending.Values.Where(p => !p.Returned && p.Exchange == e.Exchange && p.RoutingKey == e.RoutingKey
            && p.Message.Body.Span.SequenceEqual(e.Body.Span)).ToList();
        var properties = PropertiesOf(e.BasicProperties);
        if ((candidates.Find(p => PropertiesOf(p.Properties) == properties) ?? candidates.FirstOrDefault()) is { } returned)
        {
            returned.Returned = true;
        }
    }

    private static string PropertiesOf(IReadOnlyBasicProperties properties) => properties.Type + AmqpProperties.ToJson(properties).ToJsonString();

    private void Confirm(ulong number, bool multiple, string? problem)
    {
        foreach (var confirmed in multiple ? _pending.Keys.TakeWhile(n => n <= number).ToList() : [number])
        {
            if (_pending.Remove(confirmed, out var pending))
            {
                pending.Result.TrySetResult(problem is not null ? new SendResult(SendStatus.Refused, problem)
                    : new SendResult(pending.Returned ? SendStatus.NoReceiver : SendStatus.Accepted));
            }
        }
    }

    private void Close(ShutdownEventArgs e)
    {
        foreach (var pending in _pending.Values)
        {
            if (_connection.IsOpen)
            {
                // One of them is the reason. The broker does not say what happened to the others.
                pending.Result.TrySetResult(new SendResult(SendStatus.NotConfirmed, e.ReplyText));
            }
            else
            {
                pending.Result.TrySetException(new TransportException(e.ReplyText));
            }
        }

        _pending.Clear();
    }

    private sealed class Pending(TransportMessage message)
    {
        public TransportMessage Message { get; } = message;

        public BasicProperties Properties { get; } = AmqpProperties.FromJson(message.Properties, message.TypeHint);

        public string Exchange { get; } = message.Address.Parts.GetValueOrDefault(RabbitMqAddressRules.Exchange, "");

        public string RoutingKey { get; } = message.Address.Parts.GetValueOrDefault(RabbitMqAddressRules.RoutingKey, "");

        public TaskCompletionSource<SendResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Returned { get; set; }
    }
}
