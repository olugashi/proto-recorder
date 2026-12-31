using System.Runtime.CompilerServices;
using System.Threading.Channels;
using RabbitMQ.Client.Exceptions;

namespace MessageTransport.RabbitMq;

/// <summary>Receives until it is stopped, and connects again when the connection breaks.</summary>
internal sealed class RabbitMqReceiver : IMessageReceiver
{
    private const int AcknowledgeAfter = RabbitMqSession.Prefetch / 5;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly ConnectionSettings _settings;
    private readonly ArrivalClock _clock;
    private readonly RabbitMqBindings _bindings;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _dispose = new();

    /// <summary>A slow reader fills it. The broker then keeps the messages, because they are not acknowledged.</summary>
    private readonly Channel<Received> _events = Channel.CreateBounded<Received>(RabbitMqSession.Prefetch);

    private Task _running = Task.CompletedTask;
    private int _disposed;

    private RabbitMqReceiver(ConnectionSettings settings, IReadOnlyList<Address> addresses, ArrivalClock clock) =>
        (_settings, _clock, _bindings) = (settings, clock, new RabbitMqBindings(addresses));

    public static async Task<RabbitMqReceiver> OpenAsync(
        ConnectionSettings settings, IReadOnlyList<Address> addresses, ArrivalClock clock, CancellationToken ct)
    {
        var receiver = new RabbitMqReceiver(settings, addresses, clock);
        var session = await receiver.ConnectAsync(ct);
        receiver._running = Task.Run(() => receiver.RunAsync(session));
        return receiver;
    }

    public async IAsyncEnumerable<ReceiverEvent> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var waiting = 0;
        await foreach (var received in _events.Reader.ReadAllAsync(ct))
        {
            if (received.Session is { } session && (++waiting >= AcknowledgeAfter || !_events.Reader.TryPeek(out _)))
            {
                await session.AcknowledgeAsync(received.Tag);
                waiting = 0;
            }

            yield return received.Event;
        }
    }

    public async Task StopAsync()
    {
        await _stop.CancelAsync();
        await _running;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _dispose.CancelAsync();

        // Nobody reads any more, so a write must not wait for a place.
        _events.Writer.TryComplete();
        await StopAsync();
        _stop.Dispose();
        _dispose.Dispose();
    }

    private Task<RabbitMqSession> ConnectAsync(CancellationToken ct) =>
        RabbitMqSession.OpenAsync(_settings, _bindings, _clock, (received, token) => _events.Writer.WriteAsync(received, token), ct);

    /// <summary>Keeps one session after the other open.</summary>
    private async Task RunAsync(RabbitMqSession session)
    {
        try
        {
            while (true)
            {
                string reason;
                await using (session)
                {
                    reason = await session.RunAsync(_stop.Token);
                    if (_stop.IsCancellationRequested && session.IsOpen)
                    {
                        await session.DrainAsync(_dispose.Token);
                        return;
                    }
                }

                await _events.Writer.WriteAsync(new Received(new ConnectionLost(_clock.Now, session.CompleteUntil, reason)), _dispose.Token);
                session = await ReconnectAsync();
                await _events.Writer.WriteAsync(new Received(new ConnectionRestored(_clock.Now)), _dispose.Token);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            // Stopped without a connection, or disposed before everything was read.
        }
        catch (Exception ex)
        {
            _events.Writer.TryComplete(ex);
        }
        finally
        {
            _events.Writer.TryComplete();
        }
    }

    private async Task<RabbitMqSession> ReconnectAsync()
    {
        while (true)
        {
            await Task.Delay(RetryDelay, _stop.Token);
            try
            {
                return await ConnectAsync(_stop.Token);
            }
            catch (TransportException)
            {
                // Try again. The user sees that the connection is lost.
            }
        }
    }
}

/// <param name="Session">Is set for a message, which must be acknowledged with the tag.</param>
internal sealed record Received(ReceiverEvent Event, RabbitMqSession? Session = null, ulong Tag = 0);
