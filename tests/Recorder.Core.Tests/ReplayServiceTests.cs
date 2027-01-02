using System.Text;
using System.Text.Json.Nodes;
using MessageTransport;
using MessageTransport.Tests;
using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Replay;
using Recorder.Core.Search;
using Recorder.Core.Sending;

namespace Recorder.Core.Tests;

/// <summary>REC-030 to REC-033, with a transport in memory.</summary>
public sealed class ReplayServiceTests : IAsyncDisposable
{
    private const string Reading = "oven.v1.Reading";
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly ReplayTiming Fastest = new(ReplayMode.Fastest);
    private static readonly ReplayTiming Original = new(ReplayMode.Original);

    private readonly InMemoryTransport _transport = new();
    private readonly MemoryHistory _history = new();
    private readonly ConnectionService _connections;
    private readonly CurrentIcd _icd = new(new NoLoader(), new MemoryCatalog(null));
    private ReplayService? _service;
    private IMessageReceiver? _receiver;

    public ReplayServiceTests()
    {
        _connections = new ConnectionService([_transport], new MemorySettings());
        _transport.Create(TestIcd.Topic("oven"));
        _transport.Create(TestIcd.Topic("lab"));
    }

    public async ValueTask DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_same_bytes_arrive_in_the_same_order()
    {
        var messages = Enumerable.Range(0, 3000).Select(i => Message(i, Reading, $$"""{"temperature":{{i}}}""")).ToArray();
        var summary = await Prepare(messages);
        await Begin(summary, Fastest);
        var status = await End();

        Assert.Equal((3000L, 3000L, 3000L, null), (status.Planned, status.Sent, status.Counts.Accepted, status.Problem));
        var received = await Received();
        Assert.Equal(messages.Select(m => Text(m.Message)), received.Select(Text));
        Assert.All(received, m => Assert.Equal("north", (string?)m.Properties["tenant"]));
        Assert.All(received, m => Assert.True(SentMark.IsOn(m, _transport)));
    }

    [Fact]
    public async Task The_summary_counts_types_and_addresses_and_only_what_matches_is_sent()
    {
        var service = Service(Message(0, Reading, """{"temperature":1}"""), Message(1, Reading, """{"temperature":300}""", "lab"),
            Message(2, null, "x"), Message(3, Reading, """{"temperature":301}"""));

        var all = (await service.PrepareAsync(new("1", []), default)).Value!;
        Assert.Equal([Reading, null], all.Types.Select(t => t.TypeName));
        Assert.Equal((3L, Start, Start.AddSeconds(3), 2), (all.Types[0].Messages, all.Types[0].First, all.Types[0].Last, all.Types[0].AddressCount));
        Assert.Equal((TestIcd.Topic("oven"), 2L), (all.Types[0].Addresses[0].Address, all.Types[0].Addresses[0].Messages));

        var hot = (await service.PrepareAsync(new("1", ["temperature > 200"]), default)).Value!;
        await Begin(hot, Fastest);
        await End();
        Assert.Equal(["""{"temperature":300}""", """{"temperature":301}"""], (await Received()).Select(Text));
    }

    [Fact]
    public async Task One_message_can_be_sent()
    {
        var service = Service(Message(0, Reading, "{}"), Message(1, Reading, """{"temperature":5}"""));
        Assert.Equal("message-missing", (await service.PrepareAsync(new("1", [], 3), default)).Issue!.Code);
        await Begin((await service.PrepareAsync(new("1", [], 2), default)).Value!, Fastest);
        await End();
        Assert.Equal("""{"temperature":5}""", Text(Assert.Single(await Received())));
    }

    [Fact]
    public async Task Messages_that_are_not_in_the_ICD_are_sent_only_if_the_user_includes_them()
    {
        var summary = await Prepare(Message(0, Reading, "{}"), Message(1, null, "x"));
        await Begin(summary, Fastest);
        Assert.Equal(1, (await End()).Sent);
        await Begin(summary, Fastest, unrecognized: true);
        Assert.Equal(2, (await End()).Sent);
        Assert.Equal(["{}", "{}", "x"], (await Received()).Select(Text));
    }

    [Fact]
    public async Task Nothing_is_sent_without_permission_and_confirmation()
    {
        var summary = await Prepare(Message(0, Reading, "{}"));
        var closed = Connection("Real", allow: false);
        var open = Connection("Lab");

        Assert.Equal("sending-not-allowed", await Refusal(Request(summary, closed, Fastest)));
        Assert.Equal("connection-changed", await Refusal(Request(summary, open, Fastest) with { ConnectionName = "Other" }));
        Assert.Equal("replay-summary-missing", await Refusal(Request(summary, open, Fastest) with { Messages = 2 }));
        Assert.Equal("replay-summary-missing", await Refusal(Request(summary, open, Fastest) with { SummaryId = "x" }));
        Assert.Equal("connection-missing", await Refusal(Request(summary, open, Fastest) with { ConnectionId = "x" }));
        Assert.Equal("replay-timing-invalid", await Refusal(Request(summary, open, new(ReplayMode.Original, 0))));
        Assert.Equal("replay-timing-invalid", await Refusal(Request(summary, open, new(ReplayMode.Rate, Rate: double.NaN))));
        _history.Full = true;
        Assert.Equal("history-not-stored", await Refusal(Request(summary, open, Fastest)));
        Assert.Empty(await Received());
        Assert.Empty(_history.Entries);
    }

    [Fact]
    public async Task A_replay_is_controlled_step_by_step()
    {
        // An hour between the messages: none of them leaves by itself.
        var summary = await Prepare(Enumerable.Range(0, 5).Select(i => Message(i * 3600, Reading, $"{i}")).ToArray());
        await Begin(summary, Original);
        // A message counts as sent a moment before the next one is known.
        await Until(s => s.Sent == 1 && s.NextIn > TimeSpan.Zero);
        Assert.Equal("replay-running", await Refusal(Request(summary, Connection("Second"), Original)));
        Assert.True(_service!.IsReading("1"));
        Assert.Equal("icd-in-use", _icd.Replace(default, null).Issue!.Code);

        var status = _service.Pause();
        Assert.Equal(ReplayState.Paused, status.State);
        Assert.InRange(status.NextIn, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
        Assert.Equal(Reading, status.Next);

        await _service.StepAsync(default);
        await _service.StepAsync(default);
        status = await Until(s => s.Sent == 3 && s.Counts.Accepted == 3 && s.NextIn > TimeSpan.Zero);
        Assert.Equal((ReplayState.Paused, 0L), (status.State, status.Late));

        // The time went on with the messages, so the next one is an hour away again.
        status = (await _service.ContinueAsync(default)).Value!;
        Assert.Equal(ReplayState.Running, status.State);
        Assert.InRange(status.NextIn, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));

        status = await _service.StopAsync();
        Assert.Equal((ReplayState.Ended, 3L), (status.State, status.Sent));
        Assert.Equal("icd-file-invalid", _icd.Replace(default, null).Issue!.Code);
        Assert.Equal("replay-not-running", (await _service.ContinueAsync(default)).Issue!.Code);
        Assert.Equal(["0", "1", "2"], (await Received()).Select(Text));
    }

    [Fact]
    public async Task A_broken_connection_pauses_and_nothing_continues_by_itself()
    {
        var summary = await Prepare(Enumerable.Range(0, 4).Select(i => Message(i * 3600, Reading, $"{i}")).ToArray());
        await Begin(summary, Original);
        await Until(s => s.Sent == 1);
        _service!.Pause();
        _transport.Break();

        // The connection is opened again on purpose, and no message is skipped.
        await _service.StepAsync(default);
        await Until(s => s.Counts.Accepted == 2);

        var fast = await Prepare(Enumerable.Range(0, 200).Select(i => Message(i, Reading, $"{i}")).ToArray());
        await Begin(fast, new ReplayTiming(ReplayMode.Rate, Rate: 100));
        await Until(s => s.Sent > 5);
        _transport.Break();
        var status = await Until(s => s.State == ReplayState.Paused);
        Assert.Equal("replay-connection-lost", status.Problem!.Code);
        await Task.Delay(100);
        Assert.Equal(status.Sent, _service.Status.Sent);

        status = (await _service.ContinueAsync(default)).Value!;
        Assert.Null(status.Problem);
        status = await End();
        Assert.Equal((200L, 200L), (status.Sent, status.Counts.Accepted + status.Counts.NotConfirmed));
        Assert.InRange(status.Counts.NotConfirmed, 0, 1);
    }

    [Fact]
    public async Task Taking_back_the_permission_pauses_before_the_next_message()
    {
        var summary = await Prepare(Enumerable.Range(0, 500).Select(i => Message(i, Reading, $"{i}")).ToArray());
        var id = Connection("Lab");
        Assert.Null((await _service!.StartAsync(Request(summary, id, new(ReplayMode.Rate, Rate: 100)), default)).Issue);
        await Until(s => s.Sent > 3);

        Save(id, "Lab", allow: false);
        var status = await Until(s => s.State == ReplayState.Paused);
        Assert.Equal(("sending-not-allowed", 0L), (status.Problem!.Code, status.Counts.Refused));
        Assert.Equal("sending-not-allowed", (await _service.ContinueAsync(default)).Issue!.Code);

        // The user confirmed another connection than the one that it is now.
        Save(id, "Real", allow: true);
        Assert.Equal("connection-changed", (await _service.ContinueAsync(default)).Issue!.Code);
        Save(id, "Lab", allow: true);
        Assert.Null((await _service.ContinueAsync(default)).Issue);
        await Until(s => s.Sent > status.Sent + 3);
    }

    [Fact]
    public async Task Addresses_can_be_replaced_for_all_or_for_one_type()
    {
        var summary = await Prepare(Message(0, Reading, "{}"), Message(1, "shop.v1.Order", "{}"));
        await Begin(summary, Fastest, false, new Replacement(null, TestIcd.Topic("none")), new Replacement(Reading, TestIcd.Topic("lab")));
        var status = await End();

        Assert.Equal((1L, 1L), (status.Counts.Accepted, status.Counts.Refused));
        Assert.Equal(new SendFailure("shop.v1.Order", TestIcd.Topic("none"), SendStatus.Refused, "The topic does not exist.", 1), status.Failures.Single());
        Assert.Equal(TestIcd.Topic("lab"), Assert.Single(await Received()).Address);
    }

    [Fact]
    public void Only_the_given_parts_of_an_address_change()
    {
        var destination = new Destination([new(null, new Address(new Dictionary<string, string> { ["exchange"] = "new" }))]);
        Assert.Equal(TestIcd.Address("new", "key"), destination.Of(null, TestIcd.Address("old", "key")));
    }

    [Fact]
    public async Task The_history_has_the_start_and_the_result()
    {
        var summary = await Prepare(Message(0, Reading, "{}"), Message(1, Reading, "{}"));
        await Begin(summary, Fastest);
        await End();

        var (first, last) = (_history.Entries[0], _history.Entries[1]);
        Assert.Equal((first.Id, "Morning", 2L, null), (last.Id, first.Source, first.Planned, first.Ended));
        Assert.Equal(2, last.Counts.Accepted);
        Assert.NotNull(last.Ended);
    }

    [Fact]
    public async Task The_mark_can_be_turned_off_for_a_connection()
    {
        var summary = await Prepare(Message(0, Reading, "{}"));
        await Listen();
        var id = Connection("Lab", mark: false);
        await _service!.StartAsync(Request(summary, id, Fastest), default);
        await End();
        Assert.False(SentMark.IsOn(Assert.Single(await Received()), _transport));
    }

    [Fact]
    public async Task The_mark_of_an_earlier_replay_is_removed_if_marks_are_off()
    {
        var recorded = Message(0, Reading, "{}");
        var summary = await Prepare(recorded with { Message = SentMark.Add(recorded.Message, _transport) });
        await Listen();
        await _service!.StartAsync(Request(summary, Connection("Lab", mark: false), Fastest), default);
        await End();
        Assert.False(SentMark.IsOn(Assert.Single(await Received()), _transport));
    }

    /// <summary>Messages on their way cannot be called back, so there are only a few of them.</summary>
    [Fact]
    public async Task A_slow_connection_gets_few_messages_ahead_and_a_stop_does_not_wait_for_it()
    {
        var summary = await Prepare(Enumerable.Range(0, 2000).Select(i => Message(i, Reading, $"{i}")).ToArray());
        await Begin(summary, new ReplayTiming(ReplayMode.Rate, Rate: 1000));
        _transport.Stall();

        var status = await Until(s => s.Behind > TimeSpan.FromMilliseconds(200));
        Assert.Equal(ReplayState.Running, status.State);
        _service!.Pause();
        var sent = _service.Status.Sent;
        Assert.InRange(sent - _service.Status.Counts.Accepted, 1, 100);

        status = await _service.StopAsync().WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal((ReplayState.Ended, sent), (status.State, status.Sent));
        Assert.Equal(sent, status.Counts.Accepted + status.Counts.NotConfirmed);
        Assert.Equal(0, _transport.OpenSenders);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pause_or_a_stop_while_it_connects_again_is_stronger(bool stop)
    {
        var summary = await Prepare(Enumerable.Range(0, 500).Select(i => Message(i, Reading, $"{i}")).ToArray());
        await Begin(summary, new ReplayTiming(ReplayMode.Rate, Rate: 100));
        await Until(s => s.Sent > 2);
        _transport.Break();
        var sent = (await Until(s => s.State == ReplayState.Paused)).Sent;

        _transport.Stall();
        var resuming = _service!.ContinueAsync(default);
        if (stop)
        {
            await _service.StopAsync();
            Assert.Equal("replay-not-running", (await resuming).Issue!.Code);
            _transport.Resume();
        }
        else
        {
            _service.Pause();
            _transport.Resume();
            Assert.Equal(ReplayState.Paused, (await resuming).Value!.State);
        }

        await Task.Delay(100);
        Assert.Equal(sent, _service.Status.Sent);
        Assert.Equal(stop ? 0 : 1, _transport.OpenSenders);
    }

    [Fact]
    public async Task A_replacement_that_changes_nothing_is_refused()
    {
        var request = Request(await Prepare(Message(0, Reading, "{}")), Connection("Lab"), Fastest);
        foreach (var wrong in new Replacement?[]
        {
            null, new(null, TestIcd.Address("x", "y")), new("oven.v1.Readin", TestIcd.Topic("lab")), new(null, new Address(new Dictionary<string, string>())),
        })
        {
            Assert.Equal("replay-address-invalid", await Refusal(request with { Replacements = [wrong!] }));
        }

        Assert.Equal(0, _transport.OpenSenders);
    }

    [Fact]
    public async Task Another_server_behind_the_confirmed_name_is_refused()
    {
        var request = Request(await Prepare(Message(0, Reading, "{}")), Connection("Lab"), Fastest);
        Assert.Equal("connection-changed", await Refusal(request with { ConnectionSettings = new Dictionary<string, string> { ["host"] = "old" } }));
    }

    /// <summary>Only a crafted recording has one.</summary>
    [Fact]
    public async Task An_empty_type_name_is_not_the_same_as_none()
    {
        var summary = await Prepare(Message(0, Reading, "{}"), Message(1, null, "x"), Message(2, "", "y"));
        Assert.Equal(3, summary.Types.Count);
    }

    [Theory]
    [InlineData(ReplayMode.Original, 1, 0, 30)]
    [InlineData(ReplayMode.Original, 10, 0, 3)]
    [InlineData(ReplayMode.Original, 0.1, 0, 300)]
    [InlineData(ReplayMode.Rate, 0, 4, 1.25)]
    [InlineData(ReplayMode.Fastest, 0, 0, 0)]
    public void The_time_of_a_message_depends_on_the_mode(ReplayMode mode, double factor, double rate, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), new ReplayTiming(mode, factor, rate).DueAt(5, TimeSpan.FromSeconds(30)));

    [Fact]
    public async Task The_intervals_are_kept()
    {
        var summary = await Prepare(Enumerable.Range(0, 6).Select(i => Message(i, Reading, $"{i}")).ToArray());
        await Begin(summary, new ReplayTiming(ReplayMode.Original, 10));
        await End();

        // Never early. How late depends on the computer, and is measured in tests/Load.
        var times = (await Events()).Select(e => e.Time).ToList();
        Assert.All(times.Index(), t => Assert.True(t.Item - times[0] >= TimeSpan.FromMilliseconds((t.Index * 100) - 30)));
    }

    private static RecordedMessage Message(int second, string? typeName, string content, string topic = "oven") => new(
        Start.AddSeconds(second), typeName,
        new TransportMessage(TestIcd.Topic(topic), null, new JsonObject { ["tenant"] = "north" }, Encoding.UTF8.GetBytes(content)));

    private static string Text(TransportMessage message) => Encoding.UTF8.GetString(message.Body.Span);

    private ReplayRequest Request(ReplaySummary summary, string connection, ReplayTiming timing) => new(
        summary.Id, connection, _connections.All.Single(c => c.Id == connection).Name, new Dictionary<string, string>(), summary.Types.Where(t => t.TypeName is not null).Sum(t => t.Messages), false, timing, []);

    private ReplayService Service(params RecordedMessage[] messages)
    {
        var store = new OneRecording(new MemoryReader(messages));
        return _service = new ReplayService(
            _icd, _connections, new SearchService(store, new JsonCodec()), store, new SendGuard(_connections, _history, TimeProvider.System), TimeProvider.System);
    }

    private async Task<ReplaySummary> Prepare(params RecordedMessage[] messages)
    {
        if (_service is not null)
        {
            await _service.DisposeAsync();
        }

        return (await Service(messages).PrepareAsync(new("1", []), default)).Value!;
    }

    private string Connection(string name, bool allow = true, bool mark = true) => Save(null, name, allow, mark);

    private string Save(string? id, string name, bool allow, bool mark = true) => _connections.Save(
        id, new ConnectionInput(name, "memory", allow, new Dictionary<string, string>(), mark), new Dictionary<string, string?>()).Value!.Id;

    private async Task Begin(ReplaySummary summary, ReplayTiming timing, bool unrecognized = false, params Replacement[] replacements)
    {
        await Listen();
        var id = _connections.All.FirstOrDefault(c => c.Name == "Default")?.Id ?? Connection("Default");
        var request = Request(summary, id, timing) with { IncludeUnrecognized = unrecognized, Replacements = replacements };
        request = unrecognized ? request with { Messages = summary.Types.Sum(t => t.Messages) } : request;
        Assert.Null((await _service!.StartAsync(request, default)).Issue);
    }

    private async Task<string> Refusal(ReplayRequest request)
    {
        await Listen();
        return (await _service!.StartAsync(request, default)).Issue!.Code;
    }

    private async Task Listen() => _receiver ??= await _transport.OpenReceiverAsync(
        new(new Dictionary<string, string>()), [TestIcd.Topic("oven"), TestIcd.Topic("lab")], new ArrivalClock(TimeProvider.System), default);

    private Task<ReplayStatus> End() => Until(s => s.State == ReplayState.Ended);

    private async Task<ReplayStatus> Until(Predicate<ReplayStatus> condition)
    {
        for (var i = 0; ; i++)
        {
            var status = _service!.Status;
            if (condition(status))
            {
                return status;
            }

            Assert.True(i < 1000, status.ToString());
            await Task.Delay(10);
        }
    }

    private async Task<List<TransportMessage>> Received() => [.. (await Events()).Select(e => e.Message)];

    private async Task<List<MessageReceived>> Events()
    {
        await _receiver!.StopAsync();
        var result = new List<MessageReceived>();
        await foreach (var received in _receiver.ReadAsync(default))
        {
            if (received is MessageReceived message)
            {
                result.Add(message);
            }
        }

        return result;
    }
}
