using System.Collections.Concurrent;
using Recorder.Core.Filters;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Search;

/// <summary>Finds the messages of one recording that match all conditions. The matches can be read while it runs.</summary>
internal sealed class RecordingSearch
{
    private const int BlockSize = 2000;
    private const int MaxBuckets = 1000;

    /// <summary>The start of the year 9999, in microseconds since 1970.</summary>
    private const double MaxTime = 253_370_764_800_000_000;

    private readonly IRecordingReader _reader;
    private readonly IMessageCodec _codec;
    private readonly IReadOnlyList<MessageFilter> _filters;
    private readonly Dictionary<string, IcdMessage> _messages;
    private readonly MatchList _matches = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _running;
    private long _scanned;
    private volatile Issue? _problem;

    public RecordingSearch(string recordingId, IRecordingReader reader, IMessageCodec codec, IReadOnlyList<MessageFilter> filters)
    {
        (RecordingId, _reader, _codec, _filters) = (recordingId, reader, codec, filters);
        _messages = reader.Icd.Messages.ToDictionary(m => m.TypeName);
        _running = filters.Count == 0 ? Task.CompletedTask : Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
    }

    public string Id { get; } = Guid.NewGuid().ToString("N");

    public string RecordingId { get; }

    public SearchStatus Status
    {
        get
        {
            // First, so that a finished search has all matches.
            var done = _running.IsCompleted;
            return new SearchStatus(Id, Total, IsAll ? Total : Interlocked.Read(ref _scanned), IsAll ? Total : _matches.Count, done, _problem);
        }
    }

    private long Total => _reader.Info.Messages;

    /// <summary>Without a condition, nothing must be searched.</summary>
    private bool IsAll => _filters.Count == 0;

    /// <summary>Ends when all matches are known. It never fails: a problem is in <see cref="Status"/>.</summary>
    public Task Completion => _running;

    public IRecordingReader Reader => _reader;

    public Task StopAsync()
    {
        _stop.Cancel();
        return _running;
    }

    public RowPage Rows(long from, int count, IReadOnlyList<string> columns)
    {
        from = Math.Max(from, 0);
        var paths = columns.Select(FieldPath.Parse).ToList();

        // The content is always needed, to show what is damaged.
        var parts = paths.Aggregate(MessageParts.Body, (all, path) => all | MessageFilter.PartsFor(path));
        return new RowPage(from, [.. Read(from, count, parts).Select((m, i) => RowOf(from + i, m, paths))]);
    }

    /// <summary>Reads matches, one at a time. The first one has the index 0.</summary>
    public IEnumerable<StoredMessage> Read(long from, int count, MessageParts parts) =>
        IsAll ? _reader.Read(from + 1, count, parts) : _reader.Read(_matches.Slice(from, count), parts);

    public Position PositionOf(DateTimeOffset time) => new(IndexOf(_reader.FirstAt([time])[0]));

    public Timeline Timeline(int buckets)
    {
        buckets = Math.Clamp(buckets, 1, MaxBuckets);
        var from = _reader.Info.Started;
        var to = _reader.Info.Ended > from ? _reader.Info.Ended : from.AddMilliseconds(1);
        var inner = _reader.FirstAt([.. Enumerable.Range(1, buckets - 1).Select(i => from + ((to - from) * ((double)i / buckets)))]);
        long[] limits = [1, .. inner, Total + 1];
        return new Timeline(from, to, Differences(limits), Differences([.. limits.Select(IndexOf)]));
    }

    private static List<long> Differences(long[] limits) => [.. limits.Zip(limits.Skip(1), (start, end) => end - start)];

    private long IndexOf(long number) => IsAll ? number - 1 : _matches.IndexOf(number);

    private Row RowOf(long index, StoredMessage stored, IReadOnlyList<FieldPath> columns)
    {
        var recorded = stored.Recorded;
        var message = Filtered(stored);

        // A value belongs to the tree of the message, and must be copied to be in another one.
        return new Row(index, stored.Number, recorded.Time, recorded.TypeName, recorded.Message.Address, recorded.Message.TypeHint, stored.Size,
            message.Decoded?.Error is not null, message.Decoded?.Unknown.Count > 0,
            [.. columns.Select(c => message.TryGet(c, out var value) ? value?.DeepClone() : null)]);
    }

    private FilteredMessage Filtered(StoredMessage stored) => new(
        stored.Recorded, stored.Recorded.TypeName is { } name ? _messages.GetValueOrDefault(name) : null, stored.Size, _reader.Icd, _codec);

    private void Run()
    {
        try
        {
            var (first, end) = Range();
            var parts = _filters.Aggregate(MessageParts.None, (all, filter) => all | filter.Needs);
            var starts = Blocks(first, end);

            // Every block is read and decoded on its own thread. The results come in the order of the recording.
            var blocks = Partitioner.Create(starts, EnumerablePartitionerOptions.NoBuffering).AsParallel().AsOrdered()
                .WithCancellation(_stop.Token)
                .WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 1))
                .WithMergeOptions(ParallelMergeOptions.NotBuffered)
                .Select(start => Scan(start, Math.Min(BlockSize, end - start), parts));
            Interlocked.Add(ref _scanned, first - 1);
            foreach (var (count, numbers) in blocks)
            {
                _matches.Add(numbers);
                Interlocked.Add(ref _scanned, count);
            }

            Interlocked.Add(ref _scanned, Total - end + 1);
        }
        catch (OperationCanceledException)
        {
            // Nobody needs the result any more.
        }
        catch (Exception ex)
        {
            // Whatever it is, the user must not think that these are all matches.
            var cause = (ex as AggregateException)?.InnerException ?? ex;
            _problem = new Issue(cause is IOException ? "recording-damaged" : "search-failed", ("reason", cause.Message));
        }
    }

    /// <summary>The numbers of the messages in the time of the conditions. The end is not included.</summary>
    private (long First, long End) Range()
    {
        var from = _filters.Max(f => f.TimeRange.From);
        var to = _filters.Min(f => f.TimeRange.To);
        var limits = _reader.FirstAt([TimeOf(from), TimeOf(to + 1)]);
        
        // The conditions can exclude each other.
        return (limits[0], Math.Max(limits[0], limits[1]));
    }

    private static IEnumerable<long> Blocks(long first, long end)
    {
        for (var start = first; start < end; start += BlockSize)
        {
            yield return start;
        }
    }

    private static DateTimeOffset TimeOf(double microseconds) =>
        DateTimeOffset.UnixEpoch.AddTicks((long)Math.Clamp(microseconds, 0, MaxTime) * TimeSpan.TicksPerMicrosecond);

    private (long Count, IReadOnlyList<long> Matches) Scan(long start, long count, MessageParts parts) =>
        (count, [.. _reader.Read(start, count, parts).Where(IsMatch).Select(m => m.Number)]);

    private bool IsMatch(StoredMessage stored)
    {
        _stop.Token.ThrowIfCancellationRequested();
        var message = Filtered(stored);
        return _filters.All(f => f.Matches(message));
    }
}
