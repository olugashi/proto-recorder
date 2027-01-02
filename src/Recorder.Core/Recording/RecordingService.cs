using MessageTransport;
using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Recording;

/// <summary>Starts and stops recordings. Only one runs at a time.</summary>
public sealed class RecordingService(
    CurrentIcd icd, ConnectionService connections, IMessageCodec codec, IRecordingStore store, TimeProvider time, RecordingLimits limits)
    : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1);
    private RecordingRun? _run;

    public RecordingStatus Status => _run?.Status ?? RecordingStatus.None;

    /// <param name="name">Name of the recording. If it is empty, the time is used.</param>
    public async Task<Outcome<RecordingStatus>> StartAsync(string name, string connectionId, RecordingPlan plan, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        IDisposable? held = null;
        IMessageReceiver? receiver = null;
        try
        {
            if (_run is { Finished.IsCompleted: false })
            {
                return new Issue("recording-running");
            }

            held = icd.Hold();
            if (icd.Catalog is not { } catalog)
            {
                return new Issue("icd-missing");
            }

            if (connections.Find(connectionId) is not var (connection, transport, settings))
            {
                return new Issue("connection-missing");
            }

            var selector = MessageSelector.Create(plan, connection.Complete(catalog), transport, codec);
            if (selector.Issue is { } issue)
            {
                return issue;
            }

            var clock = new ArrivalClock(time);
            receiver = await transport.OpenReceiverAsync(settings, selector.Value!.Addresses, clock, ct);
            var started = clock.Now;
            var title = name.Trim() == "" ? $"{started.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : name.Trim();
            var writer = store.Create(new NewRecording(title, connection.Name, connection.Kind, started, selector.Value.Icd));
            _run = RecordingRun.Start(title, plan, started, receiver, selector.Value, writer, held, clock, time, limits);

            // The run disposes them now.
            (held, receiver) = (null, null);
            return _run.Status;
        }
        catch (TransportException ex)
        {
            return new Issue("connection-failed", ("reason", ex.Message));
        }
        catch (IOException ex)
        {
            return new Issue("recording-not-stored", ("reason", ex.Message));
        }
        finally
        {
            if (receiver is not null)
            {
                await receiver.DisposeAsync();
            }

            held?.Dispose();
            _gate.Release();
        }
    }

    /// <summary>Stops, and returns when everything is stored. Without a recording, it does nothing.</summary>
    public async Task<RecordingStatus> StopAsync()
    {
        if (_run is { } run)
        {
            await run.StopAsync();
        }

        return Status;
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}

/// <param name="FreeSpace">Recording stops when less space is free.</param>
/// <param name="StoreInterval">The longest time that a message waits before it is stored.</param>
public sealed record RecordingLimits(long FreeSpace, TimeSpan StoreInterval)
{
    public static RecordingLimits Default { get; } = new(500_000_000, TimeSpan.FromMilliseconds(300));
}
