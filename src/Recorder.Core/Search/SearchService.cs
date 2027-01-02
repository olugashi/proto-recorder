using System.Globalization;
using Recorder.Core.Filters;
using Recorder.Core.Ports;

namespace Recorder.Core.Search;

/// <summary>Opens recordings and searches in them.</summary>
public sealed class SearchService(IRecordingStore store, IMessageCodec codec)
{
    private const int MaxRows = 500;
    private const int MaxGaps = 1000;
    private const int MaxBody = 65_536;

    /// <summary>A closed browser does not end its search, so the oldest one makes room.</summary>
    private const int MaxSearches = 8;

    private readonly Lock _lock = new();
    private readonly List<RecordingSearch> _searches = [];

    public Outcome<OpenedRecording> Open(string recordingId) => Read<OpenedRecording>(recordingId, reader => new OpenedRecording(
        reader.Info, reader.Icd, reader.Types,
        [.. reader.Gaps(MaxGaps).Select(g => new GapMark(g.Gap.Time, g.Gap.From, g.Gap.Kind, g.Gap.Lost, g.Gap.Reason, g.AfterMessage))]));

    /// <summary>Starts to search for the messages that match all conditions.</summary>
    public Outcome<SearchStatus> Start(string recordingId, IReadOnlyList<string> conditions)
    {
        var created = Create(recordingId, conditions);
        if (created.Value is not { } search)
        {
            return created.Issue!;
        }

        lock (_lock)
        {
            _searches.Add(search);
            if (_searches.Count > MaxSearches)
            {
                _ = _searches[0].StopAsync();
                _searches.RemoveAt(0);
            }
        }

        return search.Status;
    }

    /// <summary>Starts a search that only the caller uses.</summary>
    internal Outcome<RecordingSearch> Create(string recordingId, IReadOnlyList<string> conditions) => Read<RecordingSearch>(recordingId, reader =>
    {
        var filters = new List<MessageFilter>();
        foreach (var condition in conditions)
        {
            var filter = Filter(reader, condition ?? "");
            if (filter.Issue is { } issue)
            {
                var index = filters.Count.ToString(CultureInfo.InvariantCulture);
                return issue with { Parameters = issue.Parameters.Append(new("condition", index)).ToDictionary() };
            }

            filters.Add(filter.Value!);
        }

        return new RecordingSearch(recordingId, reader, codec, filters);
    });

    public Issue? Check(string recordingId, string condition) => Read(recordingId, reader => Filter(reader, condition)).Issue;

    public Outcome<SearchStatus> Status(string searchId) => Use<SearchStatus>(searchId, search => search.Status);

    public Outcome<RowPage> Rows(string searchId, long from, int count, IReadOnlyList<string> columns) =>
        Use<RowPage>(searchId, search => search.Rows(from, Math.Clamp(count, 0, MaxRows), columns));

    public Outcome<Timeline> Timeline(string searchId, int buckets) => Use<Timeline>(searchId, search => search.Timeline(buckets));

    public Outcome<Position> PositionOf(string searchId, DateTimeOffset time) => Use<Position>(searchId, search => search.PositionOf(time));

    public Outcome<MessageContent> Message(string recordingId, long number) => Read<MessageContent>(recordingId, reader =>
    {
        if (reader.Read([number], MessageParts.All).SingleOrDefault() is not { } stored)
        {
            return new Issue("message-missing");
        }

        var (time, typeName, message) = stored.Recorded;
        var decoded = typeName is null ? null : codec.Decode(reader.Icd, typeName, message.Body);
        return new MessageContent(number, time, typeName, message.Address, message.TypeHint, stored.Size, message.Properties, decoded?.Content,
            decoded?.Unknown ?? [], decoded?.Error, message.Body[..Math.Min(message.Body.Length, MaxBody)]);
    });

    public Task StopAsync(string searchId) => StopAsync(s => s.Id == searchId);

    /// <summary>Stops all searches in a recording, so that its file can be deleted.</summary>
    public Task StopAllAsync(string recordingId) => StopAsync(s => s.RecordingId == recordingId);

    private static Outcome<MessageFilter> Filter(IRecordingReader reader, string condition) =>
        MessageFilter.Create(condition, reader.Icd, [.. reader.Icd.Messages.Select(m => m.TypeName)]);

    private async Task StopAsync(Predicate<RecordingSearch> condition)
    {
        List<RecordingSearch> stopped;
        lock (_lock)
        {
            stopped = _searches.FindAll(condition);
            _searches.RemoveAll(condition);
        }

        await Task.WhenAll(stopped.Select(s => s.StopAsync()));
    }

    private Outcome<T> Read<T>(string recordingId, Func<IRecordingReader, Outcome<T>> action)
        where T : class
    {
        var reader = store.Open(recordingId);
        return reader.Issue is { } issue ? issue : Try(() => action(reader.Value!));
    }

    private Outcome<T> Use<T>(string searchId, Func<RecordingSearch, Outcome<T>> action)
        where T : class
    {
        RecordingSearch? search;
        lock (_lock)
        {
            search = _searches.Find(s => s.Id == searchId);
        }

        return search is null ? new Issue("search-missing") : Try(() => action(search));
    }

    private static Outcome<T> Try<T>(Func<Outcome<T>> action)
        where T : class
    {
        try
        {
            return action();
        }
        catch (IOException ex)
        {
            return new Issue("recording-damaged", ("reason", ex.Message));
        }
        catch (Exception ex)
        {
            // An imported recording can be wrong in a way that the import does not check.
            return new Issue("search-failed", ("reason", ex.Message));
        }
    }
}
