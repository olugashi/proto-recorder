using System.Threading.Channels;
using MessageTransport;
using Recorder.Core.Ports;
using Recorder.Core.Sending;

namespace Recorder.Core.Replay;

/// <summary>
/// One replay from its start to its end. One task reads the recording ahead, so that a slow disk does not delay a message,
/// and another one waits until each message is due and sends it. It does not wait for the results.
/// </summary>
internal sealed class ReplayRun
{
    private const int BatchMessages = 500;
    private const int BatchBytes = 16 * 1024 * 1024;

    /// <summary>
    /// Messages on their way, without a result. They cannot be called back after a pause or a stop, so there are only as many
    /// as 1,000 messages per second need with a slow connection.
    /// </summary>
    private const int MaxOpen = 100;
    private const long MaxOpenBytes = 16 * 1024 * 1024;

    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan Precision = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan HistoryInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromDays(1);

    /// <summary>After a stop, the last results get this time.</summary>
    private static readonly TimeSpan ResultTime = TimeSpan.FromSeconds(5);

    /// <summary>After the last message, the results get this time. A broker that is blocked never answers.</summary>
    private static readonly TimeSpan LastResultTime = TimeSpan.FromSeconds(30);

    private readonly ReplaySummary _summary;
    private readonly ReplayRequest _request;
    private readonly MessageSelection _selection;
    private readonly SendSession _session;
    private readonly Destination _destination;
    private readonly TimeProvider _time;
    private readonly Channel<List<StoredMessage>> _queue = Channel.CreateBounded<List<StoredMessage>>(2);
    private readonly SemaphoreSlim _commands = new(1);
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _giveUp = new();

    private readonly Lock _lock = new();
    private readonly ReplayClock _clock;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _paused;
    private long _pauses;
    private int _open;
    private long _openBytes;
    private bool _waitsForRoom;
    private int _steps;
    private (string? TypeName, TimeSpan Due)? _next;
    private long _sent;
    private long _late;
    private TimeSpan _behind;
    private Issue? _problem;

    private ReplayRun(ReplaySummary summary, ReplayRequest request, MessageSelection selection, SendSession session, TimeProvider time)
    {
        (_summary, _request, _selection, _session, _time) = (summary, request, selection, session, time);
        _destination = new Destination(request.Replacements);
        _clock = new ReplayClock(time);
    }

    /// <summary>Never fails. A problem is in <see cref="Status"/>.</summary>
    public Task Finished { get; private set; } = Task.CompletedTask;

    public string RecordingId => _summary.RecordingId;

    public ReplayStatus Status
    {
        get
        {
            lock (_lock)
            {
                var state = Finished.IsCompleted ? ReplayState.Ended
                    : _stop.IsCancellationRequested ? ReplayState.Stopping
                    : _paused ? ReplayState.Paused : ReplayState.Running;
                var rest = (_next?.Due ?? TimeSpan.Zero) - _clock.Now;

                // Also while nothing leaves, because the connection is slow.
                var behind = state == ReplayState.Running && _next is not null && _request.Timing.Mode != ReplayMode.Fastest && -rest > Tolerance
                    ? -rest : _behind;
                return new ReplayStatus(state, _session.Id, RecordingId, _summary.RecordingName, _session.Connection, _session.Started, _request.Messages,
                    _sent, _next?.TypeName, rest > TimeSpan.Zero ? rest : TimeSpan.Zero, behind, _late, _session.Counts, _session.Failures, _problem);
            }
        }
    }

    /// <param name="held">Is disposed at the end.</param>
    public static ReplayRun Start(
        ReplaySummary summary, ReplayRequest request, MessageSelection selection, SendSession session, IDisposable held, TimeProvider time)
    {
        var run = new ReplayRun(summary, request, selection, session, time);
        run.Finished = Task.Run(async () =>
        {
            using (held)
            {
                await run.RunAsync();
            }
        });
        return run;
    }

    public void Pause()
    {
        lock (_lock)
        {
            _pauses++;
        }

        Pause(null);
    }

    public Task<Issue?> ContinueAsync(CancellationToken ct) => ResumeAsync(
        () =>
        {
            (_paused, _steps) = (false, 0);
            _clock.Start();
        },
        ct);

    /// <summary>Sends the next message at once and stays paused.</summary>
    public Task<Issue?> StepAsync(CancellationToken ct) => ResumeAsync(
        () =>
        {
            _paused = true;
            _clock.Pause();
            _steps++;
        },
        ct);

    public async Task StopAsync()
    {
        _giveUp.CancelAfter(ResultTime);
        await _stop.CancelAsync();
        await Finished;
    }

    private async Task<Issue?> ResumeAsync(Action change, CancellationToken ct)
    {
        await _commands.WaitAsync(ct);
        try
        {
            if (Finished.IsCompleted || _stop.IsCancellationRequested)
            {
                return new Issue("replay-not-running");
            }

            long pauses;
            lock (_lock)
            {
                pauses = _pauses;
            }

            using var end = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
            var issue = await _session.ConnectAsync(end.Token);
            lock (_lock)
            {
                _problem = issue;

                // Connecting takes some time, and a pause or a stop in the meantime is stronger.
                if (issue is null && pauses == _pauses && !_stop.IsCancellationRequested)
                {
                    change();
                    Changed();
                }
            }

            return issue;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return new Issue("replay-not-running");
        }
        finally
        {
            _commands.Release();
        }
    }

    private void Pause(Issue? problem)
    {
        lock (_lock)
        {
            (_paused, _steps, _problem) = (true, 0, problem ?? _problem);
            _clock.Pause();
            Changed();
        }
    }

    /// <summary>Wakes the task that waits for the next message.</summary>
    private void Changed()
    {
        _changed.TrySetResult();
        _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private async Task RunAsync()
    {
        var reading = Task.Run(ReadAsync);
        var saving = SaveProgressAsync();
        try
        {
            await SendAllAsync(_stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            // The user stopped it.
        }
        catch (Exception ex)
        {
            Fail(ex);
        }

        if (!_stop.IsCancellationRequested)
        {
            _giveUp.CancelAfter(LastResultTime);
            await _stop.CancelAsync();
        }

        await reading;
        await saving;
        await WaitForResultsAsync();

        // Not while a command connects again: its connection would stay open.
        await _commands.WaitAsync();
        try
        {
            var issue = await _session.EndAsync();
            lock (_lock)
            {
                _next = null;
                _problem ??= issue;
            }
        }
        finally
        {
            _commands.Release();
        }
    }

    /// <summary>After a crash, the history says how far the replay came.</summary>
    private async Task SaveProgressAsync()
    {
        try
        {
            while (true)
            {
                await Task.Delay(HistoryInterval, _time, _stop.Token);
                _session.SaveProgress();
            }
        }
        catch (OperationCanceledException)
        {
            // The replay ends.
        }
    }

    private async Task WaitForResultsAsync()
    {
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                if (_open == 0)
                {
                    return;
                }

                _waitsForRoom = true;
                changed = _changed.Task;
            }

            await changed;
        }
    }

    private async Task ReadAsync()
    {
        try
        {
            for (var from = 0L; from < _selection.Count;)
            {
                var batch = _selection.Read(ref from, BatchMessages, BatchBytes, MessageParts.All);
                await _queue.Writer.WriteAsync(batch, _stop.Token);
            }

            _queue.Writer.Complete();
        }
        catch (Exception ex)
        {
            _queue.Writer.Complete(ex);
        }
    }

    private async Task SendAllAsync(CancellationToken ct)
    {
        DateTimeOffset? first = null;
        await foreach (var batch in _queue.Reader.ReadAllAsync(ct))
        {
            foreach (var (time, typeName, message) in batch.Select(s => s.Recorded).Where(r => r.TypeName is not null || _request.IncludeUnrecognized))
            {
                if (first is null)
                {
                    first = time;
                    lock (_lock)
                    {
                        if (!_paused)
                        {
                            _clock.Start();
                        }
                    }
                }

                if (_sent == _request.Messages)
                {
                    throw new InvalidOperationException("The recording has more messages than the summary.");
                }

                await WaitAsync(typeName, _request.Timing.DueAt(_sent, time - first.Value), message.Body.Length, ct);
                _ = SendAsync(typeName, message with { Address = _destination.Of(typeName, message.Address) });
            }
        }
    }

    private async Task SendAsync(string? typeName, TransportMessage message)
    {
        try
        {
            await _session.SendAsync(typeName, message, _giveUp.Token);
            if (_session.Broken)
            {
                Pause(new Issue("replay-connection-lost"));
            }
        }
        finally
        {
            lock (_lock)
            {
                _open--;
                _openBytes -= message.Body.Length;
                if (_waitsForRoom)
                {
                    _waitsForRoom = false;
                    Changed();
                }
            }
        }
    }

    /// <summary>Returns when the message must leave, and counts it as open.</summary>
    private async Task WaitAsync(string? typeName, TimeSpan due, int size, CancellationToken ct)
    {
        while (true)
        {
            var problem = _session.Problem ?? (_session.Broken ? new Issue("replay-connection-lost") : null);
            Task changed;
            var delay = Timeout.InfiniteTimeSpan;
            lock (_lock)
            {
                _next = (typeName, due);
                if (problem is not null && (!_paused || _steps > 0))
                {
                    (_paused, _steps, _problem) = (true, 0, problem);
                    _clock.Pause();
                }

                var room = _open == 0 || (_open < MaxOpen && _openBytes + size <= MaxOpenBytes);
                _waitsForRoom = !room;
                if (_steps > 0 && room)
                {
                    _steps--;
                    _clock.SkipTo(due);
                    Leave(TimeSpan.Zero, size);
                    return;
                }

                if (!_paused)
                {
                    var rest = due - _clock.Now;
                    if (rest < Precision && room)
                    {
                        Leave(_request.Timing.Mode == ReplayMode.Fastest ? TimeSpan.Zero : -rest, size);
                        return;
                    }

                    delay = rest < Precision ? delay : rest < LongestDelay ? rest : LongestDelay;
                }

                changed = _changed.Task;
            }

            using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(changed, Task.Delay(delay, _time, end.Token));
            await end.CancelAsync();
            ct.ThrowIfCancellationRequested();
        }
    }

    private void Leave(TimeSpan behind, int size)
    {
        _open++;
        _openBytes += size;
        _sent++;
        _behind = behind > Tolerance ? behind : TimeSpan.Zero;
        _late += behind > Tolerance ? 1 : 0;
    }

    private void Fail(Exception ex)
    {
        lock (_lock)
        {
            _problem = new Issue(ex is IOException ? "recording-damaged" : "replay-failed", ("reason", ex.Message));
        }
    }
}
