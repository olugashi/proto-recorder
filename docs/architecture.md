# Architecture

**Status:** Accepted

One process serves a web UI and connects to the transports. The application logic knows neither RabbitMQ nor the storage nor the web.

```mermaid
flowchart TD
    UI[recorder-ui<br>React, TypeScript] -->|REST and SignalR| Host[Recorder.Host<br>API and composition]
    Host --> Core[Recorder.Core<br>record, search, replay, send<br>and the ports]
    Host -.registers.-> Icd
    Host -.registers.-> Rabbit
    Host -.registers.-> Sqlite
    Icd[Recorder.Icd] --> Core
    Rabbit[Recorder.Transports.RabbitMq] --> Core
    Sqlite[Recorder.Storage.Sqlite] --> Core
```

## Projects

| Project | Responsibility | May reference |
| --- | --- | --- |
| `Recorder.Core` | Use cases, filter language, replay timing, ports | Only .NET |
| `Recorder.Icd` | Load an ICD, recognize, decode and encode messages | Core, `Google.Protobuf` |
| `Recorder.Transports.RabbitMq` | Receive and send with RabbitMQ | Core, `RabbitMQ.Client` |
| `Recorder.Storage.Sqlite` | Store and query recordings | Core, `Microsoft.Data.Sqlite` |
| `Recorder.Host` | HTTP, SignalR, settings, composition | All of them. Only the composition uses an adapter directly |
| `recorder-ui` | Display and input | Only the API |

`tests/Recorder.Architecture.Tests` checks this table by reading the project files, so a wrong dependency breaks the build. Adapters never reference each other.

## Ports

The interfaces are in `Recorder.Core/Ports`. This is a sketch. The architect finishes it in the first task of each milestone, before the developers start.

```csharp
/// A message as the transport delivers it. Core treats the address as named parts and does not interpret them.
record TransportMessage(Address Address, string? TypeHint, IReadOnlyDictionary<string, PropertyValue> Properties, ReadOnlyMemory<byte> Body);

record Address(IReadOnlyDictionary<string, string> Parts);

/// One kind of transport. The host registers one for each kind.
interface ITransport
{
    TransportDescription Description { get; }   // kind, settings, address parts, capabilities
    Address AddressOf(IcdAddress address);
    IAddressRules AddressRules { get; }
    Task<IMessageReceiver> OpenReceiverAsync(ConnectionSettings settings, IReadOnlyList<Address> addresses, CancellationToken ct);
    Task<IMessageSender> OpenSenderAsync(ConnectionSettings settings, CancellationToken ct);
}

interface IMessageReceiver : IAsyncDisposable
{
    IAsyncEnumerable<ReceiverEvent> ReadAsync(CancellationToken ct);   // message, gap or connection state
}

interface IMessageSender : IAsyncDisposable
{
    Task<SendResult> SendAsync(TransportMessage message, CancellationToken ct);
}

interface IRecordingStore { /* create, append a batch, query with a filter and a page, export, import, delete */ }
interface IIcdLoader     { /* file to IcdCatalog, or an issue */ }           // exists
interface IMessageCodec  { /* bytes to JSON; milestone 5: JSON to bytes */ }  // exists
interface IAddressRules  { /* match an address with wildcards */ }            // exists, will be a part of ITransport
interface ICatalogStore  { /* keep the ICD for the next start */ }            // exists
```

`TransportDescription` lists the settings (name, type, required, secret) and the address parts. The UI builds the connection form, the address columns and the address filters from it. This is what makes a new transport possible without a change in the UI.

## Patterns, and the problem that each one solves

| Pattern | Problem |
| --- | --- |
| Ports and adapters | RabbitMQ is only the first transport, and tests must run without a broker |
| Provider, found by its kind | The user chooses the transport at run time |
| Strategy for the replay timing | Four ways of timing with the same start, pause and stop |
| Explicit states of a session | Start, pause, stop and a broken connection can happen at the same time |
| One syntax tree for filters | The form, the text, recording, search and replay must give the same result |

Another pattern needs a problem that exists in the code now. There is no mediator, generic repository, event bus or plugin loader.

## Recording

```mermaid
flowchart LR
    T[Receiver] --> Q[Bounded queue] --> R[Recognize] --> F[Filter] --> B[Batch] --> S[(Recording)]
    F --> C[Counters] --> U[UI, a few times per second]
```

- The queue has a limit. When it is full, the receiver waits and the transport keeps the messages as long as it can. If messages may be lost, the receiver reports a gap, which is stored.
- The content is decoded only if the filter needs it. The original bytes are always what is stored.
- The UI receives counters and a sample, never every message.

## Replay

- A plan is calculated first: the filter, the destination and the timing give the messages in order. The summary for the user and the replay use the same plan.
- The time of each message is calculated from the start, not from the previous message, so that delays do not add up. Time comes from `TimeProvider`, so tests do not wait.
- One guard in Core opens every sender, for a replay and for a single message. It checks "Allow sending" and writes the history. No other code calls `OpenSenderAsync`, and an architecture test checks this.

## Decoding without generated classes

`Google.Protobuf` for C# can read definitions, but it cannot create a message from a definition alone (checked with version 3.37.1). `Recorder.Icd` therefore converts an ICD file to an `IcdCatalog`, which is plain data that can be stored as JSON, and has its own codec that follows the catalog. The result is the Protocol Buffers JSON form, as in proto-monitor.

The codec is stricter than the generated classes in two places: it reports damage inside maps and wrappers, and it shows the bytes of an `Any` with an unknown type. A damaged text gives an error, but does not hide the other fields. See [decision 0002](decisions/0002-decode-from-definitions.md). Its tests compare every type with classes that `protoc` generated.

## RabbitMQ

- Receives a copy through its own temporary queue. It creates no exchange, and it binds an exchange as soon as it exists.
- Confirms a message to the broker after it was stored. The temporary queue has a size limit to protect the broker.
- Messages that are sent directly to a queue, without an exchange, cannot be recorded.
- Sending uses publisher confirms and the `mandatory` flag, so "no one receives this address" is known.
- The property `user-id` is recorded but not sent, because the broker refuses a name that is not the user of the connection.

## Adding a transport

1. Create `Recorder.Transports.<Name>` and implement `ITransport`.
2. Derive a class from the contract tests, and make them pass.
3. Register it in the composition of the host.

A transport in memory is created together with the first transport, in milestone 2. It is used by the tests, and proves that the ports do not depend on RabbitMQ.

## Security

- The server listens on the loopback address by default. The container publishes its port only on `127.0.0.1`.
- Requests that change something are refused if they come from another web site.
- A NuGet package contains code. It is loaded only once, to read its definitions. Recordings contain definitions, never code.
- Passwords are stored apart from the other settings, readable only by the user of the program.
