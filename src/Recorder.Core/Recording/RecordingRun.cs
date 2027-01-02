using System.Globalization;
using System.Threading.Channels;
using MessageTransport;
using Recorder.Core.Ports;

namespace Recorder.Core.Recording;

/// <summary>
/// One recording from its start to its end. One task receives and selects, and another one stores, so that a slow disk does
/// not delay the time of arrival. The queue between them has a limit for the number and for the size.
/// </summary>
internal sealed class RecordingRun
{
    private const int MaxQueued = 5000;
    private const int MaxBatch = 5000;

    /// <summary>Larger messages also use up units of this size, of which there are 64 MB.</summary>
    private const int UnitBytes = 16 * 1024;
    private const int Units = 4096;

    private readonly Channel<RecordingEntry> _queue =
        Channel.CreateBounded<RecordingEntry>(new BoundedChannelOptions(MaxQueued) { SingleReader = true, SingleWriter = true });

    private readonly SemaphoreSlim _units = new(Units);
    private readonly CancellationTokenSource _abort = new();
    private readonly string _name;
    private readonly RecordingPlan _plan;
    private readonly DateTimeOffset _started;
    private readonly IMessageReceiver _receiver;
    private readonly MessageSelector _selector;
    private readonly IRecordingWriter _writer;
    private readonly ArrivalClock _clock;
    private readonly TimeProvider _time;
    private readonly RecordingLimits _limits;
    private readonly RecordingCounters _counters;
    private readonly string _id;
    private readonly Lock _stopLock = new();
    private Task? _stop;
    private long _fileSize;
    private volatile Issue? _problem;

    private RecordingRun(string name, RecordingPlan plan, DateTimeOffset started, IMessageReceiver receiver, MessageSelector selector, IRecordingWriter writer,
        ArrivalClock clock, TimeProvider time, RecordingLimits limits)
    {
        (_name, _plan, _started, _receiver, _selector, _writer, _clock, _time, _limits) =
            (name, plan, started, receiver, selector, writer, clock, time, limits);
        _id = writer.Id;
        _counters = new RecordingCounters(time);
    }

    /// <summary>Never fails. A problem is in <see cref="Status"/>.</summary>
    public Task Finished { get; private set; } = Task.CompletedTask;

    public RecordingStatus Status => _counters.Status(
        Finished.IsCompleted ? RecordingState.Stopped : _stop is null ? RecordingState.Recording : RecordingState.Stopping,
        _id, _name, _plan, _started, Volatile.Read(ref _fileSize), _problem);

    /// <param name="held">Is disposed at the end.</param>
    public static RecordingRun Start(string name, RecordingPlan plan, DateTimeOffset started, IMessageReceiver receiver, MessageSelector selector,
        IRecordingWriter writer, IDisposable held, ArrivalClock clock, TimeProvider time, RecordingLimits limits)
    {
        var run = new RecordingRun(name, plan, started, receiver, selector, writer, clock, time, limits);
        run.Finished = Task.Run(() => run.RunAsync(held));
        return run;
    }

    public async Task StopAsync()
    {
        Task stop;
        lock (_stopLock)
        {
            stop = _stop ??= Task.Run(_receiver.StopAsync);
        }

        try
        {
            await stop;
        }
        catch (Exception ex)
        {
            Fail("recording-failed", ex.Message);
        }

        await Finished;
    }

    private async Task RunAsync(IDisposable held)
    {
        var storing = Task.Run(StoreAsync);
        try
        {
            await ReceiveAsync(_abort.Token);
        }
        catch (OperationCanceledException) when (_abort.IsCancellationRequested)
        {
            // Storing failed, and has already set the problem.
        }
        catch (Exception ex)
        {
            Fail("recording-failed", ex.Message);
        }

        _queue.Writer.Complete();
        await storing;
        _counters.End();
        try
        {
            _writer.Complete(_clock.Now, _problem);
        }
        catch (Exception ex)
        {
            Fail("recording-not-stored", ex.Message);
        }

        _writer.Dispose();
        try
        {
            await _receiver.DisposeAsync();
        }
        catch (Exception ex)
        {
            Fail("recording-failed", ex.Message);
        }

        held.Dispose();
    }

    private async Task ReceiveAsync(CancellationToken ct)
    {
        ConnectionLost? lost = null;
        DateTimeOffset? appeared = null;
        await foreach (var received in _receiver.ReadAsync(ct))
        {
            switch (received)
            {
                case MessageReceived message:
                    await AddAsync(message, ct);
                    break;
                case ConnectionLost connectionLost:
                    lost = connectionLost;
                    _counters.Connected(false);
                    break;
                case ConnectionRestored restored when lost is not null:
                    await AddAsync(new RecordedGap(restored.Time, lost.Since, GapKind.Disconnected, 0, lost.Reason), ct);
                    lost = null;
                    _counters.Connected(true);
                    break;
                case MessagesLost overload:
                    await AddAsync(new RecordedGap(overload.Time, overload.Time, GapKind.Overload, overload.Count, overload.Reason), ct);
                    break;
                case AddressMissing missing:
                    _counters.Waiting(missing.Address, true);
                    break;
                case AddressFound found:
                    _counters.Waiting(found.Address, false);

                    // Many addresses can appear together, for the same reason.
                    if (found.Time != appeared)
                    {
                        appeared = found.Time;
                        await AddAsync(new RecordedGap(found.Time, found.Since, GapKind.AddressAppeared, 0, ""), ct);
                    }

                    break;
            }
        }

        if (lost is not null)
        {
            await AddAsync(new RecordedGap(_clock.Now, lost.Since, GapKind.Disconnected, 0, lost.Reason), ct);
        }
    }

    private async Task AddAsync(RecordedGap gap, CancellationToken ct)
    {
        _counters.Gap(gap);
        await _queue.Writer.WriteAsync(gap, ct);
    }

    private async Task AddAsync(MessageReceived received, CancellationToken ct)
    {
        var selection = _selector.Select(received.Time, received.Message, out var typeName);
        if (selection == Selection.Rejected)
        {
            _counters.Rejected(typeName);
        }

        if (selection == Selection.Replayed)
        {
            _counters.Replayed();
        }

        if (selection != Selection.Included)
        {
            return;
        }

        for (var units = UnitsOf(received.Message.Body.Length); units > 0; units--)
        {
            await _units.WaitAsync(ct);
        }

        await _queue.Writer.WriteAsync(new RecordedMessage(received.Time, typeName, received.Message), ct);
        _counters.Included(typeName, received.Message.Body.Length);
    }

    private async Task StoreAsync()
    {
        try
        {
            var batch = new List<RecordingEntry>(MaxBatch);
            while (await _queue.Reader.WaitToReadAsync())
            {
                var before = _time.GetTimestamp();
                while (batch.Count < MaxBatch && _queue.Reader.TryRead(out var entry))
                {
                    batch.Add(entry);
                }

                _writer.Append(batch);
                Volatile.Write(ref _fileSize, _writer.FileSize);
                if (batch.OfType<RecordedMessage>().Sum(m => UnitsOf(m.Message.Body.Length)) is > 0 and var units)
                {
                    _units.Release(units);
                }

                batch.Clear();
                if (_writer.FreeSpace < _limits.FreeSpace)
                {
                    Fail("disk-almost-full", (_limits.FreeSpace / 1_000_000).ToString(CultureInfo.InvariantCulture));
                    break;
                }

                // Few large transactions are faster than many small ones. A full queue does not wait.
                var rest = _limits.StoreInterval - _time.GetElapsedTime(before);
                if (rest > TimeSpan.Zero && _queue.Reader.Count < MaxQueued / 4 && !_queue.Reader.Completion.IsCompleted && _stop is null)
                {
                    await Task.Delay(rest, _time);
                }
            }
        }
        catch (Exception ex)
        {
            Fail("recording-not-stored", ex.Message);
        }
        finally
        {
            if (_problem is not null)
            {
                await _abort.CancelAsync();
            }
        }
    }

    /// <summary>The first problem is the cause of the others.</summary>
    private void Fail(string code, string reason) => _problem ??= new Issue(code, ("reason", reason));

    private static int UnitsOf(int bytes) => Math.Min(bytes / UnitBytes, Units);
}
