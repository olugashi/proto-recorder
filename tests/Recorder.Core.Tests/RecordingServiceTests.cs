using System.Text;
using System.Text.Json.Nodes;
using MessageTransport;
using MessageTransport.Tests;
using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Recording;

namespace Recorder.Core.Tests;

/// <summary>REC-011 to REC-013, with a transport and a store in memory.</summary>
public sealed class RecordingServiceTests : IAsyncLifetime
{
    private const string Reading = "oven.v1.Reading";
    private const string Order = "shop.v1.Order";

    private readonly InMemoryTransport _transport = new();
    private readonly MemoryRecordings _store = new();
    private readonly CurrentIcd _icd = new(new NoLoader(), new MemoryCatalog(TestIcd.WithFields(
        new IcdMessage(Order, "Order", "shop", TestIcd.Topic("shop")),
        new IcdMessage("shop.v1.Bill", "Bill", "shop", null))));

    private readonly RecordingService _service;
    private readonly string _connection;
    private readonly ConnectionService _connections;
    private IMessageSender _sender = null!;

    public RecordingServiceTests()
    {
        var connections = _connections = new ConnectionService([_transport], new MemorySettings());
        _connection = connections.Save(null, new ConnectionInput("Test", "memory", false, new Dictionary<string, string>()),
            new Dictionary<string, string?>()).Value!.Id;
        _service = new RecordingService(_icd, connections, new JsonCodec(), _store, TimeProvider.System,
            new RecordingLimits(1000, TimeSpan.FromMilliseconds(5)));
        foreach (var topic in new[] { "oven", "shop", "other", "own" })
        {
            _transport.Create(TestIcd.Topic(topic));
        }
    }

    public async Task InitializeAsync() => _sender = await _transport.OpenSenderAsync(new(new Dictionary<string, string>()), default);

    public async Task DisposeAsync() => await _service.DisposeAsync();

    /// <summary>REC-015: a typed address, then the file, then the ICD.</summary>
    [Fact]
    public async Task The_addresses_of_the_connection_are_used()
    {
        const string bill = "shop.v1.Bill";
        _connections.LoadAddresses(_connection, """{"oven.v1.Reading":"other","shop.v1.Order":"other","shop.v1.Bill":"own"}"""u8.ToArray());
        await Start(new PlannedMessage(Reading), new PlannedMessage(Order, TestIcd.Topic("shop")), new PlannedMessage(bill));
        foreach (var topic in new[] { "oven", "other", "shop", "own" })
        {
            await Send(topic, "{}");
        }

        await _service.StopAsync();
        Assert.Equal([Reading, Order, bill], _store.Messages.Select(m => m.TypeName));
        Assert.Equal([TestIcd.Topic("other"), TestIcd.Topic("shop"), TestIcd.Topic("own")], _store.Created!.Icd.Messages.Select(m => m.Address));
    }

    [Fact]
    public async Task Chosen_messages_are_recorded_and_counted()
    {
        await Start(new PlannedMessage(Reading));
        await Send("oven", "{}");
        await Send("oven", "{}");
        Assert.Equal(SendStatus.NoReceiver, (await Send("shop", "{}")).Status);

        var status = await _service.StopAsync();

        Assert.Equal((RecordingState.Stopped, 2L, (Issue?)null), (status.State, status.Messages, status.Problem));
        Assert.Equal((Reading, 2L, 4L, 0L), (status.Types.Single().TypeName, status.Types[0].Messages, status.Types[0].Bytes, status.Types[0].Rejected));
        Assert.Equal([Reading, Reading], _store.Messages.Select(m => m.TypeName));
        Assert.Equal(Reading, status.Plan!.Messages.Single().TypeName);
        Assert.True(_store.Disposed);
        Assert.NotNull(_store.End);
    }

    /// <summary>The type that the sender wrote says that it is not the chosen message.</summary>
    [Fact]
    public async Task Another_message_at_the_same_address_is_not_recorded_but_an_unknown_one_is()
    {
        await Start(new PlannedMessage(Reading));
        await Send("oven", "{}", Order);
        await Send("oven", "{}", "something.Else");

        var status = await _service.StopAsync();

        Assert.Equal(1, status.Messages);
        Assert.Single(_store.Messages);
    }

    /// <summary>REC-032.</summary>
    [Theory]
    [InlineData(false, 1, 1)]
    [InlineData(true, 2, 0)]
    public async Task Messages_that_this_program_sent_are_left_out_unless_wanted(bool include, int recorded, int replayed)
    {
        await Start(new RecordingPlan([new PlannedMessage(Reading)], [], include));
        await Send("oven", "{}");
        await _sender.SendAsync(Sending.SentMark.Add(new TransportMessage(TestIcd.Topic("oven"), null, [], "{}"u8.ToArray()), _transport), default);

        var status = await _service.StopAsync();

        Assert.Equal((recorded, replayed), (status.Messages, status.Replayed));
    }

    [Fact]
    public async Task Other_traffic_is_recorded_without_a_type()
    {
        await Start(new RecordingPlan([], [TestIcd.Topic("other")]));
        await Send("other", "x");
        var status = await _service.StopAsync();
        Assert.Null(status.Types.Single().TypeName);
        Assert.Null(_store.Messages.Single().TypeName);
    }

    [Fact]
    public async Task A_message_without_an_address_uses_the_one_of_the_user()
    {
        await Start(new PlannedMessage("shop.v1.Bill", TestIcd.Topic("own")));
        await Send("own", "{}");
        await _service.StopAsync();
        Assert.Equal("shop.v1.Bill", _store.Messages.Single().TypeName);
    }

    [Fact]
    public async Task A_filter_rejects_messages_but_keeps_those_that_cannot_be_decoded()
    {
        await Start(new PlannedMessage(Reading, Filter: "temperature > 200"));
        await Send("oven", """{"temperature":100}""");
        await Send("oven", """{"temperature":300}""");
        await Send("oven", "damaged");

        var status = await _service.StopAsync();

        Assert.Equal((2L, 1L), (status.Messages, status.Rejected));
        Assert.Equal("damaged", Encoding.UTF8.GetString(_store.Messages.Last().Message.Body.Span));
    }

    [Fact]
    public async Task A_broken_connection_becomes_a_gap_between_the_messages()
    {
        await Start(new PlannedMessage(Reading));
        await Send("oven", "{}");
        _transport.Break();
        _sender = await _transport.OpenSenderAsync(new(new Dictionary<string, string>()), default);
        await Send("oven", "{}");

        var status = await _service.StopAsync();

        Assert.Equal(1, status.GapCount);
        var gap = Assert.IsType<RecordedGap>(_store.Entries[1]);
        Assert.Equal(GapKind.Disconnected, gap.Kind);
        Assert.True(gap.From < gap.Time);
        Assert.Equal(3, _store.Entries.Count);
    }

    /// <summary>The first messages may have come before the address could be received.</summary>
    [Fact]
    public async Task Addresses_that_appear_later_are_shown_and_become_one_gap()
    {
        await Start(new RecordingPlan([], [TestIcd.Topic("late")]));
        await WaitFor(() => _service.Status.WaitingFor.Count == 1);
        _transport.Create(TestIcd.Topic("late"));
        await Send("late", "x");

        var status = await _service.StopAsync();

        Assert.Empty(status.WaitingFor);
        Assert.Equal(GapKind.AddressAppeared, Assert.IsType<RecordedGap>(_store.Entries[0]).Kind);
        Assert.Equal((1L, 1L), (status.GapCount, status.Messages));
    }

    [Fact]
    public async Task A_recording_that_cannot_be_stored_ends_with_a_problem_and_frees_the_icd()
    {
        _store.Error = "The disk is broken.";
        await Start(new PlannedMessage(Reading));
        Assert.Equal("icd-in-use", _icd.Replace(default, null).Issue!.Code);
        await Send("oven", "{}");

        var status = await WaitForEnd();

        Assert.Equal(("recording-not-stored", "The disk is broken."), (status.Problem!.Code, status.Problem.Parameters["reason"]));
        Assert.True(_store.Disposed);
        Assert.Equal("icd-file-invalid", _icd.Replace(default, null).Issue!.Code);
        _store.Error = null;
        Assert.Null((await Start(new PlannedMessage(Reading))).Issue);
    }

    [Fact]
    public async Task Recording_stops_before_the_disk_is_full()
    {
        _store.FreeSpace = 999;
        await Start(new PlannedMessage(Reading));
        await Send("oven", "{}");

        var status = await WaitForEnd();

        Assert.Equal("disk-almost-full", status.Problem!.Code);
        Assert.Equal("disk-almost-full", _store.End!.Value.Problem!.Code);
        Assert.Single(_store.Messages);
    }

    [Fact]
    public async Task Only_one_recording_runs()
    {
        await Start(new PlannedMessage(Reading));
        Assert.Equal("recording-running", (await Start(new PlannedMessage(Reading))).Issue!.Code);
        await Task.WhenAll(_service.StopAsync(), _service.StopAsync());
        Assert.Null((await Start(new PlannedMessage(Reading))).Issue);
    }

    [Fact]
    public async Task Many_large_messages_are_all_stored()
    {
        await Start(new PlannedMessage(Reading));
        var body = new string(' ', 100_000) + "{}";
        for (var i = 0; i < 3000; i++)
        {
            await _sender.SendAsync(Message("oven", body, null), default);
        }

        Assert.Equal(3000, (await _service.StopAsync()).Messages);
        Assert.Equal(3000, _store.Messages.Count());
    }

    public static TheoryData<string, PlannedMessage[]> WrongPlans => new()
    {
        { "plan-empty", [] },
        { "plan-message-missing", [new("no.Such")] },
        { "plan-address-required", [new("shop.v1.Bill")] },
        { "plan-address-required", [new("shop.v1.Bill", TestIcd.Topic(""))] },
        { "filter-field-unknown", [new(Reading, Filter: "x == 1")] },
        { "filter-invalid", [new(Order), new(Reading, Filter: "x ==")] },
    };

    [Theory]
    [MemberData(nameof(WrongPlans))]
    public async Task A_wrong_plan_does_not_start(string code, PlannedMessage[] messages)
    {
        var result = await Start(messages);
        Assert.Equal(code, result.Issue!.Code);
        Assert.Equal(RecordingState.Stopped, _service.Status.State);
        Assert.Equal("icd-file-invalid", _icd.Replace(default, null).Issue!.Code);
        if (code != "plan-empty")
        {
            Assert.Equal(messages[^1].TypeName, result.Issue.Parameters["message"]);
        }
    }

    [Fact]
    public async Task An_unknown_connection_does_not_start() => Assert.Equal("connection-missing",
        (await _service.StartAsync("", "x", new RecordingPlan([new(Reading)], []), default)).Issue!.Code);

    private Task<Outcome<RecordingStatus>> Start(params PlannedMessage[] messages) => Start(new RecordingPlan(messages, []));

    private Task<Outcome<RecordingStatus>> Start(RecordingPlan plan) => _service.StartAsync("", _connection, plan, default);

    private Task<SendResult> Send(string topic, string content, string? type = null) => _sender.SendAsync(Message(topic, content, type), default);

    private static TransportMessage Message(string topic, string content, string? type) =>
        new(TestIcd.Topic(topic), type, [], Encoding.UTF8.GetBytes(content));

    private async Task<RecordingStatus> WaitForEnd()
    {
        await WaitFor(() => _service.Status.State == RecordingState.Stopped);
        return _service.Status;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; !condition(); i++)
        {
            Assert.True(i < 500);
            await Task.Delay(10);
        }
    }

    /// <summary>The body is JSON.</summary>
}
