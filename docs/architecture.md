# Architecture

**Status:** Accepted

One process serves a web UI and connects to the transports. The application logic knows neither RabbitMQ nor the storage nor the web.

```mermaid
flowchart TD
    UI[recorder-ui<br>React, TypeScript] -->|REST| Host[Recorder.Host<br>API and composition]
    Host --> Core[Recorder.Core<br>record, search, replay, send<br>and the ports]
    Core --> Abstractions[MessageTransport.Abstractions<br>NuGet package]
    Host -.registers.-> Icd
    Host -.registers.-> Rabbit
    Host -.registers.-> Sqlite
    Icd[Recorder.Icd] --> Core
    Rabbit[MessageTransport.RabbitMq<br>NuGet package] --> Abstractions
    Sqlite[Recorder.Storage.Sqlite] --> Core
```

## Projects

| Project | Responsibility | May reference |
| --- | --- | --- |
| `MessageTransport.Abstractions` | Receive and send, without a certain transport. A NuGet package for any system | Only .NET |
| `MessageTransport.RabbitMq` | The same with RabbitMQ. A NuGet package for any system | Abstractions, `RabbitMQ.Client` |
| `Recorder.Core` | Use cases, filter language, replay timing, ports | `MessageTransport.Abstractions` |
| `Recorder.Icd` | Load an ICD, recognize, decode and encode messages | Core, `Google.Protobuf` |
| `Recorder.Storage.Sqlite` | Store and query recordings | Core, `Microsoft.Data.Sqlite` |
| `Recorder.Host` | HTTP, settings, composition | All of them. Only the composition uses an adapter directly |
| `recorder-ui` | Display and input | Only the API |

`tests/Recorder.Architecture.Tests` checks this table by reading the project files, so a wrong dependency breaks the build. Adapters never reference each other.

## Ports

The code is the definition. This is an overview:

| Interface | Purpose |
| --- | --- |
| `ITransport`, `IMessageReceiver`, `IMessageSender`, `IAddressRules` | In `MessageTransport.Abstractions`: one kind of transport, a copy of the traffic, sending with a result, and addresses with wildcards |
| `IRecordingStore`, `IRecordingWriter` | Write, list, change, export and import recordings |
| `ISettingsStore`, `ICatalogStore` | Connections, passwords, saved choices, and the ICD |
| `IIcdLoader`, `IMessageCodec` | File to ICD, bytes to JSON |

`TransportDescription` lists the settings (name, type, required, secret) and the address parts. The UI builds the connection form, the address columns and the address filters from it. This is what makes a new transport possible without a change in the UI.

## Patterns, and the problem that each one solves

| Pattern | Problem |
| --- | --- |
| Ports and adapters | RabbitMQ is only the first transport, and tests must run without a broker |
| Provider, found by its kind | The user chooses the transport at run time |
| Strategy for the replay timing | Three ways of timing with the same start, pause and stop |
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
- The UI reads counters every 500 ms, never every message.
- A message that is recognized but not chosen is left out: another message can use the same address. A message that is not recognized or not decoded is kept.
- One recording runs at a time. The ICD cannot be replaced in the meantime.

## Replay

- A plan is calculated first: the filter, the destination and the timing give the messages in order. The summary for the user and the replay use the same plan.
- The time of each message is calculated from the start, not from the previous message, so that delays do not add up. Time comes from `TimeProvider`, so tests do not wait.
- One guard in Core opens every sender, for a replay and for a single message. It checks "Allow sending" and writes the history. No other code calls `OpenSenderAsync`, and an architecture test checks this.
- At most 100 messages or 16 MB are on their way without a result. They cannot be called back after a pause or a stop. When the sender is closed, it cuts the connection if the broker does not read, because the client library would go on sending.

## Decoding without generated classes

`Google.Protobuf` for C# can read definitions, but it cannot create a message from a definition alone (checked with version 3.37.1). `Recorder.Icd` therefore converts an ICD file to an `IcdCatalog`, which is plain data that can be stored as JSON, and has its own codec that follows the catalog. The result is the Protocol Buffers JSON form, as in proto-monitor.

The codec is stricter than the generated classes in two places: it reports damage inside maps and wrappers, and it shows the bytes of an `Any` with an unknown type. A damaged text gives an error, but does not hide the other fields. See [decision 0002](decisions/0002-decode-from-definitions.md). Its tests compare every type with classes that `protoc` generated.

## RabbitMQ

- Receives a copy through its own temporary queue. It creates no exchange, and it binds an exchange as soon as it exists.
- Confirms a message to the broker when the recorder takes it. It is on the disk less than a second later. The temporary queue holds at most 256 MB to protect the broker. What does not fit goes to a second queue and is counted there.
- The confirmations of sent messages are matched by our code. The client library would add a header to every message, and a replay must send exactly what was recorded.
- Every second, it asks the broker whether the queue is empty and binds the exchanges again. So a silent connection is noticed within about 11 seconds, and the gap starts at the last answer that proved that nothing was waiting. An exchange that was deleted and created again within that second is not noticed.
- An exchange that is missing is tried less often with time, at most every 6 seconds, because each attempt is an error in the log of the broker.
- Messages that are sent directly to a queue, without an exchange, cannot be recorded.
- Sending uses publisher confirms and the `mandatory` flag, so "no one receives this address" is known.
- The property `user-id` is recorded but not sent, because the broker refuses a name that is not the user of the connection.

## Adding a transport

1. Create `MessageTransport.<Name>`, and implement `ITransport`.
2. Derive a class from `TransportContractTests`, and make them pass.
3. Register it with one line in `Composition.cs`.
4. Its `Features` say what it supports, such as a confirmation.

An ICD from proto-icd 0.5.0 or older has addresses with the parts `exchange` and `routing_key`. A newer one has no addresses. Without an address that fits the transport, the addresses come from the configuration file of the connection, or the user enters them once and saves them as a choice.

`InMemoryTransport` in the tests has addresses with one part. It passes the same contract tests, and proves that the ports do not depend on RabbitMQ.

## Security

- The server listens on the loopback address by default. The container publishes its port only on `127.0.0.1`.
- Requests that change something are refused if they come from another web site.
- A NuGet package contains code. It is loaded only once, to read its definitions. Recordings contain definitions, never code.
- Passwords are stored apart from the other settings, readable only by the user of the program. They are not encrypted, because the key would have to be next to them.
- An imported recording can come from another person. Its tables must be exactly ours, without triggers or views, and all values and references are checked first.
