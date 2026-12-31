using System.Text;
using System.Text.Json.Nodes;
using MessageTransport;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Search;

namespace Recorder.Core.Tests;

/// <summary>REC-020 and REC-021.</summary>
public class SearchServiceTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly RecordedMessage[] Messages =
    [
        Reading(0, "oven", """{"temperature":100}"""),
        Reading(1, "oven", """{"temperature":250,"by_name":{"a b":7}}""", """{"headers":{"x-tenant":"north"}}""", "hint.A"),
        new(Start.AddSeconds(2), null, new TransportMessage(TestIcd.Topic("other"), "hint.B", [], new byte[] { 1, 2 })),
        Reading(3, "oven", "damaged"),
        new(Start.AddSeconds(4), "shop.v1.Order", new TransportMessage(TestIcd.Topic("shop"), null, [], "{}"u8.ToArray())),
    ];

    [Theory]
    [InlineData("$module == 'oven'", 1, 2, 4)]
    [InlineData("$message == 'Order' || $message == 'Reading'", 1, 2, 4, 5)]
    [InlineData("$message != 'Reading'", 3, 5)]
    [InlineData("$sender == 'kitchen'", 1, 2, 4)]
    [InlineData("$receiver ~= 'DISP'", 1, 2, 4)]
    [InlineData("$address.topic == 'shop'", 5)]
    [InlineData("$address.none == 'shop'")]
    [InlineData("$size == 2", 3, 5)]
    [InlineData("$hint ~= 'hint'", 2, 3)]
    [InlineData("$recognized == false", 3)]
    [InlineData("$damaged == true", 4)]
    [InlineData("$property.headers[\"x-tenant\"] == 'north'", 2)]
    [InlineData("by_name[\"a b\"] > 5", 2)]
    [InlineData("temperature > 200", 2)]
    [InlineData("$message == 'Reading' && !(temperature > 200)", 1, 4)]
    [InlineData("$time >= '2030-01-01T00:00:01Z' && $time < '2030-01-01T02:00:03+02:00'", 2, 3)]
    [InlineData("$time == '2030-01-01T00:00:03'", 4)]
    [InlineData("$time > '2030-01-01T00:00:03' || $size == 2", 3, 5)]
    [InlineData("!($time > '2030-01-01T00:00:00')", 1)]
    [InlineData("$time > '2031-01-01'")]
    public async Task Every_level_can_be_filtered(string condition, params int[] expected) =>
        Assert.Equal(expected.Select(e => (long)e), await Find(Messages, condition));

    [Fact]
    public async Task All_conditions_must_match() => Assert.Equal([2L], await Find(Messages, "$module == 'oven'", "$hint ~= 'hint'"));

    [Theory]
    [InlineData("$modul == 'x'", "filter-field-unknown", "0")]
    [InlineData("$module.x == 'x'", "filter-field-unknown", "0")]
    [InlineData("$address.topic.x == 'x'", "filter-field-unknown", "0")]
    [InlineData("$address == 'x'", "filter-field-unknown", "0")]
    [InlineData("$size > 1 && temprature > 5", "filter-field-unknown", "13")]
    [InlineData("$time > 'yesterday'", "filter-time-invalid", "8")]
    [InlineData("$time > 5", "filter-time-invalid", "8")]
    [InlineData("$time ~= '2030'", "filter-invalid", "6")]
    [InlineData("$ == 5", "filter-invalid", "0")]
    public void A_mistake_has_its_condition_and_position(string condition, string code, string position)
    {
        var issue = Service(Messages).Start("1", ["$size > 0", condition]).Issue!;
        Assert.Equal((code, "1", position), (issue.Code, issue.Parameters["condition"], issue.Parameters["position"]));
        Assert.Equal(code, Service(Messages).Check("1", condition)!.Code);
    }

    [Fact]
    public async Task Matches_of_many_blocks_stay_in_order()
    {
        var messages = Enumerable.Range(0, 50_001).Select(i => Reading(i, "oven", $$"""{"temperature":{{i % 3}}}""")).ToArray();
        var service = Service(messages);

        var status = await Search(service, "temperature == 1");

        Assert.Equal((50_001L, 50_001L, 16_667L), (status.Total, status.Scanned, status.Matches));
        Assert.Equal([5000L, 5001, 5002], service.Rows(status.Id, 5000, 3, []).Value!.Rows.Select(r => r.Index));
        Assert.Equal([15_002L, 15_005, 15_008], service.Rows(status.Id, 5000, 3, []).Value!.Rows.Select(r => r.Number));
        Assert.Equal(16_667, service.Timeline(status.Id, 100).Value!.Matches.Sum());
        Assert.Equal(1, service.PositionOf(status.Id, Start.AddSeconds(2)).Value!.Index);
        Assert.Equal(16_667, service.PositionOf(status.Id, Start.AddDays(9)).Value!.Index);
    }

    [Fact]
    public async Task A_long_condition_is_as_fast_as_a_short_one()
    {
        var condition = string.Join(" && ", Enumerable.Repeat("$size > 0", 200));
        Assert.Equal(5, (await Find(Messages, condition)).Count());
    }

    [Fact]
    public async Task Times_that_exclude_each_other_match_nothing()
    {
        var status = await Search(Service(Messages), "$time > '2030-01-01T00:00:03Z'", "$time < '2030-01-01T00:00:01Z'");
        Assert.Equal((5L, 5L, 0L), (status.Total, status.Scanned, status.Matches));
    }

    [Fact]
    public void Without_a_condition_everything_is_there_immediately()
    {
        var service = Service(Messages);
        var status = service.Start("1", []).Value!;
        Assert.Equal((5L, 5L, true), (status.Matches, status.Scanned, status.Done));

        var rows = service.Rows(status.Id, 1, 10, ["temperature", "$size", "$property.headers[\"x-tenant\"]", "none"]).Value!.Rows;
        Assert.Equal([2L, 3, 4, 5], rows.Select(r => r.Number));
        Assert.Equal(["250", "39", "\"north\"", null], rows[0].Values.Select(v => v?.ToJsonString()));
        Assert.Equal([false, false, true, false], rows.Select(r => r.Damaged));

        var timeline = service.Timeline(status.Id, 4).Value!;
        Assert.Equal([1L, 1, 1, 2], timeline.All);
        Assert.Equal(timeline.All, timeline.Matches);
    }

    [Fact]
    public void One_message_is_shown_with_everything()
    {
        var service = Service(Messages);
        var message = service.Message("1", 2).Value!;
        Assert.Equal((2L, "oven.v1.Reading", "hint.A", "250"),
            (message.Number, message.TypeName, message.Hint, message.Content!["temperature"]!.ToJsonString()));
        Assert.Null(service.Message("1", 3).Value!.Content);
        Assert.NotNull(service.Message("1", 4).Value!.Error);
        Assert.Equal("message-missing", service.Message("1", 6).Issue!.Code);
    }

    [Fact]
    public async Task A_recording_that_cannot_be_read_ends_the_search_with_a_problem()
    {
        var reader = new Reader(Messages);
        var service = new SearchService(new Store(reader), new JsonCodec());
        reader.Error = "The disk is gone.";
        Assert.Equal("The disk is gone.", (await Search(service, "$size > 0")).Problem!.Parameters["reason"]);
        Assert.Equal("recording-damaged", service.Message("1", 1).Issue!.Code);
    }

    [Fact]
    public async Task Only_the_latest_searches_are_kept()
    {
        var service = Service(Messages);
        var first = service.Start("1", []).Value!.Id;
        var others = Enumerable.Range(0, 8).Select(_ => service.Start("1", []).Value!.Id).ToList();
        Assert.Equal("search-missing", service.Status(first).Issue!.Code);
        Assert.Null(service.Status(others[0]).Issue);
        await service.StopAllAsync("1");
        Assert.Equal("search-missing", service.Status(others[7]).Issue!.Code);
    }

    [Fact]
    public void Filters_are_saved_by_name()
    {
        var service = new FilterService(new MemorySettings());
        Assert.Equal("filter-name-required", service.Save(new SavedFilter(" ", []))!.Code);
        service.Save(new SavedFilter("Hot", ["a > 1"]));
        service.Save(new SavedFilter(" hot ", ["a > 2"]));
        Assert.Equal(("hot", "a > 2"), (service.All.Single().Name, service.All.Single().Conditions.Single()));
        service.Delete("HOT");
        Assert.Empty(service.All);
    }

    private static RecordedMessage Reading(int second, string topic, string content, string properties = "{}", string? hint = null) => new(
        Start.AddSeconds(second), "oven.v1.Reading",
        new TransportMessage(TestIcd.Topic(topic), hint, JsonNode.Parse(properties)!.AsObject(), Encoding.UTF8.GetBytes(content)));

    private static SearchService Service(RecordedMessage[] messages) => new(new Store(new Reader(messages)), new JsonCodec());

    private static async Task<IEnumerable<long>> Find(RecordedMessage[] messages, params string[] conditions)
    {
        var service = Service(messages);
        var status = await Search(service, conditions);
        Assert.Null(status.Problem);
        return service.Rows(status.Id, 0, 100, []).Value!.Rows.Select(r => r.Number);
    }

    private static async Task<SearchStatus> Search(SearchService service, params string[] conditions)
    {
        var start = service.Start("1", conditions);
        Assert.Null(start.Issue);
        for (var i = 0; ; i++)
        {
            var status = service.Status(start.Value!.Id).Value!;
            if (status.Done)
            {
                return status;
            }

            Assert.True(i < 1000);
            await Task.Delay(10);
        }
    }

    private sealed class Store(IRecordingReader reader) : IRecordingStore
    {
        public Outcome<IRecordingReader> Open(string id) => Outcome<IRecordingReader>.Of(reader);

        public IReadOnlyList<RecordingInfo> List() => throw new NotSupportedException();

        public IRecordingWriter Create(NewRecording recording) => throw new NotSupportedException();

        public Issue? Update(string id, string name, string description) => throw new NotSupportedException();

        public Issue? Delete(string id) => throw new NotSupportedException();

        public Outcome<Stream> Export(string id) => throw new NotSupportedException();

        public Task<Outcome<RecordingInfo>> ImportAsync(Stream file, CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>Returns only the parts that were asked for, so that a wrong request is noticed.</summary>
    private sealed class Reader(RecordedMessage[] messages) : IRecordingReader
    {
        public string? Error { get; set; }

        public RecordingInfo Info { get; } = new(
            "1", "", "", "", "", "", "", messages[0].Time, messages[^1].Time, messages.Length, 0, 0, true, null, false);

        public IcdCatalog Icd { get; } = Create();

        public IReadOnlyList<string> Types => [];

        public IReadOnlyList<StoredGap> Gaps(int count) => [];

        public IEnumerable<StoredMessage> Read(long from, long count, MessageParts parts) =>
            Read([.. Enumerable.Range((int)from, (int)count).Select(n => (long)n)], parts);

        public IEnumerable<StoredMessage> Read(IReadOnlyList<long> numbers, MessageParts parts) =>
            Error is not null ? throw new IOException(Error) : numbers.Where(n => n <= messages.Length).Select(n =>
            {
                var recorded = messages[n - 1];
                return new StoredMessage(n, recorded with
                {
                    Message = recorded.Message with
                    {
                        Properties = parts.HasFlag(MessageParts.Properties) ? recorded.Message.Properties : [],
                        Body = parts.HasFlag(MessageParts.Body) ? recorded.Message.Body : default,
                    },
                }, recorded.Message.Body.Length);
            });

        public IReadOnlyList<long> FirstAt(IReadOnlyList<DateTimeOffset> times) =>
            [.. times.Select(t => (long)messages.TakeWhile(m => m.Time < t).Count() + 1)];

        private static IcdCatalog Create()
        {
            var icd = TestIcd.WithFields(TestIcd.Message("shop.v1.Order", null, null));
            return icd with { Messages = [icd.Messages[0] with { Sender = "kitchen", Receiver = "display" }, .. icd.Messages.Skip(1)] };
        }
    }
}
