using MessageTransport;
using Recorder.Core.Connections;
using Recorder.Core.Ports;

namespace Recorder.Core.Sending;

/// <summary>Sends over the connection that the user confirmed, and counts the results. Several threads can use it.</summary>
internal sealed class SendSession(
    ConnectionService connections, Connection confirmed, ITransport transport, ISendHistory history, SentEntry entry, TimeProvider time)
{
    private const int MaxFailures = 50;
    private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly Dictionary<(string? TypeName, Address Address, SendStatus Status, string Reason), long> _failures = [];
    private IMessageSender? _sender;
    private bool _broken;
    private SendCounts _counts = SendCounts.None;
    private SendCounts _saved = SendCounts.None;

    public string Id => entry.Id;

    public DateTimeOffset Started => entry.Started;

    public string Connection => confirmed.Name;

    /// <summary>Why nothing can be sent now, or null. The user can change or delete the connection at any time.</summary>
    public Issue? Problem
    {
        get
        {
            var current = connections.All.FirstOrDefault(c => c.Id == confirmed.Id);
            return current is null ? new Issue("connection-missing")
                : !current.AllowSending ? new Issue("sending-not-allowed", ("name", current.Name))
                : !IsConfirmed(current) ? new Issue("connection-changed", ("name", current.Name))
                : null;
        }
    }

    /// <summary>The connection broke, and <see cref="ConnectAsync"/> is needed.</summary>
    public bool Broken
    {
        get
        {
            lock (_lock)
            {
                return _broken || _sender is not { IsOpen: true };
            }
        }
    }

    public SendCounts Counts
    {
        get
        {
            lock (_lock)
            {
                return _counts;
            }
        }
    }

    /// <summary>The messages that did not arrive, or may not have arrived, in groups with the same reason.</summary>
    public IReadOnlyList<SendFailure> Failures
    {
        get
        {
            lock (_lock)
            {
                return [.. _failures.Select(f => new SendFailure(f.Key.TypeName, f.Key.Address, f.Key.Status, f.Key.Reason, f.Value))];
            }
        }
    }

    /// <summary>Connects for the first time, or again after the connection broke.</summary>
    public async Task<Issue?> ConnectAsync(CancellationToken ct)
    {
        if (Problem is { } problem)
        {
            return problem;
        }

        if (!Broken)
        {
            return null;
        }

        try
        {
            await CloseAsync();
        }
        catch (Exception)
        {
            // It is broken anyway.
        }

        try
        {
            if (connections.Find(confirmed.Id) is not var (_, _, settings))
            {
                return new Issue("connection-missing");
            }

            var sender = await transport.OpenSenderAsync(settings, ct);
            lock (_lock)
            {
                (_sender, _broken) = (sender, false);
            }

            return null;
        }
        catch (TransportException ex)
        {
            return new Issue("connection-failed", ("reason", ex.Message));
        }
    }

    /// <summary>Sends one message. It never fails: the result is counted, and <see cref="Broken"/> can be set.</summary>
    /// <param name="ct">Stops waiting for the result, even if the transport does not react.</param>
    public async Task SendAsync(string? typeName, TransportMessage message, CancellationToken ct)
    {
        IMessageSender? sender;
        lock (_lock)
        {
            sender = _sender;
        }

        SendResult result;
        try
        {
            result = Problem is not null || sender is null
                ? new SendResult(SendStatus.Refused, "Sending is not allowed.")
                : await sender.SendAsync(confirmed.MarkSent ? SentMark.Add(message, transport) : SentMark.Remove(message, transport), ct).WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            result = new SendResult(SendStatus.NotConfirmed);
        }
        catch (Exception ex)
        {
            result = new SendResult(SendStatus.NotConfirmed, ex.Message);
            lock (_lock)
            {
                // A late result of an earlier connection says nothing about the current one.
                _broken |= sender == _sender;
            }
        }

        Count(typeName, message.Address, result);
    }

    /// <summary>Writes the counts to the history. The next time can work if this one did not.</summary>
    public void SaveProgress()
    {
        var counts = Counts;
        if (counts == _saved)
        {
            return;
        }

        try
        {
            history.Write(entry with { Counts = counts });
            _saved = counts;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The end is written too, and its problem is shown.
        }
    }

    /// <summary>Closes the connection and writes the result to the history.</summary>
    public async Task<Issue?> EndAsync()
    {
        try
        {
            await CloseAsync();
        }
        catch (Exception)
        {
            // All results are known, so a connection that cannot be closed properly does not matter.
        }

        try
        {
            history.Write(entry with { Ended = time.GetUtcNow(), Counts = Counts });
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Issue("history-not-stored", ("reason", ex.Message));
        }
    }

    public async Task CloseAsync()
    {
        IMessageSender? sender;
        lock (_lock)
        {
            (sender, _sender) = (_sender, null);
        }

        if (sender is not null)
        {
            await sender.DisposeAsync().AsTask().WaitAsync(CloseTime);
        }
    }

    private bool IsConfirmed(Connection current) => ReferenceEquals(current, confirmed)
        || (current with { Settings = confirmed.Settings } == confirmed && SameSettings(current.Settings, confirmed.Settings));

    public static bool SameSettings(IReadOnlyDictionary<string, string> one, IReadOnlyDictionary<string, string> other) =>
        one.Count == other.Count && one.All(s => other.TryGetValue(s.Key, out var value) && value == s.Value);

    private void Count(string? typeName, Address address, SendResult result)
    {
        lock (_lock)
        {
            _counts = result.Status switch
            {
                SendStatus.Accepted => _counts with { Accepted = _counts.Accepted + 1 },
                SendStatus.NoReceiver => _counts with { NoReceiver = _counts.NoReceiver + 1 },
                SendStatus.Refused => _counts with { Refused = _counts.Refused + 1 },
                _ => _counts with { NotConfirmed = _counts.NotConfirmed + 1 },
            };
            var key = (typeName, address, result.Status, result.Reason);
            if (result.Status != SendStatus.Accepted && (_failures.ContainsKey(key) || _failures.Count < MaxFailures))
            {
                _failures[key] = _failures.GetValueOrDefault(key) + 1;
            }
        }
    }
}

/// <param name="TypeName">Null for messages that are not in the ICD.</param>
public sealed record SendFailure(string? TypeName, Address Address, SendStatus Status, string Reason, long Messages);
