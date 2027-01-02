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

## Addresses from a configuration file

`ReadAddresses` reads where each message is sent to, by the full name of its type. It ignores the rest of the file.

```json
{ "RabbitMQComponentsDefinition": { "Messages": [
  { "Type": "oven.v1.OvenReading", "ExchangeName": "bakery", "RoutingKey": "bakery.oven.reading" } ] } }
```

## Receiving

- The receiver has its own temporary queue. It takes no message away from other programs, and creates no exchange. An exchange that does not exist yet, or that was deleted, is used a few seconds after it appears. `AddressMissing` and `AddressFound` tell it.
- When the connection breaks, the receiver connects again and reports `ConnectionLost` and `ConnectionRestored`. Messages from `ConnectionLost.Since` until then can be missing.
- The queue holds at most 256 MB. If the program reads too slowly, `MessagesLost` says how many messages are missing. This needs the permission to write to the default exchange. Without it, the queue holds at most 100,000 messages, and a possible loss is reported earlier.
- A routing key with `*` or `#`, or an empty one for all messages, needs a topic exchange. A direct exchange needs the exact key.
- If an exchange is deleted and created again within a second, this is not noticed, and messages of up to a second are missing.
- Up to 250 messages are in the memory of the program at a time.
- It does not consume an existing queue, so it is not suitable for work that must be done exactly once.

## Sending

- `Accepted`: the broker confirmed the message. `NoReceiver`: no queue receives this address. `Refused`: for example, the exchange does not exist. `NotConfirmed`: the broker did not say what happened, so the message can have arrived.
- When the connection breaks, `SendAsync` throws a `TransportException`. Open a new sender. `IsOpen` is false even if nothing is being sent.
- `WithLabel` adds a header to a message, and `LabelOf` reads it from a received one.
- The AMQP property `user-id` is not sent, because the broker refuses it for another user.
