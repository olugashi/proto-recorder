namespace MessageTransport;

/// <summary>One kind of transport, such as a message broker. It has no state, and several threads can use it.</summary>
public interface ITransport
{
    TransportDescription Description { get; }

    IAddressRules AddressRules { get; }

    /// <summary>
    /// Returns the message with a short text next to its content, such as a header. It replaces a label with the same name.
    /// Null removes the label. The bytes and everything else stay as they are.
    /// </summary>
    TransportMessage WithLabel(TransportMessage message, string name, string? text);

    /// <summary>Returns the text that <see cref="WithLabel"/> added, or null. It never fails because of the message.</summary>
    string? LabelOf(TransportMessage message, string name);

    /// <summary>Reads where each message is sent to from a configuration file. Needs <see cref="TransportFeature.ReadsAddresses"/>.</summary>
    /// <returns>The addresses by the full name of the message, such as <c>oven.v1.OvenReading</c>. At least one.</returns>
    /// <exception cref="TransportException">The file has no such addresses. The text never contains a password of the file.</exception>
    IReadOnlyDictionary<string, Address> ReadAddresses(ReadOnlyMemory<byte> file);

    /// <summary>Connects and disconnects.</summary>
    /// <exception cref="TransportException">The connection does not work.</exception>
    Task TestAsync(ConnectionSettings settings, CancellationToken ct);

    /// <summary>
    /// Starts to receive a copy of the messages that are sent to the addresses. The system must not notice it: no
    /// message is taken away, and nothing that another program uses is created, changed or deleted.
    /// </summary>
    /// <param name="clock">Gives the time of arrival.</param>
    /// <exception cref="TransportException">The first connection does not work. Later, the receiver connects again.</exception>
    Task<IMessageReceiver> OpenReceiverAsync(
        ConnectionSettings settings, IReadOnlyList<Address> addresses, ArrivalClock clock, CancellationToken ct);

    /// <summary>Opens a connection that sends messages.</summary>
    /// <exception cref="TransportException">The connection does not work.</exception>
    Task<IMessageSender> OpenSenderAsync(ConnectionSettings settings, CancellationToken ct);
}

/// <summary>Receives until it is stopped. One reader at a time.</summary>
public interface IMessageReceiver : IAsyncDisposable
{
    /// <summary>
    /// The messages in the order of arrival, and what happened to the connection. A slow reader slows the receiver, which
    /// has a limited buffer. It ends after <see cref="StopAsync"/>, when everything was read.
    /// </summary>
    IAsyncEnumerable<ReceiverEvent> ReadAsync(CancellationToken ct);

    /// <summary>
    /// Accepts no new messages. Those that were sent before are still delivered. If this is not possible within a
    /// reasonable time, <see cref="MessagesLost"/> tells it. Must be called while another task reads.
    /// </summary>
    Task StopAsync();
}

/// <summary>Sends over one connection. It does not connect again: the caller decides whether to go on.</summary>
public interface IMessageSender : IAsyncDisposable
{
    /// <summary>False after the connection broke. Nothing can be sent any more.</summary>
    bool IsOpen { get; }

    /// <summary>
    /// Sends the bytes as they are. The messages leave in the order of the calls, and a call does not have to wait for the
    /// result of the previous one.
    /// </summary>
    /// <exception cref="TransportException">The connection broke. It is not known whether the message arrived.</exception>
    Task<SendResult> SendAsync(TransportMessage message, CancellationToken ct);
}

/// <param name="Reason">Why the message was refused, or empty.</param>
public sealed record SendResult(SendStatus Status, string Reason = "");

public enum SendStatus
{
    /// <summary>The transport accepted the message.</summary>
    Accepted,

    /// <summary>The address is valid, but nobody receives it.</summary>
    NoReceiver,

    /// <summary>The transport did not accept the message or its address. It did not arrive.</summary>
    Refused,

    /// <summary>The message was sent, but it is not known whether it arrived.</summary>
    NotConfirmed,
}

public abstract record ReceiverEvent(DateTimeOffset Time);

public sealed record MessageReceived(DateTimeOffset Time, TransportMessage Message) : ReceiverEvent(Time);

/// <summary>The connection broke. The receiver tries to connect again.</summary>
/// <param name="Since">
/// Messages that were sent after this time can be missing. It is earlier than the event, because a silent connection is
/// noticed late, and because messages can have waited for the reader.
/// </param>
public sealed record ConnectionLost(DateTimeOffset Time, DateTimeOffset Since, string Reason) : ReceiverEvent(Time);

/// <summary>The connection works again. Messages from <see cref="ConnectionLost.Since"/> until now can be missing.</summary>
public sealed record ConnectionRestored(DateTimeOffset Time) : ReceiverEvent(Time);

/// <param name="Count">At least so many messages are missing. Zero if the number is not known.</param>
public sealed record MessagesLost(DateTimeOffset Time, long Count, string Reason) : ReceiverEvent(Time);

/// <summary>The address does not exist, or not any more. The receiver uses it as soon as it exists.</summary>
public sealed record AddressMissing(DateTimeOffset Time, Address Address, string Reason) : ReceiverEvent(Time);

/// <summary>An address that was missing is now received.</summary>
/// <param name="Since">The address did not exist at this time. Messages that were sent to it between then and now can be missing.</param>
public sealed record AddressFound(DateTimeOffset Time, DateTimeOffset Since, Address Address) : ReceiverEvent(Time);

/// <summary>A connection does not work, for a reason that the user can solve.</summary>
public sealed class TransportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What the UI needs to show a transport without knowing it.</summary>
/// <param name="Kind">Identifies the transport in stored connections. It never changes.</param>
/// <param name="AddressParts">The parts in the order in which a person reads them.</param>
/// <param name="Features">What it can do. What is not in the list is not supported.</param>
public sealed record TransportDescription(
    string Kind, string Name, IReadOnlyList<TransportSetting> Settings, IReadOnlyList<AddressPart> AddressParts,
    IReadOnlyList<TransportFeature> Features);

public enum TransportFeature
{
    /// <summary>A sender knows whether a message was accepted. Without it, every result is <see cref="SendStatus.NotConfirmed"/>.</summary>
    ConfirmsSending,

    /// <summary>A sender knows whether somebody receives the address.</summary>
    KnowsReceivers,

    /// <summary>It can read addresses from a configuration file.</summary>
    ReadsAddresses,
}

/// <param name="Default">Value in the form of a new connection.</param>
public sealed record TransportSetting(string Name, string Label, SettingType Type, bool Required, string Default = "");

public enum SettingType
{
    Text,
    Number,

    /// <summary>Is stored apart, and never returned to the UI.</summary>
    Secret,
    YesNo,
}

/// <param name="Hint">Help for the user, such as the wildcards that are possible.</param>
public sealed record AddressPart(string Name, string Label, bool Required, string Hint = "");

/// <summary>The values of the settings by name, including the secrets. Never log them.</summary>
public sealed class ConnectionSettings(IReadOnlyDictionary<string, string> values)
{
    public string this[string name] => values.GetValueOrDefault(name, "");
}

/// <summary>
/// Gives the time of day, but never jumps when the clock of the computer is corrected. The distance between two messages
/// is therefore right.
/// </summary>
public sealed class ArrivalClock(TimeProvider time)
{
    private readonly DateTimeOffset _start = time.GetUtcNow();
    private readonly long _timestamp = time.GetTimestamp();

    public DateTimeOffset Now => _start + time.GetElapsedTime(_timestamp);
}
