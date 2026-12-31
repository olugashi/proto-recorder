# proto-recorder

Records the Protocol Buffers messages of a system, and sends them back to investigate what happened.

> **Status: early development.** Loading an ICD and recording from RabbitMQ work. Search, replay and sending follow, in the order of the [roadmap](docs/roadmap.md).

It is the third tool of a family:

| Tool | Purpose |
| --- | --- |
| [proto-icd](https://github.com/olugashi/proto-icd) | Define the messages |
| [proto-monitor](https://github.com/olugashi/proto-monitor) | Watch the live traffic |
| **proto-recorder** | Record the traffic, search it, replay it and send single messages |

## What it will do

1. **Load the ICD** that proto-icd created.
2. **Record** the messages that the user chooses.
3. **Search** a recording, with filters at every level.
4. **Replay** all or a part of a recording, with its original timing or another speed.
5. **Send** one message that the user fills in.

The first version uses RabbitMQ. Another kind of transport is one new project, without a change to the rest.

## Build and run

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 22](https://nodejs.org/). Then run:

```sh
npm ci --prefix src/recorder-ui
npm run build --prefix src/recorder-ui
dotnet run --project src/Recorder.Host
```

Open <http://127.0.0.1:5010>, and load an ICD: the NuGet package of a project that proto-icd exported, or its file `baseline.binpb`. There is one in [`examples/town-bakery`](examples/town-bakery).

A NuGet package contains code, and loading it runs that code. Load only packages that you trust. `baseline.binpb` contains no code.

| Setting | Meaning |
| --- | --- |
| `--urls` | Address and port. Default: `http://127.0.0.1:5010`. The program has no login, so do not open it to a network that you do not trust |
| `--Hosts` | More host names that a browser may use for the program, separated by commas |
| `--DataFolder` | Folder for the ICD, the settings and the recordings |

### Record

1. Create a connection with "Connections…".
2. On the screen "Record", choose the messages, and press "Start recording".
3. The screen "Recordings" shows the result. A recording is one file, which can be exported to another computer.

Recording takes no message away from the system. If messages are missing, the recording says so.

## Use the transport in other systems

Receiving and sending are NuGet packages that do not need the recorder:

| Package | Content |
| --- | --- |
| [`MessageTransport.Abstractions`](src/MessageTransport.Abstractions/README.md) | Interfaces for any transport |
| [`MessageTransport.RabbitMq`](src/MessageTransport.RabbitMq/README.md) | RabbitMQ, with an example |

```sh
dotnet pack src/MessageTransport.Abstractions
dotnet pack src/MessageTransport.RabbitMq
```

The files are then in `artifacts/packages`. Every CI run on GitHub also has them as an artifact.

## Test

Some tests need RabbitMQ at `localhost:5672`. Without it, add `--filter "Category!=RabbitMq"`.

```sh
dotnet test proto-recorder.slnx
npm test --prefix src/recorder-ui
```

## Documentation

- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [Decisions](docs/decisions/README.md)
- [Roadmap](docs/roadmap.md)
- [Development process, agents and models](docs/development-process.md)
- [UX guidelines](docs/ux/guidelines.md)
