# MessageTransport.RabbitMq

Receives a copy of the messages of a RabbitMQ broker, and sends messages. It implements `MessageTransport.Abstractions`.

```csharp
using MessageTransport;
using MessageTransport.RabbitMq;

ITransport transport = new RabbitMqTransport();
var settings = new ConnectionSettings(new Dictionary<string, string>
{
    ["host"] = "localhost", ["port"] = "5672", ["virtual_host"] = "/", ["user"] = "guest", ["password"] = "guest",
});
var address = new Address(new Dictionary<string, string> { ["exchange"] = "icd.oven", ["routing_key"] = "oven.reading" });

// The receiver gets the messages that are sent from now on.
await using var receiver = await transport.OpenReceiverAsync(settings, [address], new ArrivalClock(TimeProvider.System), ct);

await using var sender = await transport.OpenSenderAsync(settings, ct);
SendResult result = await sender.SendAsync(new TransportMessage(address, "OvenReading", [], bytes), ct);

await foreach (var received in receiver.ReadAsync(ct))
{
    if (received is MessageReceived { Message: var message })
    {
        Handle(message.Body);
    }
}
```

## Receiving

- The receiver has its own temporary queue. It takes no message away from other programs, and creates no exchange. An exchange that does not exist yet is used as soon as it appears.
- When the connection breaks, the receiver connects again and reports `ConnectionLost` and `ConnectionRestored`. Messages in between are missing.
- The queue holds at most 256 MB. If the program reads too slowly, `MessagesLost` says how many messages are missing. This needs the permission to write to the default exchange. Without it, the queue holds at most 100,000 messages, and a possible loss is reported earlier.
- It does not consume an existing queue, so it is not suitable for work that must be done exactly once.

## Sending

- `Accepted`: the broker confirmed the message. `NoReceiver`: no queue receives this address. `Refused`: for example, the exchange does not exist.
- When the connection breaks, `SendAsync` throws a `TransportException`. Open a new sender.
- The AMQP property `user-id` is not sent, because the broker refuses it for another user.
