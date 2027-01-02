using System.Text.Json.Nodes;

namespace MessageTransport.Tests;

/// <summary>
/// What every transport must do (REC-012, REC-050). A new transport derives a class from this one.
/// </summary>
public abstract class TransportContractTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>A transport with a system around it, which the tests can control.</summary>
    protected interface IEnvironment : IAsyncDisposable
    {
        ITransport Transport { get; }

        ConnectionSettings Settings { get; }

        ConnectionSettings WrongSettings { get; }

        /// <summary>An address that no other test uses, and that does not exist yet.</summary>
        Address NewAddress();

        Task CreateAsync(Address address);

        /// <summary>Breaks all connections of the transport. They can be opened again.</summary>
        Task BreakConnectionsAsync();
    }

    [Fact]
    public async Task Messages_arrive_complete_and_in_order()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await OpenReceiver(environment, address);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);

        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var sent = Enumerable.Range(0, 2000).Select(i => Message(address, i)).ToList();
        await Task.WhenAll(sent.Select(m => sender.SendAsync(m, None)));

        var events = await StopAndRead(receiver);
        var received = events.OfType<MessageReceived>().ToList();
        Assert.Equal(events.Count, received.Count);
        Assert.Equal(sent.Select(Text), received.Select(r => Text(r.Message)));
        Assert.All(received.Zip(received.Skip(1)), pair => Assert.True(pair.First.Time <= pair.Second.Time));
        Assert.InRange(received[0].Time, before, DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task An_empty_message_without_a_type_is_received()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await OpenReceiver(environment, address);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);

        await sender.SendAsync(new TransportMessage(address, null, [], default), None);

        var message = Assert.IsType<MessageReceived>(Assert.Single(await StopAndRead(receiver))).Message;
        Assert.Null(message.TypeHint);
        Assert.Equal(0, message.Body.Length);
    }

    /// <summary>A replay is recognized by its label, and everything else stays as it was.</summary>
    [Fact]
    public async Task A_label_arrives_and_changes_nothing_else()
    {
        await using var environment = await StartAsync();
        var (transport, address) = (environment.Transport, environment.NewAddress());
        await environment.CreateAsync(address);
        await using var receiver = await OpenReceiver(environment, address);
        await using var sender = await transport.OpenSenderAsync(environment.Settings, None);
        var original = Message(address, 1);
        var before = original.Properties.ToJsonString();

        await sender.SendAsync(original, None);
        await sender.SendAsync(transport.WithLabel(transport.WithLabel(original, "x-test", "old"), "x-test", "new"), None);
        await sender.SendAsync(transport.WithLabel(new TransportMessage(address, null, [], default), "x-test", "empty"), None);

        var received = (await StopAndRead(receiver)).OfType<MessageReceived>().Select(r => r.Message).ToList();
        Assert.Equal([null, "new", "empty"], received.Select(m => transport.LabelOf(m, "x-test")));
        Assert.Equal(before, original.Properties.ToJsonString());
        Assert.Equal(original.Body.ToArray(), received[1].Body.ToArray());
        Assert.Equal(original.TypeHint, received[1].TypeHint);
    }

    [Fact]
    public async Task Every_receiver_gets_its_own_copy_and_only_its_addresses()
    {
        await using var environment = await StartAsync();
        var (one, two) = (environment.NewAddress(), environment.NewAddress());
        await environment.CreateAsync(one);
        await environment.CreateAsync(two);
        await using var first = await OpenReceiver(environment, one);
        await using var second = await OpenReceiver(environment, one, two);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);

        await sender.SendAsync(Message(one, 1), None);
        await sender.SendAsync(Message(two, 2), None);

        Assert.Single((await StopAndRead(first)).OfType<MessageReceived>());
        Assert.Equal(2, (await StopAndRead(second)).OfType<MessageReceived>().Count());
    }

    [Fact]
    public async Task An_address_that_does_not_exist_is_used_as_soon_as_it_appears()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await using var receiver = await OpenReceiver(environment, address);
        await using var events = receiver.ReadAsync(None).GetAsyncEnumerator();

        Assert.Equal(address, Assert.IsType<AddressMissing>(await Next(events)).Address);
        await environment.CreateAsync(address);
        var found = Assert.IsType<AddressFound>(await Next(events));
        Assert.Equal(address, found.Address);
        Assert.True(found.Since <= found.Time);

        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);
        Assert.Equal(SendStatus.Accepted, (await sender.SendAsync(Message(address, 1), None)).Status);
        Assert.IsType<MessageReceived>(await Next(events));
        await receiver.StopAsync();
        Assert.False(await events.MoveNextAsync());
    }

    [Fact]
    public async Task A_broken_connection_is_reported_and_opened_again()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await OpenReceiver(environment, address);
        await using var events = receiver.ReadAsync(None).GetAsyncEnumerator();

        await using var open = await environment.Transport.OpenSenderAsync(environment.Settings, None);
        Assert.True(open.IsOpen);

        await environment.BreakConnectionsAsync();

        await Until(() => !open.IsOpen);
        var lost = Assert.IsType<ConnectionLost>(await Next(events));
        Assert.NotEqual("", lost.Reason);
        Assert.True(lost.Since <= lost.Time);
        Assert.True(Assert.IsType<ConnectionRestored>(await Next(events)).Time > lost.Time);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);
        await sender.SendAsync(Message(address, 1), None);
        Assert.IsType<MessageReceived>(await Next(events));
        await receiver.StopAsync();
    }

    /// <summary>The connection breaks while messages are read, acknowledged and waiting.</summary>
    [Fact]
    public async Task Breaks_under_load_do_not_end_the_receiver()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var receiver = await OpenReceiver(environment, address);
        var (received, restored) = (0, 0);
        var reading = Task.Run(async () =>
        {
            await foreach (var item in receiver.ReadAsync(None))
            {
                _ = item is MessageReceived ? Interlocked.Increment(ref received) : item is ConnectionRestored ? Interlocked.Increment(ref restored) : 0;
            }
        });

        for (var round = 1; round <= 3; round++)
        {
            var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);
            var before = Volatile.Read(ref received);
            var sending = Enumerable.Range(0, 20_000).Select(i => sender.SendAsync(Message(address, i), None)).ToList();
            await Until(() => Volatile.Read(ref received) > before + 1000);
            await environment.BreakConnectionsAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => Task.WhenAll(sending.Append(sender.SendAsync(Message(address, 0), None))));
            await sender.DisposeAsync();
            await Until(() => Volatile.Read(ref restored) == round);
        }

        await receiver.StopAsync().WaitAsync(TimeSpan.FromSeconds(20));
        await reading.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task A_receiver_can_be_closed_without_reading()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        var receiver = await OpenReceiver(environment, address);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);
        await Task.WhenAll(Enumerable.Range(0, 1500).Select(i => sender.SendAsync(Message(address, i), None)));

        await receiver.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
        await receiver.DisposeAsync();
    }

    [Fact]
    public async Task The_sender_knows_what_happened_to_a_message()
    {
        await using var environment = await StartAsync();
        var (used, unused, missing) = (environment.NewAddress(), environment.NewAddress(), environment.NewAddress());
        await environment.CreateAsync(used);
        await environment.CreateAsync(unused);
        await using var receiver = await OpenReceiver(environment, used);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);

        var features = environment.Transport.Description.Features;
        var confirms = features.Contains(TransportFeature.ConfirmsSending);
        var accepted = confirms ? SendStatus.Accepted : SendStatus.NotConfirmed;

        var nobody = features.Contains(TransportFeature.KnowsReceivers) ? SendStatus.NoReceiver : accepted;
        Assert.Equal(nobody, (await sender.SendAsync(Message(unused, 1), None)).Status);
        var refused = await sender.SendAsync(Message(missing, 2), None);
        if (confirms)
        {
            Assert.Equal(SendStatus.Refused, refused.Status);
            Assert.NotEqual("", refused.Reason);
        }

        // A refused message must not stop the next one.
        Assert.Equal(accepted, (await sender.SendAsync(Message(used, 3), None)).Status);
        Assert.Single(await StopAndRead(receiver));
    }

    [Fact]
    public async Task A_sender_with_a_broken_connection_throws()
    {
        await using var environment = await StartAsync();
        var address = environment.NewAddress();
        await environment.CreateAsync(address);
        await using var sender = await environment.Transport.OpenSenderAsync(environment.Settings, None);
        await environment.BreakConnectionsAsync();
        await Assert.ThrowsAsync<TransportException>(() => sender.SendAsync(Message(address, 1), None));
    }

    [Fact]
    public async Task Wrong_settings_give_a_reason()
    {
        await using var environment = await StartAsync();
        var (transport, settings) = (environment.Transport, environment.WrongSettings);
        await environment.Transport.TestAsync(environment.Settings, None);
        Assert.NotEqual("", (await Assert.ThrowsAsync<TransportException>(() => transport.TestAsync(settings, None))).Message);
        await Assert.ThrowsAsync<TransportException>(() => transport.OpenReceiverAsync(settings, [], Clock(), None));
        await Assert.ThrowsAsync<TransportException>(() => transport.OpenSenderAsync(settings, None));
    }

    [Fact]
    public async Task The_description_is_complete()
    {
        await using var environment = await StartAsync();
        var description = environment.Transport.Description;
        Assert.NotEqual("", description.Kind);
        Assert.NotEmpty(description.AddressParts);
        Assert.Equal(environment.NewAddress().Parts.Keys.Order(), description.AddressParts.Select(p => p.Name).Order());
    }

    protected static ArrivalClock Clock() => new(TimeProvider.System);

    protected static TransportMessage Message(Address address, int number) =>
        new(address, $"Type{number % 3}", new JsonObject { ["message_id"] = $"{number}" }, BitConverter.GetBytes(number));

    protected static async Task<List<ReceiverEvent>> StopAndRead(IMessageReceiver receiver)
    {
        var reading = Task.Run(async () =>
        {
            var events = new List<ReceiverEvent>();
            await foreach (var received in receiver.ReadAsync(None))
            {
                events.Add(received);
            }

            return events;
        });
        await receiver.StopAsync();
        return await reading.WaitAsync(TimeSpan.FromSeconds(20));
    }

    protected abstract Task<IEnvironment> StartAsync();

    private static Task<IMessageReceiver> OpenReceiver(IEnvironment environment, params Address[] addresses) =>
        environment.Transport.OpenReceiverAsync(environment.Settings, addresses, Clock(), None);

    protected static async Task<ReceiverEvent> Next(IAsyncEnumerator<ReceiverEvent> events)
    {
        Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)));
        return events.Current;
    }

    protected static async Task Until(Func<bool> condition)
    {
        for (var i = 0; !condition(); i++)
        {
            Assert.True(i < 2000, "It takes too long.");
            await Task.Delay(10);
        }
    }

    private static string Text(TransportMessage message) =>
        $"{string.Join('|', message.Address.Parts.OrderBy(p => p.Key))} {message.TypeHint} {message.Properties.ToJsonString()} {Convert.ToHexString(message.Body.Span)}";
}
