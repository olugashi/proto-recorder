using MessageTransport;
using Recorder.Core.Ports;

namespace Recorder.Core.Recording;

/// <summary>Counts what is recorded. One thread writes and others read.</summary>
internal sealed class RecordingCounters(TimeProvider time)
{
    private const int RateSeconds = 5;
    private const int MaxGaps = 100;

    private readonly Lock _lock = new();
    private readonly long _start = time.GetTimestamp();
    private readonly Dictionary<string, Counter> _types = new(StringComparer.Ordinal);
    private readonly Queue<RecordedGap> _gaps = [];
    private readonly HashSet<Address> _waiting = [];
    private long _gapCount;
    private long _replayed;
    private bool _connected = true;
    private TimeSpan? _duration;

    public void Included(string? typeName, int bytes)
    {
        lock (_lock)
        {
            var counter = Of(typeName);
            counter.Messages++;
            counter.Bytes += bytes;
            var second = Second();
            var slot = second % RateSeconds;
            if (counter.Seconds[slot] != second)
            {
                (counter.Seconds[slot], counter.Counts[slot]) = (second, 0);
            }

            counter.Counts[slot]++;
        }
    }

    public void Rejected(string? typeName)
    {
        lock (_lock)
        {
            Of(typeName).Rejected++;
        }
    }

    public void Replayed()
    {
        lock (_lock)
        {
            _replayed++;
        }
    }

    public void Gap(RecordedGap gap)
    {
        lock (_lock)
        {
            _gapCount++;
            _gaps.Enqueue(gap);
            if (_gaps.Count > MaxGaps)
            {
                _gaps.Dequeue();
            }
        }
    }

    public void Connected(bool connected)
    {
        lock (_lock)
        {
            _connected = connected;
        }
    }

    public void Waiting(Address address, bool waiting)
    {
        lock (_lock)
        {
            _ = waiting ? _waiting.Add(address) : _waiting.Remove(address);
        }
    }

    /// <summary>The duration stays as it is now.</summary>
    public void End()
    {
        lock (_lock)
        {
            _duration ??= time.GetElapsedTime(_start);
            _connected = false;
        }
    }

    public RecordingStatus Status(RecordingState state, string id, string name, RecordingPlan plan, DateTimeOffset started, long fileSize, Issue? problem)
    {
        lock (_lock)
        {
            var second = Second();
            var elapsed = _duration ?? time.GetElapsedTime(_start);

            // The current second is not complete, so the seconds before it count.
            var seconds = Math.Clamp(second, 1, RateSeconds - 1);
            var types = _types.Select(t => new TypeCount(t.Key == "" ? null : t.Key, t.Value.Messages, t.Value.Bytes, t.Value.Rejected,
                    state == RecordingState.Stopped ? 0 : (double)t.Value.CountBetween(second - seconds, second) / seconds))
                .OrderBy(t => t.TypeName, StringComparer.Ordinal).ToList();
            return new RecordingStatus(state, id, name, plan, started, elapsed, _connected, fileSize, types.Sum(t => t.Messages),
                types.Sum(t => t.Rejected), _replayed, types, _gapCount, [.. _gaps], [.. _waiting], problem);
        }
    }

    private long Second() => (long)time.GetElapsedTime(_start).TotalSeconds;

    private Counter Of(string? typeName)
    {
        if (!_types.TryGetValue(typeName ?? "", out var counter))
        {
            _types[typeName ?? ""] = counter = new Counter();
        }

        return counter;
    }

    private sealed class Counter
    {
        public long Messages { get; set; }

        public long Bytes { get; set; }

        public long Rejected { get; set; }

        public long[] Seconds { get; } = new long[RateSeconds];

        public int[] Counts { get; } = new int[RateSeconds];

        public long CountBetween(long from, long to) =>
            Seconds.Zip(Counts).Where(s => s.First >= from && s.First < to).Sum(s => (long)s.Second);
    }
}
