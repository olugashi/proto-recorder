using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>
/// One connection with its temporary queue, which only this connection can use, and which disappears with it.
///
/// The queue has a limit, to protect the broker from a slow reader. A message that does not fit goes to a second small
/// queue, and is counted there. So a loss is never silent. This needs the permission to write to the default exchange.
/// Without it, a queue that is half full is reported as a possible loss.
/// </summary>
internal sealed class RabbitMqSession : IAsyncDisposable
{
    public const ushort Prefetch = 250;

    private const long MaxQueueBytes = 256 * 1024 * 1024;
    private const int MaxQueueLength = 100_000;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DrainTime = TimeSpan.FromSeconds(10);

    private readonly IConnection _connection;
    private readonly RabbitMqBindings _bindings;
    private readonly ArrivalClock _clock;
    private readonly Func<Received, CancellationToken, ValueTask> _write;
    private readonly TaskCompletionSource<string> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _disposed = new();

    private IChannel _channel = null!;
    private IChannel _control = null!;
    private AsyncEventingBasicConsumer _consumer = null!;
    private string _queue = "";
    private string? _lossQueue;
    private string _consumerTag = "";
    private IReadOnlyList<ReceiverEvent> _startEvents = [];
    private long _lost;
    private bool _halfFull;
    private long _received;
    private long _receivedBytes;

    private RabbitMqSession(
        IConnection connection, RabbitMqBindings bindings, ArrivalClock clock, Func<Received, CancellationToken, ValueTask> write) =>
        (_connection, _bindings, _clock, _write) = (connection, bindings, clock, write);

    /// <summary>All messages that were sent before this time were delivered.</summary>
    public DateTimeOffset CompleteUntil { get; private set; }

    public bool IsOpen => _connection.IsOpen && !_closed.Task.IsCompleted;

    /// <param name="write">Receives the messages and events, and can wait.</param>
    /// <exception cref="TransportException">The connection does not work.</exception>
    public static async Task<RabbitMqSession> OpenAsync(ConnectionSettings settings, RabbitMqBindings bindings, ArrivalClock clock,
        Func<Received, CancellationToken, ValueTask> write, CancellationToken ct)
    {
        var connection = await RabbitMqTransport.ConnectAsync(settings, "receive", ct);
        var session = new RabbitMqSession(connection, bindings, clock, write);
        try
        {
            await session.StartAsync(ct);
            return session;
        }
        catch (Exception ex)
        {
            await session.DisposeAsync();
            ct.ThrowIfCancellationRequested();
            throw new TransportException(RabbitMqTransport.ReasonOf(ex), ex);
        }
    }

    /// <summary>
    /// Receives until the session is stopped or closed, and returns the reason. The queue collects the messages already
    /// before this is called.
    /// </summary>
    public async Task<string> RunAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(CheckInterval);
        try
        {
            foreach (var change in _startEvents)
            {
                await _write(new Received(change), _disposed.Token);
            }

            _consumerTag = await _channel.BasicConsumeAsync(_queue, autoAck: false, _consumer, _disposed.Token);
            while (IsOpen)
            {
                var tick = timer.WaitForNextTickAsync(stop).AsTask();
                if (await Task.WhenAny(tick, _closed.Task) == tick)
                {
                    await tick;

                    // Not stopped in the middle, so that no event disappears.
                    foreach (var change in await CheckAsync())
                    {
                        await _write(new Received(change), _disposed.Token);
                    }

                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return "";
        }
        catch (Exception ex)
        {
            return RabbitMqTransport.ReasonOf(ex);
        }

        return await _closed.Task;
    }

    /// <summary>Takes no new messages, and delivers those that are already in the queue.</summary>
    public async Task DrainAsync(CancellationToken ct)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(DrainTime);
            uint rest = 0;
            try
            {
                await _bindings.UnbindAsync(_control, _queue, limit.Token);
                while ((rest = (await _control.QueueDeclarePassiveAsync(_queue, limit.Token)).MessageCount) > 0)
                {
                    await Task.Delay(50, limit.Token);
                }

                // The answer comes after the messages that are on the way.
                await _channel.BasicCancelAsync(_consumerTag, cancellationToken: limit.Token);
                await _cancelled.Task.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                Interlocked.Add(ref _lost, Math.Max(rest, 1));
            }

            if (TakeLoss("The receiver stopped before all messages could be read.") is { } loss)
            {
                await _write(new Received(loss), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await _write(new Received(new ConnectionLost(_clock.Now, CompleteUntil, RabbitMqTransport.ReasonOf(ex))), ct);
        }
    }

    /// <summary>Tells the broker that this message and all before it were taken over.</summary>
    public async ValueTask AcknowledgeAsync(ulong tag)
    {
        try
        {
            await _channel.BasicAckAsync(tag, multiple: true);
        }
        catch (Exception ex)
        {
            // The queue disappears with the connection, so the message does not come again.
            _closed.TrySetResult(RabbitMqTransport.ReasonOf(ex));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _disposed.CancelAsync();
        try
        {
            await _connection.CloseAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // It is already closed, or the broker does not answer.
        }

        await _connection.DisposeAsync();
    }

    private async Task StartAsync(CancellationToken ct)
    {
        _connection.ConnectionShutdownAsync += (_, e) =>
        {
            _closed.TrySetResult(e.ReplyText);
            return Task.CompletedTask;
        };
        await DeclareAsync(ct);

        // The channel is opened after the queue, because a refused declaration closes a channel.
        _control = await _connection.CreateChannelAsync(cancellationToken: ct);
        _channel = await _connection.CreateChannelAsync(cancellationToken: ct);
        await _channel.BasicQosAsync(0, Prefetch, false, ct);
        _channel.ChannelShutdownAsync += (_, e) =>
        {
            _closed.TrySetResult(e.ReplyText);
            return Task.CompletedTask;
        };

        _consumer = new AsyncEventingBasicConsumer(_channel);
        _consumer.ReceivedAsync += async (_, e) =>
        {
            var time = _clock.Now;
            var address = new Address(new Dictionary<string, string>
            {
                [RabbitMqAddressRules.Exchange] = e.Exchange,
                [RabbitMqAddressRules.RoutingKey] = e.RoutingKey,
            });

            Interlocked.Increment(ref _received);
            Interlocked.Add(ref _receivedBytes, e.Body.Length);

            // The body is valid only until this method returns.
            var message = new TransportMessage(address, e.BasicProperties.IsTypePresent() ? e.BasicProperties.Type : null,
                AmqpProperties.ToJson(e.BasicProperties), e.Body.ToArray());
            await _write(new Received(new MessageReceived(time, message), this, e.DeliveryTag), _disposed.Token);
        };
        _consumer.UnregisteredAsync += (_, _) =>
        {
            _cancelled.TrySetResult();
            return Task.CompletedTask;
        };
        _startEvents = await _bindings.BindAsync(_connection, _queue, _clock, ct);
        CompleteUntil = _clock.Now;
    }

    private async Task DeclareAsync(CancellationToken ct)
    {
        var arguments = new Dictionary<string, object?> { ["x-queue-type"] = "classic", ["x-max-length"] = MaxQueueLength, ["x-max-length-bytes"] = MaxQueueBytes };
        try
        {
            // Not disposed: its consumer counts as long as the connection exists.
            var channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            var loss = (await channel.QueueDeclareAsync("", false, true, false,
                new Dictionary<string, object?> { ["x-queue-type"] = "classic", ["x-max-length"] = 10_000 }, cancellationToken: ct)).QueueName;
            _queue = (await channel.QueueDeclareAsync("", false, true, false, new Dictionary<string, object?>
            {
                ["x-queue-type"] = "classic",
                ["x-max-length-bytes"] = MaxQueueBytes,
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = loss,
            }, cancellationToken: ct)).QueueName;

            var counter = new AsyncEventingBasicConsumer(channel);
            counter.ReceivedAsync += (_, _) =>
            {
                Interlocked.Increment(ref _lost);
                return Task.CompletedTask;
            };
            await channel.BasicConsumeAsync(loss, autoAck: true, counter, ct);
            _lossQueue = loss;
        }
        catch (OperationInterruptedException) when (_connection.IsOpen)
        {
            await using var channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            _queue = (await channel.QueueDeclareAsync("", false, true, false, arguments, cancellationToken: ct)).QueueName;
        }
    }

    /// <summary>
    /// Asks the broker for the state of the queue. So a connection that is silent is noticed quickly, and it is known until
    /// when the messages are complete.
    /// </summary>
    private async Task<IReadOnlyList<ReceiverEvent>> CheckAsync()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token);
        limit.CancelAfter(RabbitMqTransport.AnswerTime);
        var events = new List<ReceiverEvent>(await _bindings.BindAsync(_connection, _queue, _clock, limit.Token));
        var before = _clock.Now;
        var waiting = (await _control.QueueDeclarePassiveAsync(_queue, limit.Token)).MessageCount;
        if (waiting == 0)
        {
            CompleteUntil = before;
        }

        if (_lossQueue is null)
        {
            var average = Interlocked.Read(ref _receivedBytes) / Math.Max(Interlocked.Read(ref _received), 1);
            var halfFull = waiting > MaxQueueLength / 2 || waiting * average > MaxQueueBytes / 2;
            if (halfFull && !_halfFull)
            {
                events.Add(new MessagesLost(_clock.Now, 0, "The broker holds very many messages. Some may be lost."));
            }

            _halfFull = halfFull;
        }

        if (TakeLoss("The messages came faster than they could be read.") is { } loss)
        {
            events.Add(loss);
        }

        return events;
    }

    private MessagesLost? TakeLoss(string reason) =>
        Interlocked.Exchange(ref _lost, 0) is > 0 and var count ? new MessagesLost(_clock.Now, count, reason) : null;
}
