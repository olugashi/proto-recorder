# MessageTransport.Abstractions

Interfaces to receive and send messages over any transport. A program that uses only these interfaces does not change when the transport changes.

| Type | Purpose |
| --- | --- |
| `ITransport` | One kind of transport. Opens receivers and senders, and describes its settings and addresses |
| `IMessageReceiver` | A copy of the messages that are sent to some addresses, and what happens to the connection |
| `IMessageSender` | Sends messages, and says whether they were accepted |
| `TransportMessage` | Address, type, properties and the original bytes |

The content of a message is only bytes. The package does not know any format, such as Protocol Buffers.

Use it together with an implementation, such as `MessageTransport.RabbitMq`.
