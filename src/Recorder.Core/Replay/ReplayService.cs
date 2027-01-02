using MessageTransport;
using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Search;
using Recorder.Core.Sending;

namespace Recorder.Core.Replay;

/// <summary>Prepares and controls replays. Only one runs at a time.</summary>
public sealed class ReplayService(
    CurrentIcd icd, ConnectionService connections, SearchService searches, IRecordingStore store, SendGuard guard, TimeProvider time) : IAsyncDisposable
{
    private const int MaxSummaries = 8;
    private const int MaxAddresses = 20;
    private const int BatchMessages = 5000;

    private readonly SemaphoreSlim _gate = new(1);
    private readonly Lock _lock = new();
    private readonly List<(ReplaySummary Summary, MessageSelection Selection)> _prepared = [];
    private volatile ReplayRun? _run;

    public ReplayStatus Status => _run?.Status ?? ReplayStatus.None;

    public bool IsReading(string recordingId) => _run is { Finished.IsCompleted: false } run && run.RecordingId == recordingId;

    /// <summary>Finds the messages and counts them. Nothing is sent.</summary>
    public async Task<Outcome<ReplaySummary>> PrepareAsync(ReplaySource source, CancellationToken ct)
    {
        var selected = await SelectAsync(source, ct);
        if (selected.Value is not { } selection)
        {
            return selected.Issue!;
        }

        try
        {
            var groups = await Task.Run(() => Groups(selection, ct), ct);
            var info = selection.Reader.Info;
            var summary = new ReplaySummary(Guid.NewGuid().ToString("N"), source.RecordingId, info.Name, info.TransportKind, groups);
            lock (_lock)
            {
                _prepared.Add((summary, selection));
                if (_prepared.Count > MaxSummaries)
                {
                    _prepared.RemoveAt(0);
                }
            }

            return summary;
        }
        catch (IOException ex)
        {
            return new Issue("recording-damaged", ("reason", ex.Message));
        }
    }

    public async Task<Outcome<ReplayStatus>> StartAsync(ReplayRequest request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_run is { Finished.IsCompleted: false })
            {
                return new Issue("replay-running");
            }

            (ReplaySummary Summary, MessageSelection Selection) prepared;
            lock (_lock)
            {
                prepared = _prepared.Find(p => p.Summary.Id == request.SummaryId);
            }

            if (prepared.Summary is not { } summary)
            {
                return new Issue("replay-summary-missing");
            }

            var messages = summary.Types.Where(t => t.TypeName is not null || request.IncludeUnrecognized).Sum(t => t.Messages);
            if (messages == 0)
            {
                return new Issue("replay-empty");
            }

            if (messages != request.Messages)
            {
                return new Issue("replay-summary-missing");
            }

            if (!request.Timing.IsValid)
            {
                return new Issue("replay-timing-invalid");
            }

            // One that changes nothing would send to the recorded address without a word.
            var parts = connections.Transports.FirstOrDefault(t => t.Kind == summary.TransportKind)?.AddressParts.Select(p => p.Name).ToHashSet() ?? [];
            if (!request.Replacements.All(r => r?.Address?.Parts is { Count: > 0 } changed
                && changed.All(p => parts.Contains(p.Key) && p.Value is not null)
                && (r.TypeName is null || summary.Types.Any(t => t.TypeName == r.TypeName))))
            {
                return new Issue("replay-address-invalid");
            }

            var held = icd.Hold();
            try
            {
                var session = await guard.OpenAsync(
                    request.ConnectionId, request.ConnectionName, request.ConnectionSettings, summary.TransportKind, summary.RecordingName, messages, ct);
                if (session.Value is null)
                {
                    return session.Issue!;
                }

                _run = ReplayRun.Start(summary, request, prepared.Selection, session.Value, held, time);
                held = null;
            }
            finally
            {
                held?.Dispose();
            }

            return _run.Status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public ReplayStatus Pause()
    {
        _run?.Pause();
        return Status;
    }

    public Task<Outcome<ReplayStatus>> ContinueAsync(CancellationToken ct) => ResumeAsync(run => run.ContinueAsync(ct));

    /// <summary>Sends only the next message.</summary>
    public Task<Outcome<ReplayStatus>> StepAsync(CancellationToken ct) => ResumeAsync(run => run.StepAsync(ct));

    /// <summary>Stops, and returns when the results are known. Without a replay, it does nothing.</summary>
    public async Task<ReplayStatus> StopAsync()
    {
        if (_run is { } run)
        {
            await run.StopAsync();
        }

        return Status;
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task<Outcome<ReplayStatus>> ResumeAsync(Func<ReplayRun, Task<Issue?>> action)
    {
        if (_run is not { } run)
        {
            return new Issue("replay-not-running");
        }

        return await action(run) is { } issue ? issue : Status;
    }

    private async Task<Outcome<MessageSelection>> SelectAsync(ReplaySource source, CancellationToken ct)
    {
        if (source.Number is { } number)
        {
            var reader = store.Open(source.RecordingId);
            return reader.Issue is { } issue ? issue
                : number < 1 || number > reader.Value!.Info.Messages ? new Issue("message-missing")
                : MessageSelection.Of(reader.Value!, number);
        }

        var created = searches.Create(source.RecordingId, source.Conditions);
        if (created.Value is not { } search)
        {
            return created.Issue!;
        }

        await using var stop = ct.Register(() => _ = search.StopAsync());
        await search.Completion;
        ct.ThrowIfCancellationRequested();
        return search.Status.Problem is { } problem ? problem : MessageSelection.Of(search);
    }

    private static List<ReplayGroup> Groups(MessageSelection selection, CancellationToken ct)
    {
        var groups = new Dictionary<ValueTuple<string?>, (DateTimeOffset First, DateTimeOffset Last, Dictionary<Address, long> Addresses)>();
        for (var from = 0L; from < selection.Count;)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var (time, typeName, message) in selection.Read(ref from, BatchMessages, long.MaxValue, MessageParts.None).Select(s => s.Recorded))
            {
                var key = ValueTuple.Create(typeName);
                var group = groups.TryGetValue(key, out var existing) ? existing : (First: time, Last: time, Addresses: []);
                group.Addresses[message.Address] = group.Addresses.GetValueOrDefault(message.Address) + 1;
                groups[key] = group with { Last = time };
            }
        }

        return [.. groups.OrderByDescending(g => g.Key.Item1, StringComparer.Ordinal).OrderByDescending(g => g.Value.Addresses.Values.Sum()).Select(g => new ReplayGroup(
            g.Key.Item1, g.Value.Addresses.Values.Sum(), g.Value.First, g.Value.Last,
            [.. g.Value.Addresses.OrderByDescending(a => a.Value).Take(MaxAddresses).Select(a => new AddressGroup(a.Key, a.Value))],
            g.Value.Addresses.Count))];
    }
}
